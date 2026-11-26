using Microsoft.EntityFrameworkCore;
using Precine.Core.Entities;
using Precine.Infrastructure.Catalog;
using Precine.Infrastructure.Persistence;

namespace Precine.Api.Endpoints;
public static partial class CinemaEndpoints
{
    private static void MapSchedules(RouteGroupBuilder g)
    {
        g.MapGet("/showtimes", ListShowtimes).RequireAuthorization("showtimes.view");
        g.MapGet("/showtimes/edit-options", async (PrecineDbContext db, CancellationToken ct) => Results.Ok(new
        {
            movies = await db.Movies.AsNoTracking().Where(x => !x.IsDeleted).OrderBy(x => x.Id)
                .Select(x => new { x.Id, x.Title, x.DurationMinutes, formats = db.MovieFormats.Where(f => f.MovieId == x.Id).OrderBy(f => f.FormatCode).Select(f => f.FormatCode).ToArray() }).ToArrayAsync(ct),
            rooms = await db.Rooms.AsNoTracking().Where(x => !x.IsDeleted).OrderBy(x => x.Id)
                .Select(x => new { x.Id, x.Name, formats = db.RoomFormats.Where(f => f.RoomId == x.Id).OrderBy(f => f.FormatCode).Select(f => f.FormatCode).ToArray() }).ToArrayAsync(ct)
        })).RequireAuthorization("ShowtimeEditOptions");
        g.MapGet("/showtimes/room-schedule", RoomSchedule).RequireAuthorization("ShowtimeEditOptions");
        g.MapGet("/catalog/movies/{id:long}/showtimes", async (long id, PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () =>
        {
            var now = svc.Now;
            var rows = await db.Showtimes.Where(x => x.MovieId == id && x.StartsAtUtc > now && x.StartsAtUtc <= now.AddDays(14) && db.Movies.Any(m => m.Id == id && !m.IsDeleted)).OrderBy(x => x.StartsAtUtc).ToListAsync(ct);
            var items = new List<object>();
            foreach (var s in rows)
                items.Add(await ShowtimeDto(s, db, svc, ct));
            return Results.Ok(items);
        }, ct));
        g.MapPost("/showtimes", CreateShowtime).RequireAuthorization("showtimes.create");
        g.MapPut("/showtimes/{id:long}", UpdateShowtime).RequireAuthorization("showtimes.edit");
        g.MapDelete("/showtimes/{id:long}", DeleteShowtime).RequireAuthorization("showtimes.delete");
        g.MapGet("/showtimes/{id:long}/quote", Quote);
    }

    private static async Task<IResult> RoomSchedule(long roomId, DateOnly date, HttpRequest request, PrecineDbContext db, CancellationToken ct)
    {
        if (date.Year < 2 || date.Year >= 9999)
            Fail(400, "VALIDATION_ERROR", "Invalid schedule date.");
        if (!await db.Rooms.AnyAsync(x => x.Id == roomId && !x.IsDeleted, ct))
            Fail(404, "NOT_FOUND", "Room not found.");
        var from = DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue).AddHours(-7), DateTimeKind.Utc);
        var to = from.AddDays(1);
        var query = db.Showtimes.AsNoTracking().Where(x => x.RoomId == roomId && x.StartsAtUtc < to && x.EndsAtUtc.AddMinutes(20) > from);
        var (page, size) = Page(request);
        var total = await query.CountAsync(ct);
        var items = await (from show in query
                           join movie in db.Movies on show.MovieId equals movie.Id
                           orderby show.StartsAtUtc, show.Id
                           select new { show.Id, movieTitle = movie.Title, show.FormatCode, show.StartsAtUtc, show.EndsAtUtc })
            .Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        return Results.Ok(new { items, total, page, pageSize = size });
    }

    private static async Task<object> ShowtimeDto(Showtime s, PrecineDbContext db, CinemaService svc, CancellationToken ct) => new
    {
        s.Id,
        s.MovieId,
        movieTitle = await db.Movies.Where(x => x.Id == s.MovieId).Select(x => x.Title).SingleAsync(ct),
        s.RoomId,
        roomName = await db.Rooms.Where(x => x.Id == s.RoomId).Select(x => x.Name).SingleAsync(ct),
        s.FormatCode,
        s.StartsAtUtc,
        s.EndsAtUtc,
        s.Revision,
        s.PricingVersionId,
        s.MovieBasePriceVersionId,
        isOpenForSale = s.StartsAtUtc > svc.Now && s.StartsAtUtc <= svc.Now.AddDays(14),
        state = svc.Now < s.StartsAtUtc ? "Upcoming" : svc.Now < s.EndsAtUtc ? "Showing" : "Ended"
    };
    private static async Task<IResult> ListShowtimes(HttpRequest r, PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () =>
    {
        var q = db.Showtimes.AsQueryable();
        if (long.TryParse(r.Query["movieId"], out var movie))
            q = q.Where(x => x.MovieId == movie);
        if (long.TryParse(r.Query["roomId"], out var room))
            q = q.Where(x => x.RoomId == room);
        foreach (var key in new[]
        {
            "from",
            "to"
        }

        )
            if (r.Query.ContainsKey(key))
            {
                if (!DateTime.TryParse(r.Query[key], null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var time))
                    Fail(400, "VALIDATION_ERROR", "Invalid date filter.");
                q = key == "from" ? q.Where(x => x.StartsAtUtc >= time) : q.Where(x => x.StartsAtUtc <= time);
            }

        var(page, size) = Page(r);
        var total = await q.CountAsync(ct);
        var rows = await q.OrderBy(x => x.StartsAtUtc).ThenBy(x => x.Id).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        var items = new List<object>();
        foreach (var s in rows)
            items.Add(await ShowtimeDto(s, db, svc, ct));
        return Results.Ok(new { items, total, page, pageSize = size });
    }, ct);
    private static async Task<Showtime> Candidate(ShowtimeWrite r, PrecineDbContext db, CinemaService svc, CancellationToken ct)
    {
        if (r.StartsAtUtc.Kind != DateTimeKind.Utc || r.StartsAtUtc <= svc.Now)
            Fail(400, "SHOWTIME_IN_PAST", "Start must be UTC and strictly after server time.");
        var movie = await db.Movies.SingleOrDefaultAsync(x => x.Id == r.MovieId && !x.IsDeleted, ct);
        var room = await db.Rooms.SingleOrDefaultAsync(x => x.Id == r.RoomId && !x.IsDeleted, ct);
        if (movie == null || room == null)
            Fail(400, "INVALID_MOVIE_ROOM", "Choose an active movie and room.");
        var local = CinemaService.Local(r.StartsAtUtc);
        var date = DateOnly.FromDateTime(local);
        if (local.TimeOfDay < TimeSpan.FromHours(8) || local.TimeOfDay > TimeSpan.FromHours(23) || date < movie!.StartDate || date > movie.EndDate)
            Fail(400, "INVALID_SHOWTIME_WINDOW", "Start outside cinema operating hours or movie dates.");
        if (!await db.MovieFormats.AnyAsync(x => x.MovieId == r.MovieId && x.FormatCode == r.FormatCode, ct) || !await db.RoomFormats.AnyAsync(x => x.RoomId == r.RoomId && x.FormatCode == r.FormatCode, ct))
            Fail(400, "FORMAT_NOT_SUPPORTED", "Format must be supported by movie and room.");
        return new Showtime
        {
            MovieId = r.MovieId,
            RoomId = r.RoomId,
            FormatCode = r.FormatCode!,
            StartsAtUtc = r.StartsAtUtc,
            EndsAtUtc = r.StartsAtUtc.AddMinutes(movie!.DurationMinutes)
        };
    }

    private static async Task<IResult> CreateShowtime(ShowtimeWrite r, PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () =>
    {
        var s = await Candidate(r, db, svc, ct);
        var all = await db.Showtimes.ToListAsync(ct);
        all.Add(s);
        await svc.ValidateSchedules(all, ct, new[] { s });
        await svc.LockPrices(s, ct);
        db.Showtimes.Add(s);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/showtimes/{s.Id}", await ShowtimeDto(s, db, svc, ct));
    }, ct);
    private static async Task<IResult> UpdateShowtime(long id, ShowtimeWrite r, HttpRequest req, PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () =>
    {
        var e = await db.Showtimes.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (e == null)
            return Results.NotFound();
        Revision(req, e.Revision);
        await svc.EnsureEditable(e, ct);
        var s = await Candidate(r, db, svc, ct);
        s.Id = id;
        var all = await db.Showtimes.Where(x => x.Id != id).ToListAsync(ct);
        all.Add(s);
        await svc.ValidateSchedules(all, ct, new[] { s });
        bool repricing = e.MovieId != s.MovieId || e.StartsAtUtc != s.StartsAtUtc;
        e.MovieId = s.MovieId;
        e.RoomId = s.RoomId;
        e.FormatCode = s.FormatCode;
        e.StartsAtUtc = s.StartsAtUtc;
        e.EndsAtUtc = s.EndsAtUtc;
        e.Revision++;
        if (repricing)
        {
            e.PricingVersionId = null;
            e.MovieBasePriceVersionId = null;
            await svc.LockPrices(e, ct);
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(await ShowtimeDto(e, db, svc, ct));
    }, ct);
    private static async Task<IResult> DeleteShowtime(long id, HttpRequest req, PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () =>
    {
        var e = await db.Showtimes.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (e == null)
            return Results.NotFound();
        Revision(req, e.Revision);
        await svc.EnsureEditable(e, ct);
        db.ShowtimeBlocks.RemoveRange(await db.ShowtimeBlocks.Where(x => x.ShowtimeId == id && !x.IsSold).ToListAsync(ct));
        db.BookingSessions.RemoveRange(await db.BookingSessions.Where(x => x.ShowtimeId == id && x.Status != "Completed").ToListAsync(ct));
        db.Showtimes.Remove(e);
        return Results.NoContent();
    }, ct);
    private static async Task<IResult> Quote(long id, HttpRequest req, PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () =>
    {
        var s = await db.Showtimes.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (s == null)
            return Results.NotFound();
        if (s.StartsAtUtc <= svc.Now || s.StartsAtUtc > svc.Now.AddDays(14))
            Fail(409, "SHOWTIME_NOT_OPEN", "Showtime is not open for sales.");
        string tier = req.Query["seatTier"].ToString(), type = req.Query["customerType"].ToString();
        if (tier is not ("Regular" or "VIP") || type is not ("Adult" or "Child" or "Senior" or "Student"))
            Fail(400, "VALIDATION_ERROR", "Invalid seat tier or customer type.");
        var movie = await db.Movies.SingleAsync(x => x.Id == s.MovieId, ct);
        if (type == "Child" && !await db.AgeRatings.Where(x => x.Code == movie.AgeRatingCode).Select(x => x.AllowsChild).SingleAsync(ct))
            Fail(409, "CUSTOMER_TYPE_NOT_ALLOWED", "Current age rating does not allow child tickets.");
        var p = await db.PricingVersions.SingleAsync(x => x.Id == s.PricingVersionId, ct);
        var b = await db.MovieBasePriceVersions.SingleAsync(x => x.Id == s.MovieBasePriceVersionId, ct);
        var weekend = CinemaService.Local(s.StartsAtUtc).DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
        decimal surcharge = (tier == "VIP" ? p.VipSurcharge : p.RegularSurcharge) + (s.FormatCode == "3D" ? p.ThreeDSurcharge : s.FormatCode == "IMAX" ? p.ImaxSurcharge : p.TwoDSurcharge) + (weekend ? p.WeekendSurcharge : p.WeekdaySurcharge);
        decimal factor = type switch
        {
            "Child" => p.ChildFactor,
            "Senior" => p.SeniorFactor,
            "Student" => p.StudentFactor,
            _ => p.AdultFactor
        };
        decimal amount = decimal.Round((b.Price + surcharge) * factor / 1000m, 0, MidpointRounding.AwayFromZero) * 1000m;
        return Results.Ok(new { amount, basePrice = b.Price, surcharges = surcharge, factor, discountPercent = 0, s.PricingVersionId, s.MovieBasePriceVersionId, serverNowUtc = svc.Now });
    }, ct);
}
