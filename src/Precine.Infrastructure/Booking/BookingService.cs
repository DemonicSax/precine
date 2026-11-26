using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Precine.Core.Entities;
using Precine.Infrastructure.Catalog;
using Precine.Infrastructure.Persistence;

namespace Precine.Infrastructure.Booking;
public sealed class BookingService(PrecineDbContext db, CinemaService cinema, BookingChanges changes)
{
    public DateTime Now => cinema.Now;

    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    private static void Fail(int status, string code, string message) => throw new CinemaRuleException(status, code, message);
    private async Task<Showtime> Open(long id, CancellationToken ct)
    {
        var s = await db.Showtimes.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (s == null)
            Fail(404, "SHOWTIME_NOT_FOUND", "Showtime not found.");
        if (s!.StartsAtUtc <= Now || s.StartsAtUtc > Now.AddDays(14))
            Fail(409, "SHOWTIME_NOT_OPEN", "Showtime is not open for sales.");
        return s;
    }

    private async Task<BookingSession> Owned(Guid id, string owner, CancellationToken ct, bool active = true)
    {
        var s = await db.BookingSessions.SingleOrDefaultAsync(x => x.Id == id && x.OwnerKey == owner, ct);
        if (s == null)
            Fail(404, "SESSION_NOT_FOUND", "Session not found.");
        if (active && s!.Status != "Active")
            Fail(410, "HOLD_EXPIRED", "Hold is no longer active. Start again.");
        if (active && s!.ExpiresAtUtc <= Now)
            Fail(410, "HOLD_EXPIRED", "Hold expired.");
        return s!;
    }

    public async Task<object?> Current(string owner, CancellationToken ct)
    {
        var pointer = await db.BookingOwners.SingleOrDefaultAsync(x => x.Key == owner, ct);
        if (pointer?.ActiveSessionId == null)
            return null;
        return await SessionDto(await Owned(pointer.ActiveSessionId.Value, owner, ct), ct);
    }

    public async Task<object> SeatMap(long id, string owner, CancellationToken ct)
    {
        var s = await db.Showtimes.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (s == null)
            Fail(404, "SHOWTIME_NOT_FOUND", "Showtime not found.");
        var m = await db.Movies.SingleAsync(x => x.Id == s!.MovieId, ct);
        var room = await db.Rooms.SingleAsync(x => x.Id == s!.RoomId, ct);
        var seats = await db.Seats.Where(x => x.RoomId == s!.RoomId).OrderBy(x => x.RowLetter).ThenBy(x => x.SeatNumber).ToListAsync(ct);
        var occupancy = await db.SeatOccupancies.Where(x => x.ShowtimeId == id).ToListAsync(ct);
        var pointer = await db.BookingOwners.SingleOrDefaultAsync(x => x.Key == owner, ct);
        var session = pointer?.ActiveSessionId == null ? null : await db.BookingSessions.SingleOrDefaultAsync(x => x.Id == pointer.ActiveSessionId && x.ShowtimeId == id && x.Status == "Active", ct);
        return new
        {
            showtimeId = id,
            s!.MovieId,
            movieTitle = m.Title,
            roomName = room.Name,
            s.FormatCode,
            s.StartsAtUtc,
            s.EndsAtUtc,
            m.AgeRatingCode,
            allowsChild = m.AgeRatingCode is "P" or "K",
            serverNowUtc = Now,
            isOpenForSale = s.StartsAtUtc > Now && s.StartsAtUtc <= Now.AddDays(14),
            seats = seats.Select(seat => new { seat.Id, seat.Code, seat.RowLetter, seat.SeatNumber, seat.Tier, state = occupancy.FirstOrDefault(x => x.SeatId == seat.Id)is not { } held ? "Available" : held.TicketId != null ? "Sold" : held.SessionId == session?.Id ? "Mine" : "Held" }),
            session = session == null ? null : await SessionDto(session, ct)
        };
    }

    public async Task<object> Select(BookingSelection input, string owner, Guid? existingId, long? revision, CancellationToken ct)
    {
        var show = await Open(input.ShowtimeId, ct);
        var ids = input.SeatIds;
        var types = input.CustomerTypes;
        if (ids == null || types == null || ids.Length < 1 || ids.Length > 20 || ids.Length != types.Length || ids.Distinct().Count() != ids.Length || types.Any(x => x is not ("Adult" or "Child" or "Senior" or "Student")))
            Fail(400, "INVALID_SELECTION", "Choose 1Ã¢â‚¬â€œ20 distinct seats and assign one valid customer type per seat.");
        var seats = await db.Seats.Where(x => x.RoomId == show.RoomId && ids!.Contains(x.Id)).ToListAsync(ct);
        if (seats.Count != ids!.Length)
            Fail(400, "SEAT_WRONG_ROOM", "Every seat must belong to the showtime room.");
        var movie = await db.Movies.SingleAsync(x => x.Id == show.MovieId, ct);
        if (types!.Contains("Child") && movie.AgeRatingCode is not ("P" or "K"))
            Fail(409, "CUSTOMER_TYPE_NOT_ALLOWED", "Current age rating does not allow child tickets. Assign another type; existing deadline is preserved.");
        var pointer = await db.BookingOwners.SingleOrDefaultAsync(x => x.Key == owner, ct);
        var old = pointer?.ActiveSessionId == null ? null : await db.BookingSessions.SingleAsync(x => x.Id == pointer.ActiveSessionId, ct);
        BookingSession? session = null;
        if (existingId != null)
        {
            session = await Owned(existingId.Value, owner, ct);
            if (session.ShowtimeId != show.Id)
                Fail(400, "SHOWTIME_CHANGED", "Use POST to start a different showtime.");
            if (revision == null)
                Fail(428, "REVISION_REQUIRED", "If-Match revision required.");
            if (revision != session.Revision)
                Fail(409, "REVISION_CONFLICT", "Hold changed; reload.");
        }
        else if (old?.ShowtimeId == show.Id)
            session = old;
        var currentSessionId = session?.Id ?? Guid.Empty;
        if (await db.SeatOccupancies.AnyAsync(x => x.ShowtimeId == show.Id && ids.Contains(x.SeatId) && x.SessionId != currentSessionId, ct))
            Fail(409, "SEAT_UNAVAILABLE", "Seat already sold or held by another session.");
        if (pointer == null)
        {
            pointer = new BookingOwner
            {
                Key = owner
            };
            db.BookingOwners.Add(pointer);
            await db.SaveChangesAsync(ct);
        }

        if (session == null)
        {
            if (old != null)
                await Release(old, ct);
            var createdAt = Now;
            createdAt = createdAt.AddTicks(-(createdAt.Ticks % 10)); // MySQL datetime(6) precision, stable quote token after reload.
            session = new BookingSession
            {
                OwnerKey = owner,
                ShowtimeId = show.Id,
                CreatedAtUtc = createdAt,
                ExpiresAtUtc = createdAt.AddMinutes(5)
            };
            db.BookingSessions.Add(session);
            pointer.ActiveSessionId = session.Id;
            db.ShowtimeBlocks.Add(new ShowtimeBlock { ShowtimeId = show.Id, BookingSessionId = session.Id, ExpiresAtUtc = session.ExpiresAtUtc });
            await db.SaveChangesAsync(ct);
        }
        else
        {
            db.SeatOccupancies.RemoveRange(await db.SeatOccupancies.Where(x => x.SessionId == session.Id && x.TicketId == null).ToListAsync(ct));
            session.Revision++;
            await db.SaveChangesAsync(ct);
        }

        for (int i = 0; i < ids.Length; i++)
            db.SeatOccupancies.Add(new SeatOccupancy { SessionId = session.Id, ShowtimeId = show.Id, SeatId = ids[i], CustomerType = types[i] });
        await db.SaveChangesAsync(ct);
        changes.ShowtimeIds.Add(show.Id);
        return await SessionDto(session, ct);
    }

    private async Task Release(BookingSession s, CancellationToken ct)
    {
        if (s.Status != "Active")
            return;
        s.Status = "Released";
        db.BookingCartItems.RemoveRange(await db.BookingCartItems.Where(x => x.SessionId == s.Id).ToListAsync(ct));
        s.Revision++;
        db.SeatOccupancies.RemoveRange(await db.SeatOccupancies.Where(x => x.SessionId == s.Id && x.TicketId == null).ToListAsync(ct));
        db.ShowtimeBlocks.RemoveRange(await db.ShowtimeBlocks.Where(x => x.BookingSessionId == s.Id && !x.IsSold).ToListAsync(ct));
        var owner = await db.BookingOwners.SingleAsync(x => x.Key == s.OwnerKey, ct);
        if (owner.ActiveSessionId == s.Id)
            owner.ActiveSessionId = null;
        changes.ShowtimeIds.Add(s.ShowtimeId);
        await db.SaveChangesAsync(ct);
    }

    public async Task ReleaseOwned(Guid id, string owner, CancellationToken ct)
    {
        var s = await Owned(id, owner, ct, false);
        await Release(s, ct);
    }

    public async Task<BookingQuote> Quote(Guid id, string owner, CancellationToken ct) => await BuildQuote(await Owned(id, owner, ct), ct);
    private async Task<BookingQuote> BuildQuote(BookingSession session, CancellationToken ct)
    {
        var s = await Open(session.ShowtimeId, ct);
        var movie = await db.Movies.SingleAsync(x => x.Id == s.MovieId, ct);
        var assignments = await db.SeatOccupancies.Where(x => x.SessionId == session.Id && x.TicketId == null).OrderBy(x => x.SeatId).ToListAsync(ct);
        if (assignments.Count == 0)
            Fail(409, "NO_SEATS", "No selected seats.");
        if (assignments.Any(x => x.CustomerType == "Child") && movie.AgeRatingCode is not ("P" or "K"))
            Fail(409, "CUSTOMER_TYPE_NOT_ALLOWED", "Change child assignments to a permitted type. Hold and deadline remain unchanged.");
        var p = await db.PricingVersions.SingleAsync(x => x.Id == s.PricingVersionId, ct);
        var b = await db.MovieBasePriceVersions.SingleAsync(x => x.Id == s.MovieBasePriceVersionId, ct);
        bool weekend = CinemaService.Local(s.StartsAtUtc).DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
        var day = CinemaService.LocalDate(s.StartsAtUtc);
        var promotion = await (from promo in db.Promotions join pm in db.PromotionMovies on promo.Id equals pm.PromotionId where pm.MovieId == s.MovieId && promo.StartsOn <= day && promo.EndsOn >= day select promo).SingleOrDefaultAsync(ct);
        var promoDto = promotion == null ? null : new BookingPromotion(promotion.Id, promotion.Name, promotion.DiscountPercent, promotion.Revision);
        decimal discount = promotion?.DiscountPercent ?? 0;
        var food = await CartDto(session.Id, ct);
        var hidden = food.Where(x => x.IsHidden).Select(x => x.ItemId).ToArray();
        if (hidden.Length != 0) throw new CinemaRuleException(409, "FOOD_HIDDEN", "Remove or replace hidden food items. Hold deadline remains unchanged.", hidden);
        var items = new List<BookingSeatItem>();
        foreach (var a in assignments)
        {
            var seat = await db.Seats.SingleAsync(x => x.Id == a.SeatId, ct);
            decimal sur = (seat.Tier == "VIP" ? p.VipSurcharge : p.RegularSurcharge) + (s.FormatCode == "3D" ? p.ThreeDSurcharge : s.FormatCode == "IMAX" ? p.ImaxSurcharge : p.TwoDSurcharge) + (weekend ? p.WeekendSurcharge : p.WeekdaySurcharge);
            decimal factor = a.CustomerType switch
            {
                "Child" => p.ChildFactor,
                "Senior" => p.SeniorFactor,
                "Student" => p.StudentFactor,
                _ => p.AdultFactor
            };
            decimal amount = decimal.Round((b.Price + sur) * factor * (1m - discount / 100m) / 1000m, 0, MidpointRounding.AwayFromZero) * 1000m;
            items.Add(new BookingSeatItem(seat.Id, seat.Code, seat.Tier, a.CustomerType, b.Price, sur, factor, discount, amount));
        }

        var fingerprint = JsonSerializer.Serialize(new { session.Id, session.Revision, session.ExpiresAtUtc, movie.AgeRatingCode, pricingVersionId = p.Id, baseVersionId = b.Id, items, food, promotion = promoDto, ticketTotal = items.Sum(x => x.Amount), foodTotal = food.Sum(x => x.Amount) });
        string token = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fingerprint)));
        return new BookingQuote(token, items.Sum(x => x.Amount) + food.Sum(x => x.Amount), Now, session.ExpiresAtUtc, movie.AgeRatingCode, p.Id, b.Id, items, items.Sum(x => x.Amount), food.Sum(x => x.Amount), food, promoDto);
    }

    private async Task<object> SessionDto(BookingSession s, CancellationToken ct)
    {
        BookingQuote? quote = null;
        bool change = false;
        bool cartChange = false;
        try
        {
            quote = await BuildQuote(s, ct);
        }
        catch (CinemaRuleException ex)when (ex.Code is "CUSTOMER_TYPE_NOT_ALLOWED" or "FOOD_HIDDEN")
        {
            change = ex.Code == "CUSTOMER_TYPE_NOT_ALLOWED";
            cartChange = ex.Code == "FOOD_HIDDEN";
        }

        var selections = await (
            from a in db.SeatOccupancies
            join seat in db.Seats on a.SeatId equals seat.Id
            where a.SessionId == s.Id && a.TicketId == null
            orderby seat.Code
            select new
            {
                seatId = seat.Id,
                seat.Code,
                seat.Tier,
                a.CustomerType
            }

        ).ToListAsync(ct);
        var customer = await CustomerDetails(s.OwnerKey, ct);
        return new
        {
            s.Id,
            s.ShowtimeId,
            s.ExpiresAtUtc,
            serverNowUtc = Now,
            s.Revision,
            seats = selections,
            quote,
            requiresAssignmentChange = change,
            requiresCartChange = cartChange,
            cart = await CartDto(s.Id, ct),
            hiddenItemIds = (await CartDto(s.Id, ct)).Where(x => x.IsHidden).Select(x => x.ItemId).ToArray(),
            transactionCode = "PC-" + s.Id.ToString("N").ToUpperInvariant(),
            customer = new
            {
                fullName = customer.FullName,
                email = customer.Email
            }
        };
    }

    public async Task<(object Sale, bool Replay)> Pay(Guid id, string owner, BookingPayment input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.IdempotencyKey) || input.IdempotencyKey.Length > 128 || input.QuoteToken == null || input.QuoteToken.Length != 64 || input.DemoResult is not ("Success" or "Failure"))
            Fail(400, "INVALID_PAYMENT", "A valid quote token, idempotency key and demo result are required.");
        bool customer = owner.StartsWith("customer:", StringComparison.Ordinal);
        if (customer ? input.PaymentMethod != "Online" : input.PaymentMethod is not ("Cash" or "QR"))
            Fail(400, "PAYMENT_METHOD_NOT_ALLOWED", "Payment method does not match the sales channel.");
        string requestHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { id, input.QuoteToken, input.PaymentMethod, input.DemoResult }))));
        var prior = await db.BookingSales.SingleOrDefaultAsync(x => x.OwnerKey == owner && x.IdempotencyKey == input.IdempotencyKey, ct);
        if (prior != null)
        {
            if (prior.RequestHash != requestHash)
                Fail(409, "IDEMPOTENCY_CONFLICT", "Key already used for another request.");
            return (await SaleDto(prior, ct), true);
        }

        var session = await Owned(id, owner, ct);
        var quote = await BuildQuote(session, ct);
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(quote.QuoteToken), Encoding.UTF8.GetBytes(input.QuoteToken!)))
            Fail(409, "QUOTE_CHANGED", "Quote changed. Review and confirm the new quote; deadline is unchanged.");
        if (input.DemoResult == "Failure")
            Fail(409, "DEMO_PAYMENT_FAILED", "Demo payment failed. Hold remains until its original expiry.");
        var show = await Open(session.ShowtimeId, ct);
        if (show.FormatCode == "3D")
            await GlassCapacity(show, quote.Items.Count, ct);
        var room = await db.Rooms.SingleAsync(x => x.Id == show.RoomId, ct);
        var movie = await db.Movies.SingleAsync(x => x.Id == show.MovieId, ct);
        var sale = new BookingSale
        {
            SessionId = id,
            ShowtimeId = show.Id,
            OwnerKey = owner,
            IdempotencyKey = input.IdempotencyKey!,
            RequestHash = requestHash,
            PaymentMethod = input.PaymentMethod!,
            Channel = customer ? "Online" : "Counter",
            Total = quote.Total,
            TicketTotal = quote.TicketTotal,
            FoodTotal = quote.FoodTotal,
            PromotionId = quote.Promotion?.Id,
            PromotionName = quote.Promotion?.Name ?? "",
            PromotionDiscountPercent = quote.Promotion?.DiscountPercent ?? 0,
            CompletedAtUtc = Now
        };
        var details = await CustomerDetails(owner, ct);
        sale.CustomerFullName = details.FullName;
        sale.CustomerEmail = details.Email;
        db.BookingSales.Add(sale);
        await db.SaveChangesAsync(ct);
        foreach (var item in quote.Items)
        {
            var ticket = new Ticket
            {
                SaleId = sale.Id,
                ShowtimeId = show.Id,
                SeatId = item.SeatId,
                SeatCode = item.Code,
                SeatTier = item.Tier,
                CustomerType = item.CustomerType,
                MovieTitle = movie.Title,
                RoomName = room.Name,
                FormatCode = show.FormatCode,
                AgeRatingCode = movie.AgeRatingCode,
                StartsAtUtc = show.StartsAtUtc,
                EndsAtUtc = show.EndsAtUtc,
                Amount = item.Amount,
                BasePrice = item.BasePrice,
                Surcharges = item.Surcharges,
                Factor = item.Factor,
                DiscountPercent = item.DiscountPercent,
                PricingVersionId = quote.PricingVersionId,
                MovieBasePriceVersionId = quote.MovieBasePriceVersionId
            };
            ticket.TicketCode = "PC-" + ticket.Id.ToString("N").ToUpperInvariant();
            db.Tickets.Add(ticket);
            var occ = await db.SeatOccupancies.SingleAsync(x => x.SessionId == id && x.SeatId == item.SeatId, ct);
            occ.TicketId = ticket.Id;
        }

        foreach (var food in quote.FoodItems)
            db.SaleFoodItems.Add(new SaleFoodItem { SaleId = sale.Id, ItemId = food.ItemId, CategoryId = food.CategoryId, CategoryName = food.CategoryName, Name = food.Name, Description = food.Description, ImagePath = food.ImagePath, Quantity = food.Quantity, UnitPrice = food.UnitPrice, Amount = food.Amount });
        var completedAt = Now;
        if (completedAt >= session.ExpiresAtUtc || completedAt >= show.StartsAtUtc)
            Fail(410, "HOLD_EXPIRED", "Hold or sales window expired before completion.");
        sale.CompletedAtUtc = completedAt;
        session.Status = "Completed";
        session.Revision++;
        var pointer = await db.BookingOwners.SingleAsync(x => x.Key == owner, ct);
        pointer.ActiveSessionId = null;
        var block = await db.ShowtimeBlocks.SingleAsync(x => x.BookingSessionId == id, ct);
        block.IsSold = true;
        block.ExpiresAtUtc = null;
        await db.SaveChangesAsync(ct);
        changes.ShowtimeIds.Add(show.Id);
        return (await SaleDto(sale, ct), false);
    }

    private async Task GlassCapacity(Showtime candidate, int count, CancellationToken ct)
    {
        var shows = await db.Showtimes.Where(x => x.FormatCode == "3D" && x.StartsAtUtc < candidate.EndsAtUtc.AddMinutes(20) && x.EndsAtUtc.AddMinutes(20) > candidate.StartsAtUtc).ToListAsync(ct);
        var counts = await db.Tickets.Where(x => shows.Select(s => s.Id).Contains(x.ShowtimeId)).GroupBy(x => x.ShowtimeId).Select(g => new { Id = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Id, x => x.Count, ct);
        counts[candidate.Id] = counts.GetValueOrDefault(candidate.Id) + count;
        int ready = await db.GlassStocks.Where(x => x.Id == 1).Select(x => x.ReadyCount).SingleAsync(ct);
        var events = shows.SelectMany(s => new[] { (Time: s.StartsAtUtc, Delta: counts.GetValueOrDefault(s.Id)), (Time: s.EndsAtUtc.AddMinutes(20), Delta: -counts.GetValueOrDefault(s.Id)) }).OrderBy(x => x.Time).ThenBy(x => x.Delta);
        int peak = 0;
        foreach (var e in events)
        {
            peak += e.Delta;
            if (peak > ready && e.Time >= candidate.StartsAtUtc && e.Time < candidate.EndsAtUtc.AddMinutes(20))
                Fail(409, "GLASS_CAPACITY_EXCEEDED", "Not enough ready glasses for concurrent sold 3D tickets.");
        }
    }

    public async Task<object?> ReadSale(Guid id, string owner, bool employeeReader, CancellationToken ct)
    {
        var sale = await db.BookingSales.SingleOrDefaultAsync(x => x.Id == id && (employeeReader || x.OwnerKey == owner), ct);
        return sale == null ? null : await SaleDto(sale, ct);
    }

    private async Task<(string FullName, string Email)> CustomerDetails(string owner, CancellationToken ct)
    {
        if (!owner.StartsWith("customer:", StringComparison.Ordinal))
            return ("", "");
        var id = long.Parse(owner[9..], CultureInfo.InvariantCulture);
        var customer = await db.CustomerAccounts.SingleAsync(x => x.Id == id, ct);
        return (customer.FullName, customer.Email);
    }

    private async Task<object[]> TicketDtos(Guid saleId, CancellationToken ct)
    {
        var tickets = await db.Tickets.AsNoTracking().Where(x => x.SaleId == saleId).OrderBy(x => x.SeatCode).ToListAsync(ct);
        return tickets.Select(x => (object)new { x.Id, x.TicketCode, x.SaleId, x.ShowtimeId, x.SeatId, x.SeatCode, x.SeatTier, x.CustomerType, x.MovieTitle, x.RoomName, x.FormatCode, x.AgeRatingCode, x.StartsAtUtc, x.EndsAtUtc, x.Amount, x.BasePrice, x.Surcharges, x.Factor, x.DiscountPercent, x.PricingVersionId, x.MovieBasePriceVersionId, status = Now > x.EndsAtUtc ? "Finished" : "Upcoming" }).ToArray();
    }
    public async Task<object> History(string owner, bool employeeReader, int page, int pageSize, CancellationToken ct)
    {
        if (page < 1 || page > 1000000 || pageSize < 1 || pageSize > 100) Fail(400, "INVALID_PAGINATION", "Use page>=1 and pageSize 1..100.");
        var query = db.BookingSales.AsNoTracking().Where(x => employeeReader || x.OwnerKey == owner);
        int totalCount = await query.CountAsync(ct);
        var sales = await query.OrderByDescending(x => x.CompletedAtUtc).ThenByDescending(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var items = new List<object>();
        foreach (var sale in sales) items.Add(await SaleDto(sale, ct));
        return new { items, page, pageSize, totalCount };
    }
    private async Task<List<BookingFoodItem>> CartDto(Guid sessionId, CancellationToken ct)
    {
        return await (from cart in db.BookingCartItems join food in db.FoodItems on cart.ItemId equals food.Id join cat in db.FoodCategories on food.CategoryId equals cat.Id where cart.SessionId == sessionId orderby cart.ItemId select new BookingFoodItem(food.Id,cat.Id,cat.Name,food.Name,food.Description,food.ImagePath,cart.Quantity,food.Price,food.Price * cart.Quantity,food.IsHidden || food.IsDeleted,food.Revision)).ToListAsync(ct);
    }
    public async Task<object> SetCart(Guid id, string owner, BookingCartWrite input, long? revision, CancellationToken ct)
    {
        var session = await Owned(id, owner, ct);
        if (revision == null) Fail(428,"REVISION_REQUIRED","If-Match revision required.");
        if (revision != session.Revision) Fail(409,"REVISION_CONFLICT","Hold changed; reload.");
        if (input.Items == null || input.Items.Length > 99 || input.Items.Any(x => x == null || x.Quantity < 0 || x.Quantity > 99) || input.Items.Select(x => x.ItemId).Distinct().Count() != input.Items.Length || input.Items.Sum(x => (long)x.Quantity) > 99) Fail(400,"INVALID_CART","Use distinct food IDs with quantity 0..99, total <=99.");
        var kept = input.Items!.Where(x => x.Quantity > 0).ToArray();
        var ids = kept.Select(x => x.ItemId).ToArray();
        var allIds = input.Items!.Select(x => x.ItemId).ToArray();
        if (await db.FoodItems.CountAsync(x => allIds.Contains(x.Id), ct) != allIds.Length) Fail(400,"FOOD_NOT_FOUND","Unknown food item.");
        var priorIds = await db.BookingCartItems.Where(x => x.SessionId == id).Select(x => x.ItemId).ToArrayAsync(ct);
        if (await db.FoodItems.AnyAsync(x => ids.Contains(x.Id) && !priorIds.Contains(x.Id) && (x.IsHidden || x.IsDeleted), ct)) Fail(409,"FOOD_HIDDEN","Cannot add hidden food items.");
        db.BookingCartItems.RemoveRange(await db.BookingCartItems.Where(x => x.SessionId == id).ToListAsync(ct));
        await db.SaveChangesAsync(ct);
        db.BookingCartItems.AddRange(kept.Select(x => new BookingCartItem { SessionId=id,ItemId=x.ItemId,Quantity=x.Quantity }));
        session.Revision++;
        await db.SaveChangesAsync(ct);
        return await SessionDto(session, ct);
    }

    private async Task<object> SaleDto(BookingSale sale, CancellationToken ct) => new
    {
        sale.Id,
        sale.SessionId,
        sale.ShowtimeId,
        sale.PaymentMethod,
        sale.Channel,
        sale.Total,
        sale.TicketTotal,
        sale.FoodTotal,
        promotion = sale.PromotionId == null ? null : new { id = sale.PromotionId, name = sale.PromotionName, discountPercent = sale.PromotionDiscountPercent },
        foodItems = await db.SaleFoodItems.AsNoTracking().Where(x => x.SaleId == sale.Id).OrderBy(x => x.ItemId).Select(x => new { x.ItemId, x.CategoryId, x.CategoryName, x.Name, x.Description, x.ImagePath, x.Quantity, x.UnitPrice, x.Amount }).ToListAsync(ct),
        sale.CompletedAtUtc,
        customer = new
        {
            fullName = sale.CustomerFullName,
            email = sale.CustomerEmail
        },
        transactionCode = "PC-" + sale.SessionId.ToString("N").ToUpperInvariant(),
        tickets = await TicketDtos(sale.Id, ct)
    };
}

