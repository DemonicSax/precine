using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Precine.Core.Entities;
using Precine.Infrastructure.Catalog;
using Precine.Infrastructure.Persistence;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Jpeg;

namespace Precine.Api.Demo;

// Explicit local CLI only: normal startup never imports or reschedules films.
public static class CatalogImporter
{
    public sealed record Manifest(DateTimeOffset FetchedAtUtc, Entry[] Movies);
    public sealed record Entry(string Title, string Director, string Cast, string Description,
        int DurationMinutes, string AgeRatingCode, DateOnly StartDate, DateOnly EndDate,
        string[] Genres, string[] Formats, decimal BasePrice, string PosterFile,
        string PosterSha256, string SourceUrl, string PosterSourceUrl);

    public static async Task ImportAsync(string manifestPath, PrecineDbContext db,
        CinemaService service, IWebHostEnvironment env, CancellationToken ct = default)
    {
        manifestPath = Path.GetFullPath(manifestPath);
        var manifest = JsonSerializer.Deserialize<Manifest>(await File.ReadAllTextAsync(manifestPath, ct),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException("Empty catalog manifest.");
        if (manifest.Movies.Length is < 1 or > 100 || manifest.Movies.Select(x => x.Title).Distinct().Count() != manifest.Movies.Length)
            throw new InvalidOperationException("Expected 1–100 distinct films.");
        var sourceRoot = Path.GetDirectoryName(manifestPath)! + Path.DirectorySeparatorChar;
        var mediaRoot = Path.Combine(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"), "media", "uploads");
        Directory.CreateDirectory(mediaRoot);
        var paths = new Dictionary<string, string>();
        foreach (var entry in manifest.Movies)
        {
            Validate(entry);
            var file = Path.GetFullPath(Path.Combine(sourceRoot, entry.PosterFile));
            if (!file.StartsWith(sourceRoot, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Poster must remain inside the manifest directory.");
            var bytes = await File.ReadAllBytesAsync(file, ct);
            if (bytes.Length is < 1 or > 5 * 1024 * 1024 ||
                !Convert.ToHexString(SHA256.HashData(bytes)).Equals(entry.PosterSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Poster size or digest mismatch.");
            var info = Image.Identify(bytes);
            var format = Image.DetectFormat(bytes).Name.ToUpperInvariant();
            if (format is not ("JPEG" or "PNG" or "WEBP") || info.Width > 8000 || info.Height > 8000 || (long)info.Width * info.Height > 20000000)
                throw new InvalidOperationException("Unsupported poster dimensions/format.");
            var name = "catalog-" + entry.PosterSha256.ToLowerInvariant() + ".jpg";
            var target = Path.Combine(mediaRoot, name);
            if (!File.Exists(target))
            {
                using var image = Image.Load(new DecoderOptions { MaxFrames = 1 }, bytes);
                image.Metadata.ExifProfile = null;
                image.Metadata.IccProfile = null;
                image.Metadata.XmpProfile = null;
                await image.SaveAsJpegAsync(target, new JpegEncoder { Quality = 90 }, ct);
            }
            paths[entry.Title] = "/media/uploads/" + name;
        }
        var result = await service.Write(async () =>
        {
            var beforeMovies = await db.Movies.CountAsync(ct);
            var beforeShows = await db.Showtimes.CountAsync(ct);
            var rooms = await db.Rooms.Where(r => !r.IsDeleted && db.RoomFormats.Any(f => f.RoomId == r.Id && f.FormatCode == "2D")).OrderBy(r => r.Id).ToListAsync(ct);
            if (rooms.Count == 0) throw new InvalidOperationException("No active 2D room.");
            var schedules = await db.Showtimes.ToListAsync(ct);
            var added = new List<Showtime>();
            foreach (var entry in manifest.Movies)
            {
                // Preserve pre-existing movies and schedules, including staff edits.
                if (await db.Movies.AnyAsync(m => m.Title == entry.Title, ct)) continue;
                var movie = new Movie
                {
                    Title = entry.Title, Director = entry.Director, Cast = entry.Cast,
                    Description = entry.Description, DurationMinutes = entry.DurationMinutes,
                    AgeRatingCode = entry.AgeRatingCode, PosterPath = paths[entry.Title],
                    StartDate = entry.StartDate, EndDate = entry.EndDate
                };
                db.Movies.Add(movie);
                await db.SaveChangesAsync(ct);
                db.MovieFormats.Add(new MovieFormat { MovieId = movie.Id, FormatCode = "2D" });
                foreach (var name in entry.Genres.Distinct())
                {
                    var genre = await db.Genres.SingleOrDefaultAsync(g => g.Name == name, ct);
                    if (genre == null)
                    {
                        genre = new Genre { Name = name };
                        db.Genres.Add(genre);
                        await db.SaveChangesAsync(ct);
                    }
                    db.MovieGenres.Add(new MovieGenre { MovieId = movie.Id, GenreId = genre.Id });
                }
                db.MovieBasePriceVersions.Add(new MovieBasePriceVersion
                {
                    MovieId = movie.Id, Price = entry.BasePrice, EffectiveAtUtc = service.Now, CreatedAtUtc = service.Now
                });
                if (!await db.UploadedImages.AnyAsync(i => i.Path == movie.PosterPath, ct))
                    db.UploadedImages.Add(new UploadedImage { Path = movie.PosterPath, CreatedAtUtc = service.Now });
                await db.SaveChangesAsync(ct);
                var tomorrow = CinemaService.LocalDate(service.Now).AddDays(1);
                var first = entry.StartDate > tomorrow ? entry.StartDate : tomorrow;
                Showtime? candidate = null;
                for (var date = first; date <= entry.EndDate && date <= CinemaService.LocalDate(service.Now).AddDays(13) && candidate == null; date = date.AddDays(1))
                {
                    for (var minute = 9 * 60; minute <= 22 * 60 && candidate == null; minute += 30)
                    {
                        var start = DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue).AddMinutes(minute).AddHours(-7), DateTimeKind.Utc);
                        foreach (var room in rooms)
                        {
                            var end = start.AddMinutes(movie.DurationMinutes);
                            if (schedules.Any(s => s.RoomId == room.Id && start < s.EndsAtUtc.AddMinutes(20) && end.AddMinutes(20) > s.StartsAtUtc)) continue;
                            candidate = new Showtime { MovieId = movie.Id, RoomId = room.Id, FormatCode = "2D", StartsAtUtc = start, EndsAtUtc = end };
                            break;
                        }
                    }
                }
                if (candidate == null) throw new InvalidOperationException($"No valid sample slot for {movie.Title}; import rolled back.");
                await service.LockPrices(candidate, ct);
                schedules.Add(candidate);
                added.Add(candidate);
                db.Showtimes.Add(candidate);
            }
            await service.ValidateSchedules(schedules, ct, added);
            await db.SaveChangesAsync(ct);
            return new { addedMovies = await db.Movies.CountAsync(ct) - beforeMovies,
                addedShowtimes = await db.Showtimes.CountAsync(ct) - beforeShows,
                totalMovies = await db.Movies.CountAsync(ct), totalShowtimes = await db.Showtimes.CountAsync(ct) };
        }, ct);
        Console.WriteLine("Catalog import PASS: " + JsonSerializer.Serialize(result));
    }

    private static void Validate(Entry e)
    {
        if (string.IsNullOrWhiteSpace(e.Title) || e.Title.Length > 200 || string.IsNullOrWhiteSpace(e.Director) || e.Director.Length > 200 ||
            string.IsNullOrWhiteSpace(e.Cast) || e.Cast.Length > 2000 || string.IsNullOrWhiteSpace(e.Description) || e.Description.Length > 10000 ||
            e.DurationMinutes is < 1 or > 600 || e.AgeRatingCode is not ("P" or "K" or "T13" or "T16" or "T18") || e.EndDate < e.StartDate ||
            e.BasePrice <= 0 || decimal.Round(e.BasePrice, 2) != e.BasePrice || e.Genres.Length == 0 || e.Genres.Any(g => string.IsNullOrWhiteSpace(g) || g.Length > 100) ||
            e.Formats.Length != 1 || e.Formats[0] != "2D" || e.PosterSha256.Length != 64 || e.PosterSha256.Any(c => !Uri.IsHexDigit(c)))
            throw new InvalidOperationException("Invalid curated movie record.");
    }
}
