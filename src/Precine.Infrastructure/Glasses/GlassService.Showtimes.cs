using Microsoft.EntityFrameworkCore;

namespace Precine.Infrastructure.Glasses;

public sealed partial class GlassService
{
    public Task<GlassShowtimePage> Showtimes(int page, int pageSize, CancellationToken ct) => cinema.Write(async () =>
    {
        if (page < 1 || page > 100000 || pageSize < 1 || pageSize > 100)
            Fail(400, "VALIDATION_ERROR", "Invalid pagination.");
        var query = db.Showtimes.AsNoTracking().Where(x => x.FormatCode == "3D");
        int total = await query.CountAsync(ct);
        var items = await (from show in query
                           join movie in db.Movies on show.MovieId equals movie.Id
                           join room in db.Rooms on show.RoomId equals room.Id
                           orderby show.StartsAtUtc descending, show.Id descending
                           select new GlassShowtimeDto(show.Id, movie.Title, room.Name, show.StartsAtUtc, show.EndsAtUtc))
            .Skip((page - 1) * pageSize).Take(pageSize).ToArrayAsync(ct);
        return new GlassShowtimePage(items, total, page, pageSize);
    }, ct);
}
