using Microsoft.EntityFrameworkCore;
using Precine.Infrastructure.Persistence;

namespace Precine.Infrastructure.Booking;
public sealed class BookingChanges
{
    public HashSet<long> ShowtimeIds { get; } = [];
}

public static class BookingExpiry
{
    public static async Task CleanAsync(PrecineDbContext db, DateTime now, BookingChanges? changes, CancellationToken ct)
    {
        var sessions = await db.BookingSessions.Where(x => x.Status == "Active" && (x.ExpiresAtUtc <= now || db.Showtimes.Any(s => s.Id == x.ShowtimeId && s.StartsAtUtc <= now))).ToListAsync(ct);
        foreach (var session in sessions)
        {
            session.Status = "Expired";
            db.BookingCartItems.RemoveRange(await db.BookingCartItems.Where(x => x.SessionId == session.Id).ToListAsync(ct));
            session.Revision++;
            db.SeatOccupancies.RemoveRange(await db.SeatOccupancies.Where(x => x.SessionId == session.Id && x.TicketId == null).ToListAsync(ct));
            db.ShowtimeBlocks.RemoveRange(await db.ShowtimeBlocks.Where(x => x.BookingSessionId == session.Id && !x.IsSold).ToListAsync(ct));
            var owner = await db.BookingOwners.SingleAsync(x => x.Key == session.OwnerKey, ct);
            if (owner.ActiveSessionId == session.Id)
                owner.ActiveSessionId = null;
            changes?.ShowtimeIds.Add(session.ShowtimeId);
        }
    }
}
