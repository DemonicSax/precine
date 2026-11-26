using Microsoft.EntityFrameworkCore;
using Precine.Core.Entities;
using Precine.Infrastructure.Persistence;

namespace Precine.Infrastructure.Seeding;
public static class CatalogDemoSeeder
{
    public static async Task SeedAsync(PrecineDbContext db, CancellationToken ct)
    {
        if (await db.Movies.AnyAsync(ct))
            return;
        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(now.AddHours(7));
        if (!await db.PricingVersions.AnyAsync(ct))
            db.PricingVersions.Add(new PricingVersion { EffectiveAtUtc = now, CreatedAtUtc = now, VipSurcharge = 20000, ThreeDSurcharge = 30000, ImaxSurcharge = 50000, WeekendSurcharge = 10000 });
        var names = new[]
        {
            "Phiêu lưu",
            "Gia đình",
            "Khoa học viễn tưởng",
            "Tâm lý",
            "Hành động"
        };
        foreach (var name in names)
            if (!await db.Genres.AnyAsync(x => x.Name == name, ct))
                db.Genres.Add(new Genre { Name = name });
        await db.SaveChangesAsync(ct);
        var genres = await db.Genres.OrderBy(x => x.Id).ToListAsync(ct);
        var titles = new[]
        {
            "Chuyến Tàu Sao Băng",
            "Khu Vườn Mây",
            "Mật Mã Đại Dương",
            "Thành Phố Sau Mưa",
            "Biên Giới Bình Minh",
            "Ngày Mai Có Nắng"
        };
        var ages = new[]
        {
            "P",
            "K",
            "T13",
            "T16",
            "T18",
            "P"
        };
        for (int i = 0; i < 6; i++)
        {
            var m = new Movie
            {
                Title = titles[i],
                Director = "Đạo diễn demo Precine",
                Cast = "Diễn viên hư cấu",
                Description = "Dữ liệu demo — phim hư cấu dùng cho đồ án Precine. Hành trình khám phá những câu chuyện mới và kết nối con người.",
                DurationMinutes = 100 + i * 5,
                AgeRatingCode = ages[i],
                PosterPath = $"/media/demo/poster-{i + 1}.svg",
                StartDate = i < 4 ? today : today.AddDays(10 + i),
                EndDate = today.AddDays(60)
            };
            db.Movies.Add(m);
            await db.SaveChangesAsync(ct);
            foreach (var f in i == 0 ? new[]
            {
                "2D",
                "3D",
                "IMAX"
            }

            : i == 2 ? new[]
            {
                "2D",
                "3D"
            }

            : new[]
            {
                "2D"
            }

            )
                db.MovieFormats.Add(new MovieFormat { MovieId = m.Id, FormatCode = f });
            db.MovieGenres.Add(new MovieGenre { MovieId = m.Id, GenreId = genres[i % genres.Count].Id });
            db.MovieBasePriceVersions.Add(new MovieBasePriceVersion { MovieId = m.Id, Price = 70000, EffectiveAtUtc = now, CreatedAtUtc = now });
            await db.SaveChangesAsync(ct);
            var room = await db.Rooms.Where(x => !x.IsDeleted && db.RoomFormats.Any(f => f.RoomId == x.Id && f.FormatCode == "2D")).OrderBy(x => x.Id).FirstOrDefaultAsync(ct);
            if (room == null)
                continue;
            var day = i < 4 ? today.AddDays(i + 1) : m.StartDate.AddDays(1);
            var start = day.ToDateTime(new TimeOnly(11 + i, 0), DateTimeKind.Unspecified).AddHours(-7);
            start = DateTime.SpecifyKind(start, DateTimeKind.Utc);
            var s = new Showtime
            {
                MovieId = m.Id,
                RoomId = room.Id,
                FormatCode = "2D",
                StartsAtUtc = start,
                EndsAtUtc = start.AddMinutes(m.DurationMinutes)
            };
            if (start <= now.AddDays(14))
            {
                var p = await db.PricingVersions.Where(x => x.EffectiveAtUtc <= start).OrderByDescending(x => x.EffectiveAtUtc).FirstAsync(ct);
                var b = await db.MovieBasePriceVersions.Where(x => x.MovieId == m.Id).SingleAsync(ct);
                p.LockedAtUtc ??= now;
                b.LockedAtUtc ??= now;
                s.PricingVersionId = p.Id;
                s.MovieBasePriceVersionId = b.Id;
            }

            db.Showtimes.Add(s);
            await db.SaveChangesAsync(ct);
        }
    }
}
