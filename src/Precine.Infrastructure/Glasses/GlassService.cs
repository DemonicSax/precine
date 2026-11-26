using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Precine.Core.Entities;
using Precine.Infrastructure.Catalog;
using Precine.Infrastructure.Persistence;

namespace Precine.Infrastructure.Glasses;

public sealed partial class GlassService(PrecineDbContext db, CinemaService cinema)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<GlassStockDto> Stock(CancellationToken ct) => cinema.Write(async () =>
        StockDto(await db.GlassStocks.SingleAsync(x => x.Id == 1, ct)), ct);

    public Task<GlassTransactionPage> Transactions(int page, int pageSize, long? showtimeId, CancellationToken ct) => cinema.Write(async () =>
    {
        if (page < 1 || page > 100000 || pageSize < 1 || pageSize > 100 || showtimeId is <= 0)
            Fail(400, "VALIDATION_ERROR", "Invalid pagination or showtime filter.");
        var query = db.GlassStockTransactions.AsNoTracking().Where(x => showtimeId == null || x.ShowtimeId == showtimeId);
        int total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToArrayAsync(ct);
        return new GlassTransactionPage(rows.Select(TransactionDto).ToArray(), total, page, pageSize);
    }, ct);

    public Task<GlassAdjustmentResult> Adjust(long actorId, long stockRevision, GlassAdjustmentRequest request, CancellationToken ct)
        => cinema.Write(async () =>
    {
        string reason = request.Reason?.Trim() ?? "";
        string key = request.IdempotencyKey ?? "";
        if (request.Operation is not ("ReceiveReady" or "ReadyToDamagedLost" or "DamagedLostToReady") || request.Quantity <= 0
            || reason.Length is < 1 or > 500 || string.IsNullOrWhiteSpace(key) || key.Length > 128 || key != key.Trim()
            || request.ShowtimeId is <= 0 || (request.ShowtimeId == null ? request.BatchRevision != null : request.BatchRevision is null or < 0)
            || request.Operation == "ReceiveReady" && request.ShowtimeId != null)
            Fail(400, "INVALID_GLASS_TRANSACTION", "Use a supported operation, positive quantity, reason and command key; linked adjustments require a batch revision.");
        var canonical = JsonSerializer.SerializeToUtf8Bytes(new { command = "AdjustStock", request.Operation, request.Quantity, reason,
            request.ShowtimeId, request.BatchRevision, stockRevision }, Json);
        string hash = Convert.ToHexString(SHA256.HashData(canonical));
        var prior = await db.GlassStockTransactions.AsNoTracking().SingleOrDefaultAsync(x => x.ActorEmployeeId == actorId && x.IdempotencyKey == key, ct);
        if (prior != null)
        {
            if (prior.RequestHash != hash) Fail(409, "IDEMPOTENCY_KEY_REUSED", "The command key was already used with different input.");
            return new GlassAdjustmentResult(JsonSerializer.Deserialize<GlassAdjustmentDto>(prior.ResponseJson, Json)!, true);
        }

        var stock = await db.GlassStocks.SingleAsync(x => x.Id == 1, ct);
        if (stock.Revision != stockRevision) Fail(409, "GLASS_STOCK_REVISION_CONFLICT", "Stock changed; reload before submitting a new command.");
        GlassIssuanceBatch? batch = null;
        int accountedAfter = 0;
        if (request.ShowtimeId is long showtimeId)
        {
            var show = await db.Showtimes.SingleOrDefaultAsync(x => x.Id == showtimeId, ct);
            if (show == null) Fail(404, "SHOWTIME_NOT_FOUND", "Showtime not found.");
            int sold = await db.Tickets.CountAsync(x => x.ShowtimeId == showtimeId, ct);
            if (show!.FormatCode != "3D" || sold == 0) Fail(400, "INVALID_GLASS_TRANSACTION", "Linked losses require a 3D showtime with sold tickets.");
            batch = await db.GlassIssuanceBatches.SingleOrDefaultAsync(x => x.ShowtimeId == showtimeId, ct);
            if ((batch?.Revision ?? 0) != request.BatchRevision) Fail(409, "GLASS_BATCH_REVISION_CONFLICT", "Batch changed; reload before submitting a new command.");
            if (await db.GlassReturns.AnyAsync(x => x.ShowtimeId == showtimeId, ct)) Fail(409, "GLASS_BATCH_CLOSED", "The completed batch cannot be adjusted.");
            long loss = (long)(batch?.AccountedLossCount ?? 0) + (request.Operation == "ReadyToDamagedLost" ? request.Quantity : -request.Quantity);
            if (loss < 0 || loss > sold) Fail(400, "INVALID_GLASS_TRANSACTION", "Recorded batch losses must remain between zero and sold tickets.");
            accountedAfter = (int)loss;
        }

        int deltaReady = request.Operation == "ReadyToDamagedLost" ? -request.Quantity : request.Quantity;
        int deltaDamaged = request.Operation == "ReceiveReady" ? 0 : -deltaReady;
        long readyAfter = (long)stock.ReadyCount + deltaReady, damagedAfter = (long)stock.DamagedLostCount + deltaDamaged;
        if (readyAfter < 0 || damagedAfter < 0) Fail(409, "GLASS_STOCK_INSUFFICIENT", "The source stock has insufficient glasses.");
        if (readyAfter > int.MaxValue || damagedAfter > int.MaxValue || stock.Revision == long.MaxValue || batch?.Revision == long.MaxValue)
            Fail(400, "GLASS_COUNT_OVERFLOW", "The stock count or revision exceeds its supported range.");
        if (request.ShowtimeId is long linkedShowtime)
        {
            if (batch == null)
            {
                batch = new GlassIssuanceBatch { ShowtimeId = linkedShowtime, AccountedLossCount = accountedAfter };
                db.GlassIssuanceBatches.Add(batch);
            }
            else { batch.AccountedLossCount = accountedAfter; batch.Revision++; }
            await db.SaveChangesAsync(ct);
        }
        var ledger = new GlassStockTransaction
        {
            Operation = request.Operation!, Quantity = request.Quantity, Reason = reason,
            DeltaReady = deltaReady, DeltaDamagedLost = deltaDamaged, ReadyBefore = stock.ReadyCount,
            DamagedLostBefore = stock.DamagedLostCount, ReadyAfter = (int)readyAfter, DamagedLostAfter = (int)damagedAfter,
            StockRevisionAfter = stock.Revision + 1, CreatedAtUtc = cinema.Now, ActorEmployeeId = actorId,
            ShowtimeId = request.ShowtimeId, BatchId = batch?.Id, IdempotencyKey = key, RequestHash = hash, ResponseJson = "{}"
        };
        stock.ReadyCount = ledger.ReadyAfter; stock.DamagedLostCount = ledger.DamagedLostAfter; stock.Revision++;
        db.GlassStockTransactions.Add(ledger);
        await db.SaveChangesAsync(ct);
        var affected = deltaReady < 0 ? await Affected(stock.ReadyCount, ct) : [];
        var response = new GlassAdjustmentDto(TransactionDto(ledger), StockDto(stock),
            batch == null ? null : new(batch.Id, batch.ShowtimeId, batch.AccountedLossCount, batch.Revision), affected);
        ledger.ResponseJson = JsonSerializer.Serialize(response, Json);
        return new GlassAdjustmentResult(response, false);
    }, ct);

    private async Task<GlassAffectedShowtimeDto[]> Affected(int ready, CancellationToken ct)
        => (await WarningSnapshot(ready, ct)).AffectedShowtimes;

    public Task<GlassWarningsDto> Warnings(CancellationToken ct) => cinema.Write(async () =>
    {
        var stock = await db.GlassStocks.SingleAsync(x => x.Id == 1, ct);
        return await WarningSnapshot(stock.ReadyCount, ct);
    }, ct);

    private async Task<GlassWarningsDto> WarningSnapshot(int ready, CancellationToken ct)
    {
        var now = cinema.Now;
        var rows = await db.Showtimes.AsNoTracking().Where(x => x.FormatCode == "3D" && x.EndsAtUtc > now.AddMinutes(-20)).ToArrayAsync(ct);
        var ids = rows.Select(x => x.Id).ToArray();
        var sold = await db.Tickets.Where(x => ids.Contains(x.ShowtimeId)).GroupBy(x => x.ShowtimeId)
            .Select(x => new { Id = x.Key, Count = x.LongCount() }).ToDictionaryAsync(x => x.Id, x => x.Count, ct);
        var events = rows.SelectMany(x => new[] { (Time: x.StartsAtUtc < now ? now : x.StartsAtUtc, Id: x.Id, Add: true),
            (Time: x.EndsAtUtc.AddMinutes(20), Id: x.Id, Add: false) }).GroupBy(x => x.Time).OrderBy(x => x.Key).ToArray();
        var active = new HashSet<long>();
        var peaks = new Dictionary<long, (long Scheduled, long Sold)>();
        var intervals = new List<GlassShortageIntervalDto>();
        long peakScheduled = 0, peakSold = 0;
        for (int i = 0; i < events.Length - 1; i++)
        {
            foreach (var ev in events[i].Where(x => !x.Add)) active.Remove(ev.Id);
            foreach (var ev in events[i].Where(x => x.Add)) active.Add(ev.Id);
            long scheduledDemand = active.Count * 100L, soldDemand = active.Sum(id => sold.GetValueOrDefault(id));
            peakScheduled = Math.Max(peakScheduled, scheduledDemand);
            peakSold = Math.Max(peakSold, soldDemand);
            if (scheduledDemand <= ready && soldDemand <= ready) continue;
            intervals.Add(new(events[i].Key, events[i + 1].Key, scheduledDemand, soldDemand, ready,
                scheduledDemand > ready, soldDemand > ready, active.Order().ToArray()));
            foreach (long id in active)
            {
                var prior = peaks.GetValueOrDefault(id);
                peaks[id] = (Math.Max(prior.Scheduled, scheduledDemand), Math.Max(prior.Sold, soldDemand));
            }
        }
        var affected = rows.Where(x => peaks.ContainsKey(x.Id)).OrderBy(x => x.StartsAtUtc).ThenBy(x => x.Id)
            .Select(x => new GlassAffectedShowtimeDto(x.Id, x.StartsAtUtc, x.EndsAtUtc, peaks[x.Id].Scheduled, peaks[x.Id].Sold, ready)).ToArray();
        var stock = await db.GlassStocks.SingleAsync(x => x.Id == 1, ct);
        return new(new(stock.ReadyCount, stock.DamagedLostCount, stock.Revision, now),
            peakScheduled, peakSold, affected, intervals.ToArray());
    }

    private GlassStockDto StockDto(GlassStock stock) => new(stock.ReadyCount, stock.DamagedLostCount, stock.Revision, cinema.Now);
    private static GlassTransactionDto TransactionDto(GlassStockTransaction x) => new(x.Id, x.Operation, x.Quantity, x.Reason,
        x.DeltaReady, x.DeltaDamagedLost, x.ReadyBefore, x.DamagedLostBefore, x.ReadyAfter, x.DamagedLostAfter,
        x.StockRevisionAfter, x.CreatedAtUtc, x.ActorEmployeeId, x.ShowtimeId, x.BatchId);
    private static void Fail(int status, string code, string message) => throw new CinemaRuleException(status, code, message);
}
