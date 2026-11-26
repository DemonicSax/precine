using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Precine.Core.Entities;
using Precine.Infrastructure.Catalog;
using Precine.Infrastructure.Persistence;

namespace Precine.Api.Endpoints;
public static partial class CinemaEndpoints
{
    public static IEndpointRouteBuilder MapCinemaEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1");
        g.AddEndpointFilter(async (context, next) =>
        {
            try
            {
                return await next(context);
            }
            catch (CinemaRuleException ex)
            {
                var extensions = new Dictionary<string, object?> { { "code", ex.Code }, { "affectedShowtimeIds", ex.Affected } };
                if (ex.Details != null)
                    foreach (var detail in ex.Details) extensions.Add(detail.Key, detail.Value);
                return Results.Problem(statusCode: ex.Status, title: ex.Code, detail: ex.Message, extensions: extensions);
            }
        });
        MapReports(g);
        g.MapGet("/genres", async (PrecineDbContext db, CancellationToken ct) => Results.Ok(await db.Genres.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct)));
        g.MapGet("/genres/management", async (PrecineDbContext db, CancellationToken ct) => Results.Ok(await db.Genres.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct))).RequireAuthorization("genres.view");
        g.MapPost("/genres", async (GenreWrite r, PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () =>
        {
            Text(r.Name, 100);
            if (await db.Genres.AnyAsync(x => x.Name == r.Name!.Trim(), ct))
                Fail(409, "GENRE_EXISTS", "Genre exists.");
            var e = new Genre
            {
                Name = r.Name!.Trim()
            };
            db.Genres.Add(e);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/genres/{e.Id}", e);
        }, ct)).RequireAuthorization("genres.create");
        g.MapPut("/genres/{id:long}", async (long id, GenreWrite r, PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () =>
        {
            var genre = await db.Genres.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (genre is null) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(r.Name)) Fail(400, "GENRE_NAME_REQUIRED", "Nhập tên thể loại.");
            Text(r.Name, 100);
            var name = r.Name!.Trim();
            if (await db.Genres.AnyAsync(x => x.Id != id && x.Name.Trim().ToUpper() == name.ToUpper(), ct))
                Fail(409, "GENRE_EXISTS", "Tên thể loại đã tồn tại.");
            genre.Name = name;
            await db.SaveChangesAsync(ct);
            return Results.Ok(genre);
        }, ct)).RequireAuthorization("genres.edit");
        g.MapDelete("/genres/{id:long}", async (long id, PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () =>
        {
            var genre = await db.Genres.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (genre is null) return Results.NotFound();
            if (await db.MovieGenres.AnyAsync(x => x.GenreId == id, ct))
                Fail(409, "GENRE_IN_USE", "Không thể xóa thể loại đang được phim sử dụng.");
            db.Genres.Remove(genre);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }, ct)).RequireAuthorization("genres.delete");
        g.MapGet("/catalog/movies", (HttpRequest r, PrecineDbContext db, CinemaService svc, CancellationToken ct) => ListMovies(r, db, svc, true, ct));
        g.MapGet("/movies", (HttpRequest r, PrecineDbContext db, CinemaService svc, CancellationToken ct) => ListMovies(r, db, svc, false, ct)).RequireAuthorization("movies.view");
        g.MapGet("/catalog/movies/{id:long}", async (long id, PrecineDbContext db, CinemaService svc, CancellationToken ct) =>
        {
            var e = await db.Movies.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && !x.IsDeleted, ct);
            return e == null ? Results.NotFound() : Results.Ok(await MovieDto(e, db, svc, ct));
        });
        g.MapPost("/movies", CreateMovie).RequireAuthorization("movies.create");
        g.MapPut("/movies/{id:long}", UpdateMovie).RequireAuthorization("movies.edit");
        g.MapDelete("/movies/{id:long}", DeleteMovie).RequireAuthorization("movies.delete");
        g.MapGet("/rooms", async (PrecineDbContext db, CancellationToken ct) =>
        {
            var rooms = await db.Rooms.AsNoTracking().Where(x => !x.IsDeleted).OrderBy(x => x.Id).ToListAsync(ct);
            var result = new List<object>();
            foreach (var r in rooms)
                result.Add(await RoomDto(r, db, ct));
            return Results.Ok(result);
        }).RequireAuthorization("rooms.view");
        g.MapPost("/rooms", CreateRoom).RequireAuthorization("rooms.create");
        g.MapPut("/rooms/{id:long}", UpdateRoom).RequireAuthorization("rooms.edit");
        g.MapDelete("/rooms/{id:long}", DeleteRoom).RequireAuthorization("rooms.delete");
        MapSchedules(g);
        MapPrices(g);
        MapImages(g);
        MapCommerce(g);
        MapGlasses(g);
        return app;
    }

    private static void Fail(int status, string code, string message, long[]? affected = null) => throw new CinemaRuleException(status, code, message, affected);
    private static void Text(string? text, int max)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Trim().Length > max)
            Fail(400, "VALIDATION_ERROR", $"Text must contain 1–{max} characters.");
    }

    private static void Revision(HttpRequest r, long revision)
    {
        var value = r.Headers.IfMatch.ToString().Trim().Trim('"');
        if (!long.TryParse(value, out var parsed))
            Fail(428, "REVISION_REQUIRED", "If-Match revision is required.");
        if (parsed != revision)
            Fail(409, "REVISION_CONFLICT", "Data changed; reload and retry.");
    }

    private static long Employee(ClaimsPrincipal user) => long.Parse(user.FindFirstValue("accountId")!);
    private static void Formats(string[]? values)
    {
        if (values == null || values.Length == 0 || values.Distinct().Count() != values.Length || values.Any(x => x is not ("2D" or "3D" or "IMAX")))
            Fail(400, "VALIDATION_ERROR", "Choose distinct supported formats.");
    }

    private static async Task<object> RoomDto(Room r, PrecineDbContext db, CancellationToken ct) => new
    {
        r.Id,
        r.Name,
        r.Revision,
        formats = await db.RoomFormats.Where(x => x.RoomId == r.Id).OrderBy(x => x.FormatCode).Select(x => x.FormatCode).ToArrayAsync(ct),
        seatCount = await db.Seats.CountAsync(x => x.RoomId == r.Id, ct)
    };
    private static async Task<object> MovieDto(Movie m, PrecineDbContext db, CinemaService svc, CancellationToken ct) => new
    {
        m.Id,
        m.Title,
        m.Director,
        m.Cast,
        m.Description,
        m.DurationMinutes,
        m.AgeRatingCode,
        m.PosterPath,
        m.StartDate,
        m.EndDate,
        m.Revision,
        formats = await db.MovieFormats.Where(x => x.MovieId == m.Id).Select(x => x.FormatCode).ToArrayAsync(ct),
        genres = await (
            from link in db.MovieGenres
            join genre in db.Genres on link.GenreId equals genre.Id
            where link.MovieId == m.Id
            select new
            {
                genre.Id,
                genre.Name
            }

        ).ToListAsync(ct),
        basePrice = await db.MovieBasePriceVersions.Where(x => x.MovieId == m.Id && x.EffectiveAtUtc <= svc.Now).OrderByDescending(x => x.EffectiveAtUtc).Select(x => x.Price).FirstOrDefaultAsync(ct)
    };
    private static async Task<IResult> ListMovies(HttpRequest r, PrecineDbContext db, CinemaService svc, bool customer, CancellationToken ct)
    {
        var q = db.Movies.AsNoTracking().Where(x => !x.IsDeleted);
        var today = CinemaService.LocalDate(svc.Now);
        if (customer)
            q = q.Where(x => x.EndDate >= today);
        string search = r.Query["search"].ToString();
        if (search.Length > 200)
            Fail(400, "VALIDATION_ERROR", "Search too long.");
        if (search.Length > 0)
            q = q.Where(x => x.Title.Contains(search));
        if (long.TryParse(r.Query["genreId"], out var genre))
            q = q.Where(x => db.MovieGenres.Any(l => l.MovieId == x.Id && l.GenreId == genre));
        string format = r.Query["format"].ToString();
        if (format.Length > 0)
            q = q.Where(x => db.MovieFormats.Any(l => l.MovieId == x.Id && l.FormatCode == format));
        string age = r.Query["ageRating"].ToString();
        if (age.Length > 0)
            q = q.Where(x => x.AgeRatingCode == age);
        string status = r.Query["status"].ToString();
        if (status == "now-showing")
            q = q.Where(x => x.StartDate <= today && x.EndDate >= today);
        else if (status == "coming-soon")
            q = q.Where(x => x.StartDate > today);
        else if (status.Length > 0)
            Fail(400, "VALIDATION_ERROR", "Invalid status.");
        var(page, size) = Page(r);
        int total = await q.CountAsync(ct);
        var ordered = customer ? q.OrderBy(x => x.StartDate).ThenBy(x => x.Id) : q.OrderByDescending(x => x.Id);
        var movies = await ordered.Skip((page - 1) * size).Take(size).ToListAsync(ct);
        var items = new List<object>();
        foreach (var m in movies)
            items.Add(await MovieDto(m, db, svc, ct));
        return Results.Ok(new { items, total, page, pageSize = size });
    }

    private static (int, int) Page(HttpRequest r)
    {
        int page = 1, size = 20;
        if (r.Query.ContainsKey("page") && !int.TryParse(r.Query["page"], out page))
            Fail(400, "VALIDATION_ERROR", "Invalid page.");
        if (r.Query.ContainsKey("pageSize") && !int.TryParse(r.Query["pageSize"], out size))
            Fail(400, "VALIDATION_ERROR", "Invalid page size.");
        if (page < 1 || page > 100000 || size < 1 || size > 100)
            Fail(400, "VALIDATION_ERROR", "Invalid pagination.");
        return (page, size);
    }

    private static async Task<IResult> CreateRoom(RoomWrite r, PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () =>
    {
        Text(r.Name, 100);
        Formats(r.Formats);
        var e = new Room
        {
            Name = r.Name!.Trim()
        };
        db.Rooms.Add(e);
        await db.SaveChangesAsync(ct);
        for (int row = 0; row < 10; row++)
            for (int n = 1; n <= 10; n++)
                db.Seats.Add(new Seat { RoomId = e.Id, RowLetter = ((char)('A' + row)).ToString(), SeatNumber = n, Code = $"{(char)('A' + row)}{n:00}", Tier = row < 3 ? "Regular" : "VIP" });
        foreach (var f in r.Formats!)
            db.RoomFormats.Add(new RoomFormat { RoomId = e.Id, FormatCode = f });
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/rooms/{e.Id}", await RoomDto(e, db, ct));
    }, ct);
    private static async Task GuardRoom(long id, PrecineDbContext db, CinemaService svc, CancellationToken ct)
    {
        if (await db.Showtimes.AnyAsync(x => x.RoomId == id && x.StartsAtUtc > svc.Now, ct) || await db.ShowtimeBlocks.AnyAsync(x => !x.IsSold && x.ExpiresAtUtc > svc.Now && db.Showtimes.Any(s => s.Id == x.ShowtimeId && s.RoomId == id), ct))
            Fail(409, "ROOM_IN_USE", "Future showtimes or live holds block room edits.");
    }

    private static async Task<IResult> UpdateRoom(long id, RoomWrite r, HttpRequest req, PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () =>
    {
        var e = await db.Rooms.SingleOrDefaultAsync(x => x.Id == id && !x.IsDeleted, ct);
        if (e == null)
            return Results.NotFound();
        Revision(req, e.Revision);
        Text(r.Name, 100);
        Formats(r.Formats);
        await GuardRoom(id, db, svc, ct);
        e.Name = r.Name!.Trim();
        e.Revision++;
        db.RoomFormats.RemoveRange(await db.RoomFormats.Where(x => x.RoomId == id).ToListAsync(ct));
        await db.SaveChangesAsync(ct);
        foreach (var f in r.Formats!)
            db.RoomFormats.Add(new RoomFormat { RoomId = id, FormatCode = f });
        await db.SaveChangesAsync(ct);
        return Results.Ok(await RoomDto(e, db, ct));
    }, ct);
    private static async Task<IResult> DeleteRoom(long id, HttpRequest req, PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () =>
    {
        var e = await db.Rooms.SingleOrDefaultAsync(x => x.Id == id && !x.IsDeleted, ct);
        if (e == null)
            return Results.NotFound();
        Revision(req, e.Revision);
        await GuardRoom(id, db, svc, ct);
        if (await db.Showtimes.AnyAsync(x => x.RoomId == id, ct))
        {
            e.IsDeleted = true;
            e.Revision++;
        }
        else
            db.Rooms.Remove(e);
        return Results.NoContent();
    }, ct);
    private static async Task ValidateMovie(MovieWrite r, PrecineDbContext db, CancellationToken ct)
    {
        Price(r.BasePrice);
        Text(r.Title, 200);
        Text(r.Director, 200);
        Text(r.Cast, 2000);
        Text(r.Description, 10000);
        Formats(r.Formats);
        if (r.DurationMinutes < 1 || r.DurationMinutes > 600 || r.EndDate < r.StartDate || r.StartDate.Year < 2000 || r.EndDate.Year > 2200 || r.BasePrice < 0 || r.BasePrice > 100000000 || r.GenreIds == null || r.GenreIds.Length == 0 || r.GenreIds.Distinct().Count() != r.GenreIds.Length)
            Fail(400, "VALIDATION_ERROR", "Invalid movie data.");
        if (!await db.AgeRatings.AnyAsync(x => x.Code == r.AgeRatingCode, ct) || await db.Genres.CountAsync(x => r.GenreIds!.Contains(x.Id), ct) != r.GenreIds!.Length)
            Fail(400, "VALIDATION_ERROR", "Unknown age rating or genre.");
        if (!string.IsNullOrEmpty(r.PosterPath) && !await db.UploadedImages.AnyAsync(x => x.Path == r.PosterPath, ct) && !DemoPosters.Paths.Contains(r.PosterPath))
            Fail(400, "INVALID_POSTER", "Poster must be uploaded through the image endpoint.");
    }

    private static void Apply(Movie e, MovieWrite r)
    {
        e.Title = r.Title!.Trim();
        e.Director = r.Director!.Trim();
        e.Cast = r.Cast!.Trim();
        e.Description = r.Description!.Trim();
        e.DurationMinutes = r.DurationMinutes;
        e.AgeRatingCode = r.AgeRatingCode!;
        e.PosterPath = r.PosterPath ?? "";
        e.StartDate = r.StartDate;
        e.EndDate = r.EndDate;
    }

    private static async Task<IResult> CreateMovie(MovieWrite r, ClaimsPrincipal user, PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () =>
    {
        await ValidateMovie(r, db, ct);
        var e = new Movie();
        Apply(e, r);
        db.Movies.Add(e);
        await db.SaveChangesAsync(ct);
        foreach (var f in r.Formats!)
            db.MovieFormats.Add(new MovieFormat { MovieId = e.Id, FormatCode = f });
        foreach (var gen in r.GenreIds!)
            db.MovieGenres.Add(new MovieGenre { MovieId = e.Id, GenreId = gen });
        db.MovieBasePriceVersions.Add(new MovieBasePriceVersion { MovieId = e.Id, Price = r.BasePrice, EffectiveAtUtc = svc.Now, CreatedAtUtc = svc.Now, ChangedByEmployeeId = Employee(user) });
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/catalog/movies/{e.Id}", await MovieDto(e, db, svc, ct));
    }, ct);
    private static async Task<IResult> UpdateMovie(long id, MovieWrite r, HttpRequest req, PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () =>
    {
        var e = await db.Movies.SingleOrDefaultAsync(x => x.Id == id && !x.IsDeleted, ct);
        if (e == null)
            return Results.NotFound();
        Revision(req, e.Revision);
        await ValidateMovie(r, db, ct);
        var future = await db.Showtimes.Where(x => x.MovieId == id && x.StartsAtUtc > svc.Now).ToListAsync(ct);
        var bad = future.Where(x => CinemaService.LocalDate(x.StartsAtUtc) < r.StartDate || CinemaService.LocalDate(x.StartsAtUtc) > r.EndDate || !r.Formats!.Contains(x.FormatCode)).Select(x => x.Id).ToArray();
        if (bad.Length > 0)
            Fail(409, "MOVIE_SHOWTIMES_INVALID", "Movie changes invalidate future showtimes.", bad);
        if (r.DurationMinutes != e.DurationMinutes)
        {
            foreach (var s in future)
                await svc.EnsureEditable(s, ct);
            foreach (var s in future)
            {
                s.EndsAtUtc = s.StartsAtUtc.AddMinutes(r.DurationMinutes);
                s.Revision++;
            }

            await svc.ValidateSchedules(await db.Showtimes.ToListAsync(ct), ct, future);
        }

        if (e.AgeRatingCode != r.AgeRatingCode) foreach (var show in future) svc.MarkChanged(show.Id);
        Apply(e, r);
        e.Revision++;
        db.MovieFormats.RemoveRange(await db.MovieFormats.Where(x => x.MovieId == id).ToListAsync(ct));
        db.MovieGenres.RemoveRange(await db.MovieGenres.Where(x => x.MovieId == id).ToListAsync(ct));
        await db.SaveChangesAsync(ct);
        foreach (var f in r.Formats!)
            db.MovieFormats.Add(new MovieFormat { MovieId = id, FormatCode = f });
        foreach (var gen in r.GenreIds!)
            db.MovieGenres.Add(new MovieGenre { MovieId = id, GenreId = gen });
        await db.SaveChangesAsync(ct);
        return Results.Ok(await MovieDto(e, db, svc, ct));
    }, ct);
    private static async Task<IResult> DeleteMovie(long id, HttpRequest req, PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () =>
    {
        var e = await db.Movies.SingleOrDefaultAsync(x => x.Id == id && !x.IsDeleted, ct);
        if (e == null)
            return Results.NotFound();
        Revision(req, e.Revision);
        if (await db.Showtimes.AnyAsync(x => x.MovieId == id && x.StartsAtUtc > svc.Now, ct))
            Fail(409, "MOVIE_IN_USE", "Movie has future showtimes.");
        e.IsDeleted = true;
        e.Revision++;
        return Results.NoContent();
    }, ct);
}
