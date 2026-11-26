using Microsoft.EntityFrameworkCore;
using Precine.Core.Entities;
using Precine.Infrastructure.Persistence;

namespace Precine.Infrastructure.Catalog;
public sealed class CinemaRuleException(int status, string code, string message, long[]? affected = null, Dictionary<string, object?>? details = null) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public long[]? Affected { get; } = affected;
    public Dictionary<string, object?>? Details { get; } = details;
}

public sealed class CinemaService(PrecineDbContext db, TimeProvider clock, Precine.Infrastructure.Booking.BookingChanges? changes = null)
{
    public void MarkChanged(long showtimeId) => changes?.ShowtimeIds.Add(showtimeId);
    public DateTime Now => clock.GetUtcNow().UtcDateTime;

    public static DateTime Local(DateTime utc) => utc.AddHours(7);
    public static DateOnly LocalDate(DateTime utc) => DateOnly.FromDateTime(Local(utc));
    public async Task<T> Write<T>(Func<Task<T>> action, CancellationToken ct)
    {
        for (int attempt = 1; ; attempt++)
        {
            try { return await WriteAttempt(action, ct); }
            catch (Exception ex) when (attempt < 3 && IsRetryableLock(ex) && !ct.IsCancellationRequested)
            {
                db.ChangeTracker.Clear();
                changes?.ShowtimeIds.Clear();
                await Task.Delay(TimeSpan.FromMilliseconds(25 * attempt), ct);
            }
        }
    }
    public static bool IsRetryableLock(Exception ex)
    {
        for (Exception? current = ex; current != null; current = current.InnerException)
            if (current is MySql.Data.MySqlClient.MySqlException mysql && mysql.Number is 1213 or 1205) return true;
        return false;
    }
    private async Task<T> WriteAttempt<T>(Func<Task<T>> action, CancellationToken ct)
    {
        bool committed = false;
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);
        try
        {
            await db.SchedulingGuards.FromSqlRaw("SELECT * FROM `SchedulingGuards` WHERE `Id` = 1 FOR UPDATE").SingleAsync(ct);
            await db.GlassStocks.FromSqlRaw("SELECT * FROM `GlassStocks` WHERE `Id` = 1 FOR UPDATE").SingleAsync(ct);
            await Precine.Infrastructure.Booking.BookingExpiry.CleanAsync(db, Now, changes, ct);
            await CatchUp(ct);
            await db.SaveChangesAsync(ct);
            await tx.CreateSavepointAsync("catalog_mutation", ct);
            var committedNotifications = changes?.ShowtimeIds.ToArray() ?? [];
            T result;
            try
            {
                result = await action();
                await db.SaveChangesAsync(ct);
            }
            catch (CinemaRuleException)
            {
                await tx.RollbackToSavepointAsync("catalog_mutation", ct);
                if (changes != null)
                {
                    changes.ShowtimeIds.Clear();
                    changes.ShowtimeIds.UnionWith(committedNotifications);
                }
                db.ChangeTracker.Clear();
                await tx.CommitAsync(ct);
                committed = true;
                throw;
            }
            await tx.CommitAsync(ct);
            committed = true;
            return result;
        }
        finally
        {
            if (!committed)
            {
                changes?.ShowtimeIds.Clear();
                // Dispose rolls back before the next attempt starts; no tracked objects survive.
                db.ChangeTracker.Clear();
            }
        }
    }
    public async Task CatchUp(CancellationToken ct)
    {
        var now = Now;
        var due = await db.Showtimes.Where(x => x.StartsAtUtc <= now.AddDays(14) && (x.PricingVersionId == null || x.MovieBasePriceVersionId == null)).ToListAsync(ct);
        foreach (var s in due)
            await LockPrices(s, ct);
    }

    public async Task LockPrices(Showtime s, CancellationToken ct)
    {
        var now = Now;
        if (s.StartsAtUtc > now.AddDays(14))
        {
            s.PricingVersionId = null;
            s.MovieBasePriceVersionId = null;
            return;
        }

        var p = await db.PricingVersions.Where(x => x.EffectiveAtUtc <= s.StartsAtUtc).OrderByDescending(x => x.EffectiveAtUtc).FirstOrDefaultAsync(ct);
        var b = await db.MovieBasePriceVersions.Where(x => x.MovieId == s.MovieId && x.EffectiveAtUtc <= s.StartsAtUtc).OrderByDescending(x => x.EffectiveAtUtc).FirstOrDefaultAsync(ct);
        if (p == null || b == null)
            throw new CinemaRuleException(409, "PRICE_NOT_CONFIGURED", "Initial prices must exist before a showtime opens.");
        p.LockedAtUtc ??= now;
        b.LockedAtUtc ??= now;
        s.PricingVersionId = p.Id;
        s.MovieBasePriceVersionId = b.Id;
    }

    public async Task EnsureEditable(Showtime s, CancellationToken ct)
    {
        if (s.StartsAtUtc <= Now)
            throw new CinemaRuleException(409, "SHOWTIME_STARTED", "Showtime has started.");
        if (await db.ShowtimeBlocks.AnyAsync(x => x.ShowtimeId == s.Id && (x.IsSold || x.ExpiresAtUtc > Now), ct))
            throw new CinemaRuleException(409, "SHOWTIME_BLOCKED", "Sold tickets or live holds block this operation; retry after the hold expires.");
    }

    public async Task ValidateSchedules(IReadOnlyList<Showtime> schedules, CancellationToken ct, IReadOnlyList<Showtime>? affected = null)
    {
        foreach (var room in schedules.GroupBy(x => x.RoomId))
        {
            var ordered = room.OrderBy(x => x.StartsAtUtc).ToArray();
            for (int i = 1; i < ordered.Length; i++)
                if (ordered[i].StartsAtUtc < ordered[i - 1].EndsAtUtc.AddMinutes(20))
                    throw new CinemaRuleException(409, "ROOM_SCHEDULE_CONFLICT", "Room intervals including the 20-minute turnaround overlap.", [ordered[i - 1].Id, ordered[i].Id]);
        }

        var ready = await db.GlassStocks.Where(x => x.Id == 1).Select(x => x.ReadyCount).SingleAsync(ct);
        var events = schedules.Where(x => x.FormatCode == "3D" && x.EndsAtUtc.AddMinutes(20) > Now).SelectMany(x => new[] { (Time: x.StartsAtUtc, Delta: 100), (Time: x.EndsAtUtc.AddMinutes(20), Delta: -100) }).OrderBy(x => x.Time).ThenBy(x => x.Delta);
        var check = (affected ?? schedules).Where(x => x.FormatCode == "3D").ToArray();
        int count = 0;
        foreach (var ev in events)
        {
            count += ev.Delta;
            if (count > ready && check.Any(x => ev.Time >= x.StartsAtUtc && ev.Time < x.EndsAtUtc.AddMinutes(20)))
                throw new CinemaRuleException(409, "GLASS_CAPACITY_EXCEEDED", "Concurrent 3D capacity exceeds ready glasses.");
        }
    }

    public static void ValidateVersion(DateTime effective, DateTime now)
    {
        if (effective.Kind != DateTimeKind.Utc || effective < Local(now).AddMonths(1).AddHours(-7))
            throw new CinemaRuleException(400, "PRICE_EFFECTIVE_TOO_SOON", "Effective time must be UTC and at least one calendar month from server time.");
    }
}





