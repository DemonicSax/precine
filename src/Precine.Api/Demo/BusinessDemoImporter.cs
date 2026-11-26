using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Precine.Core.Entities;
using Precine.Infrastructure.Catalog;
using Precine.Infrastructure.Persistence;
using SixLabors.ImageSharp;

namespace Precine.Api.Demo;

// Explicit demo CLI only. Historical sales are synthetic snapshots, never scraped customer data.
public static class BusinessDemoImporter
{
    private const string Marker = "demo:business:v1";
    public sealed record FoodManifest(FoodEntry[] Items);
    public sealed record FoodEntry(string Name, string Category, string Description, decimal Price,
        string ImageFile, string ImageSha256, string SourceUrl);
    public sealed record PlannedShow(Movie Movie, Room Room, DateTime Start, int Orders);
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static IReadOnlyList<PlannedShow> Plan(DateTime now, IReadOnlyList<Movie> movies,
        IReadOnlyList<Room> rooms, IReadOnlyList<Showtime> existing)
    {
        var today = CinemaService.LocalDate(now);
        var plan = new List<PlannedShow>();
        for (var day = -29; day <= 7; day++)
        {
            var date = today.AddDays(day);
            var available = movies.Where(m => !m.IsDeleted && m.StartDate <= date && m.EndDate >= date)
                .OrderBy(m => m.Id).ToArray();
            if (available.Length == 0) continue;
            for (var roomIndex = 0; roomIndex < rooms.Count; roomIndex++)
            foreach (var hour in new[] { 10, 14, 18 })
            {
                var movie = available[((day + 29) * 3 + roomIndex + hour / 4) % available.Length];
                var start = DateTime.SpecifyKind(date.ToDateTime(new TimeOnly(hour, 0)).AddHours(-7), DateTimeKind.Utc);
                var end = start.AddMinutes(movie.DurationMinutes);
                var room = rooms[roomIndex];
                if (movie.DurationMinutes is < 1 or > 220) continue;
                if (existing.Any(s => s.RoomId == room.Id && start < s.EndsAtUtc.AddMinutes(20) && end.AddMinutes(20) > s.StartsAtUtc)
                    || plan.Any(s => s.Room.Id == room.Id && start < s.Start.AddMinutes(s.Movie.DurationMinutes + 20) && end.AddMinutes(20) > s.Start)) continue;
                var weekend = date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
                plan.Add(new(movie, room, start, start > now ? 2 : (weekend ? 9 : 5) + roomIndex % 3));
            }
        }
        return plan;
    }

    public static async Task ImportAsync(string foodPath, string catalogPath, PrecineDbContext db,
        CinemaService service, IWebHostEnvironment env, CancellationToken ct = default)
    {
        if (db.Database.GetDbConnection().Database != "precine_demo")
            throw new InvalidOperationException("Business demo import is limited to precine_demo.");
        var food = JsonSerializer.Deserialize<FoodManifest>(await File.ReadAllTextAsync(foodPath, ct), Json)
            ?? throw new InvalidOperationException("Missing food manifest.");
        var catalog = JsonSerializer.Deserialize<CatalogImporter.Manifest>(await File.ReadAllTextAsync(catalogPath, ct), Json)
            ?? throw new InvalidOperationException("Missing catalog manifest.");
        Validate(food);
        var imagePaths = await PrepareImages(foodPath, food, env, ct);
        var result = await service.Write(async () =>
        {
            if (await db.BookingOwners.AnyAsync(x => x.Key == Marker, ct))
                return new { alreadySeeded = true, showtimes = 0, sales = 0, tickets = 0, foodItems = 0, customers = 0 };
            var titles = catalog.Movies.Select(m => m.Title).ToArray();
            var movies = await db.Movies.Where(m => !m.IsDeleted && titles.Contains(m.Title)).ToListAsync(ct);
            var rooms = await db.Rooms.Where(r => !r.IsDeleted && db.RoomFormats.Any(f => f.RoomId == r.Id && f.FormatCode == "2D"))
                .OrderBy(r => r.Id).Take(5).ToListAsync(ct);
            var existing = await db.Showtimes.ToListAsync(ct);
            var plan = Plan(service.Now, movies, rooms, existing);
            if (plan.Count == 0) throw new InvalidOperationException("No suitable film dates/rooms for business demo; refresh the real catalog snapshot.");
            var now = service.Now;
            var categories = await db.FoodCategories.ToListAsync(ct);
            var items = new List<FoodItem>();
            foreach (var entry in food.Items)
            {
                var item = await db.FoodItems.SingleOrDefaultAsync(x => x.Name == entry.Name, ct);
                if (item == null)
                {
                    var category = categories.SingleOrDefault(x => x.Name == entry.Category);
                    if (category == null)
                    {
                        category = new FoodCategory { Name = entry.Category };
                        db.FoodCategories.Add(category); categories.Add(category);
                        await db.SaveChangesAsync(ct);
                    }
                    item = new FoodItem { CategoryId = category.Id, Name = entry.Name,
                        Description = entry.Description, Price = entry.Price, ImagePath = imagePaths[entry.Name] };
                    db.FoodItems.Add(item);
                    if (!await db.UploadedImages.AnyAsync(i => i.Path == item.ImagePath, ct))
                        db.UploadedImages.Add(new UploadedImage { Path = item.ImagePath, CreatedAtUtc = now });
                    await db.SaveChangesAsync(ct);
                }
                if (!item.IsDeleted && !item.IsHidden) items.Add(item);
            }
            if (items.Count == 0) throw new InvalidOperationException("No available F&B items; existing hidden/deleted items were preserved.");

            // Backdated fixture versions support history without replacing any existing price version.
            var first = plan.Min(p => p.Start).AddMinutes(-1);
            if (!await db.PricingVersions.AnyAsync(p => p.EffectiveAtUtc <= first, ct))
                db.PricingVersions.Add(new PricingVersion { EffectiveAtUtc = first, CreatedAtUtc = now,
                    VipSurcharge = 20000, ThreeDSurcharge = 30000, ImaxSurcharge = 50000, WeekendSurcharge = 10000 });
            foreach (var movie in plan.Select(p => p.Movie).DistinctBy(m => m.Id))
            {
                var effective = plan.Where(p => p.Movie.Id == movie.Id).Min(p => p.Start).AddMinutes(-1);
                if (!await db.MovieBasePriceVersions.AnyAsync(p => p.MovieId == movie.Id && p.EffectiveAtUtc <= effective, ct))
                    db.MovieBasePriceVersions.Add(new MovieBasePriceVersion { MovieId = movie.Id, Price = 70000,
                        EffectiveAtUtc = effective, CreatedAtUtc = now });
            }
            await db.SaveChangesAsync(ct);

            var today = CinemaService.LocalDate(now);
            foreach (var (name, from, to, discount) in new[]
                { ("Precine demo • Tuần lễ điện ảnh", -29, -7, 15m),
                  ("Precine demo • Ưu đãi mùa thu", -6, 2, 10m),
                  ("Precine demo • Đón phim mới", 3, 7, 12m) })
            {
                var promotion = await db.Promotions.SingleOrDefaultAsync(p => p.Name == name, ct);
                if (promotion != null) continue;
                promotion = new Promotion { Name = name, StartsOn = today.AddDays(from),
                    EndsOn = today.AddDays(to), DiscountPercent = discount };
                var eligible = new List<Movie>();
                foreach (var movie in movies)
                    if (!await (from pm in db.PromotionMovies join pr in db.Promotions on pm.PromotionId equals pr.Id
                        where pm.MovieId == movie.Id && pr.StartsOn <= promotion.EndsOn && pr.EndsOn >= promotion.StartsOn
                        select pm).AnyAsync(ct)) eligible.Add(movie);
                if (eligible.Count == 0) continue;
                db.Promotions.Add(promotion); await db.SaveChangesAsync(ct);
                foreach (var movie in eligible) db.PromotionMovies.Add(new PromotionMovie { PromotionId = promotion.Id, MovieId = movie.Id });
                await db.SaveChangesAsync(ct);
            }

            var customers = new List<CustomerAccount>();
            var hasher = new PasswordHasher<CustomerAccount>();
            string[] surnames = ["Nguyễn", "Trần", "Lê", "Phạm", "Hoàng", "Vũ"];
            string[] names = ["Minh Anh", "Quang Huy", "Thu Hà", "Gia Bảo", "Hải Đăng", "Ngọc Mai", "Thanh Sơn", "Bảo Ngọc"];
            for (var i = 1; i <= 120; i++)
            {
                var email = $"demo.viewer{i:000}@example.test";
                var customer = await db.CustomerAccounts.SingleOrDefaultAsync(x => x.EmailNormalized == email.ToUpperInvariant(), ct);
                if (customer == null)
                {
                    customer = new CustomerAccount { Email = email, EmailNormalized = email.ToUpperInvariant(),
                        FullName = $"{surnames[i % surnames.Length]} {names[i % names.Length]} (demo)" };
                    customer.PasswordHash = hasher.HashPassword(customer, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
                    db.CustomerAccounts.Add(customer);
                }
                customers.Add(customer);
            }
            await db.SaveChangesAsync(ct);
            var staff = await db.EmployeeAccounts.Where(x => x.Role.Name == "Staff" && x.IsActive).OrderBy(x => x.Id).FirstOrDefaultAsync(ct);
            // A counter snapshot can outlive an employee account; never create privileged login credentials.
            var counterOwner = staff == null ? "demo:business:counter" : $"employee:{staff.Id}";
            foreach (var key in customers.Select(c => $"customer:{c.Id}").Append(counterOwner))
                if (!await db.BookingOwners.AnyAsync(o => o.Key == key, ct)) db.BookingOwners.Add(new BookingOwner { Key = key });
            await db.SaveChangesAsync(ct);

            var pricing = await db.PricingVersions.ToListAsync(ct);
            var basePrices = await db.MovieBasePriceVersions.ToListAsync(ct);
            var roomIds = rooms.Select(r => r.Id).ToArray();
            var seats = await db.Seats.Where(s => roomIds.Contains(s.RoomId)).OrderBy(s => s.RowLetter).ThenBy(s => s.SeatNumber).ToListAsync(ct);
            if (roomIds.Any(id => !seats.Any(s => s.RoomId == id)))
                throw new InvalidOperationException("A selected room has no seats; business demo rolled back.");
            var promotions = await db.Promotions.ToListAsync(ct);
            var promotionMovies = await db.PromotionMovies.ToListAsync(ct);
            var random = new Random(20261008);
            int salesCount = 0, ticketsCount = 0;
            var addedShows = new List<Showtime>();
            foreach (var p in plan)
            {
                var show = new Showtime { MovieId = p.Movie.Id, RoomId = p.Room.Id, FormatCode = "2D",
                    StartsAtUtc = p.Start, EndsAtUtc = p.Start.AddMinutes(p.Movie.DurationMinutes) };
                await service.LockPrices(show, ct);
                db.Showtimes.Add(show); await db.SaveChangesAsync(ct); addedShows.Add(show);
                var availableSeats = seats.Where(s => s.RoomId == p.Room.Id).OrderBy(_ => random.Next()).ToArray();
                var localDate = CinemaService.LocalDate(p.Start);
                var promotion = promotions.Where(pr => pr.StartsOn <= localDate && pr.EndsOn >= localDate
                    && promotionMovies.Any(pm => pm.MovieId == p.Movie.Id && pm.PromotionId == pr.Id)).SingleOrDefault();
                var price = pricing.Single(v => v.Id == show.PricingVersionId);
                var basePrice = basePrices.Single(v => v.Id == show.MovieBasePriceVersionId);
                var usedSeats = 0;
                for (var order = 0; order < p.Orders && usedSeats < availableSeats.Length; order++)
                {
                    var buyer = customers[(salesCount * 17 + order) % customers.Count];
                    var online = salesCount % 5 < 2;
                    var owner = online ? $"customer:{buyer.Id}" : counterOwner;
                    var paid = p.Start > now ? now.AddMinutes(-order - 1) : p.Start.AddMinutes(-30 - order * 2);
                    var session = new BookingSession { OwnerKey = owner, ShowtimeId = show.Id,
                        Status = "Completed", Revision = 2, CreatedAtUtc = paid.AddMinutes(-1), ExpiresAtUtc = paid.AddMinutes(4) };
                    var sale = new BookingSale { SessionId = session.Id, ShowtimeId = show.Id, OwnerKey = owner,
                        IdempotencyKey = $"demo-business-v1-{salesCount:000000}", RequestHash = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"demo-business-v1-{salesCount}"))),
                        Channel = online ? "Online" : "Counter", PaymentMethod = online ? "Online" : salesCount % 3 == 0 ? "QR" : "Cash",
                        CustomerFullName = online ? buyer.FullName : "", CustomerEmail = online ? buyer.Email : "",
                        CompletedAtUtc = paid, PromotionId = promotion?.Id, PromotionName = promotion?.Name ?? "",
                        PromotionDiscountPercent = promotion?.DiscountPercent ?? 0 };
                    db.BookingSessions.Add(session); db.BookingSales.Add(sale);
                    db.ShowtimeBlocks.Add(new ShowtimeBlock { ShowtimeId = show.Id, BookingSessionId = session.Id, IsSold = true });
                    var party = Math.Min(random.Next(1, 5), availableSeats.Length - usedSeats);
                    for (var n = 0; n < party; n++)
                    {
                        var seat = availableSeats[usedSeats++];
                        var type = n == party - 1 && (p.Movie.AgeRatingCode is "P" or "K") && order % 4 == 0 ? "Child"
                            : order % 5 == 0 ? "Student" : order % 7 == 0 ? "Senior" : "Adult";
                        var ticket = Snapshot(p.Movie, p.Room, show, seat, sale, price, basePrice, type);
                        db.Tickets.Add(ticket); sale.TicketTotal += ticket.Amount; ticketsCount++;
                        db.SeatOccupancies.Add(new SeatOccupancy { ShowtimeId = show.Id, SeatId = seat.Id,
                            SessionId = session.Id, TicketId = ticket.Id, CustomerType = type });
                    }
                    if (order % 3 != 0)
                    {
                        var item = items[random.Next(items.Count)];
                        var category = categories.Single(c => c.Id == item.CategoryId);
                        var quantity = random.Next(1, 3);
                        db.SaleFoodItems.Add(new SaleFoodItem { SaleId = sale.Id, ItemId = item.Id, CategoryId = category.Id,
                            CategoryName = category.Name, Name = item.Name, Description = item.Description, ImagePath = item.ImagePath,
                            Quantity = quantity, UnitPrice = item.Price, Amount = quantity * item.Price });
                        sale.FoodTotal = quantity * item.Price;
                    }
                    sale.Total = sale.TicketTotal + sale.FoodTotal; salesCount++;
                }
                await db.SaveChangesAsync(ct);
            }
            await service.ValidateSchedules(existing.Concat(addedShows).ToArray(), ct, addedShows);
            db.BookingOwners.Add(new BookingOwner { Key = Marker });
            return new { alreadySeeded = false, showtimes = addedShows.Count, sales = salesCount,
                tickets = ticketsCount, foodItems = items.Count, customers = customers.Count };
        }, ct);
        Console.WriteLine("Business demo import PASS: " + JsonSerializer.Serialize(result));
    }

    public static Ticket Snapshot(Movie movie, Room room, Showtime show, Seat seat, BookingSale sale,
        PricingVersion price, MovieBasePriceVersion basePrice, string customerType)
    {
        var weekend = CinemaService.Local(show.StartsAtUtc).DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
        var surcharge = (seat.Tier == "VIP" ? price.VipSurcharge : price.RegularSurcharge)
            + price.TwoDSurcharge + (weekend ? price.WeekendSurcharge : price.WeekdaySurcharge);
        var factor = customerType switch { "Child" => price.ChildFactor, "Student" => price.StudentFactor,
            "Senior" => price.SeniorFactor, _ => price.AdultFactor };
        var amount = decimal.Round((basePrice.Price + surcharge) * factor * (1 - sale.PromotionDiscountPercent / 100) / 1000,
            0, MidpointRounding.AwayFromZero) * 1000;
        var ticket = new Ticket { SaleId = sale.Id, ShowtimeId = show.Id, SeatId = seat.Id, SeatCode = seat.Code,
            SeatTier = seat.Tier, CustomerType = customerType, MovieTitle = movie.Title, RoomName = room.Name,
            FormatCode = show.FormatCode, AgeRatingCode = movie.AgeRatingCode, StartsAtUtc = show.StartsAtUtc,
            EndsAtUtc = show.EndsAtUtc, Amount = amount, BasePrice = basePrice.Price, Surcharges = surcharge,
            Factor = factor, DiscountPercent = sale.PromotionDiscountPercent, PricingVersionId = price.Id,
            MovieBasePriceVersionId = basePrice.Id };
        ticket.TicketCode = "PC-" + ticket.Id.ToString("N").ToUpperInvariant();
        return ticket;
    }

    public static void Validate(FoodManifest manifest)
    {
        if (manifest.Items is not { Length: >= 1 and <= 50 } || manifest.Items.Select(i => i.Name.ToUpperInvariant()).Distinct().Count() != manifest.Items.Length)
            throw new InvalidOperationException("Expected distinct food records.");
        foreach (var i in manifest.Items)
            if (string.IsNullOrWhiteSpace(i.Name) || i.Name.Length > 200 || string.IsNullOrWhiteSpace(i.Category)
                || i.Category.Length > 100 || i.Description.Length > 2000 || i.Price <= 0 || decimal.Round(i.Price, 2) != i.Price
                || i.ImageSha256.Length != 64 || i.ImageSha256.Any(c => !Uri.IsHexDigit(c))
                || !Uri.TryCreate(i.SourceUrl, UriKind.Absolute, out var uri) || uri.Scheme != "https"
                || uri.Host is not ("www.cgv.vn" or "cinestar.com.vn"))
                throw new InvalidOperationException("Invalid attributed food record.");
    }

    private static async Task<Dictionary<string, string>> PrepareImages(string manifestPath, FoodManifest food,
        IWebHostEnvironment env, CancellationToken ct)
    {
        var sourceRoot = Path.GetDirectoryName(Path.GetFullPath(manifestPath))! + Path.DirectorySeparatorChar;
        var mediaRoot = Path.Combine(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"), "media", "uploads");
        Directory.CreateDirectory(mediaRoot);
        var paths = new Dictionary<string, string>();
        foreach (var entry in food.Items)
        {
            var file = Path.GetFullPath(Path.Combine(sourceRoot, entry.ImageFile));
            if (!file.StartsWith(sourceRoot, StringComparison.OrdinalIgnoreCase) || new FileInfo(file).Length is < 1 or > 5 * 1024 * 1024)
                throw new InvalidOperationException("Food image must remain inside the manifest folder and within 5MiB.");
            var bytes = await File.ReadAllBytesAsync(file, ct);
            if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(entry.ImageSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Food image hash mismatch.");
            var info = Image.Identify(bytes);
            if (Image.DetectFormat(bytes).Name != "PNG" || info.Width > 8000 || info.Height > 8000 || (long)info.Width * info.Height > 20000000)
                throw new InvalidOperationException("Unsupported food image.");
            var name = "demo-food-" + entry.ImageSha256.ToLowerInvariant() + ".png";
            using var image = Image.Load(new SixLabors.ImageSharp.Formats.DecoderOptions { MaxFrames = 1 }, bytes);
            image.Metadata.ExifProfile = null; image.Metadata.XmpProfile = null; image.Metadata.IccProfile = null;
            await image.SaveAsPngAsync(Path.Combine(mediaRoot, name), ct);
            paths.Add(entry.Name, "/media/uploads/" + name);
        }
        return paths;
    }
}
