using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Precine.Core.Entities;
using Precine.Infrastructure.Catalog;

namespace Precine.Infrastructure.Glasses;

public sealed partial class GlassService
{
    public Task<GlassReturnDetailDto> ReturnDetail(long showtimeId, CancellationToken ct) => cinema.Write(async () =>
    {
        var show = await db.Showtimes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == showtimeId, ct);
        if (show == null) Fail(404, "SHOWTIME_NOT_FOUND", "Showtime not found.");
        var batch = await db.GlassIssuanceBatches.AsNoTracking().SingleOrDefaultAsync(x => x.ShowtimeId == showtimeId, ct);
        var completed = await db.GlassReturns.AsNoTracking().SingleOrDefaultAsync(x => x.ShowtimeId == showtimeId, ct);
        var stock = await db.GlassStocks.SingleAsync(x => x.Id == 1, ct);
        return new GlassReturnDetailDto(showtimeId, show!.FormatCode, show.StartsAtUtc, show.EndsAtUtc,
            await db.Tickets.CountAsync(x => x.ShowtimeId == showtimeId, ct), batch?.AccountedLossCount ?? 0,
            batch?.Revision ?? 0, completed == null ? null : ReturnDto(completed), StockDto(stock));
    }, ct);

    public Task<GlassReturnPage> Returns(int page, int pageSize, CancellationToken ct) => cinema.Write(async () =>
    {
        if (page < 1 || page > 100000 || pageSize < 1 || pageSize > 100)
            Fail(400, "VALIDATION_ERROR", "Invalid pagination.");
        int total = await db.GlassReturns.CountAsync(ct);
        var rows = await db.GlassReturns.AsNoTracking().OrderByDescending(x => x.CompletedAtUtc).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToArrayAsync(ct);
        return new GlassReturnPage(rows.Select(ReturnDto).ToArray(), total, page, pageSize);
    }, ct);

    public Task<GlassReturnResult> Return(long showtimeId, long actorId, long stockRevision, GlassReturnRequest request, CancellationToken ct)
        => cinema.Write(async () =>
    {
        if (request.IssuedCount is null or < 0 || request.ReturnedCount is null or < 0
            || request.ReturnedCount > request.IssuedCount)
            Fail(400, "GLASS_RETURN_COUNTS_INVALID", "Issued and returned counts are required; 0 <= returned <= issued.");
        string key = request.IdempotencyKey ?? "";
        if (request.BatchRevision is null or < 0 || string.IsNullOrWhiteSpace(key) || key.Length > 128 || key != key.Trim())
            Fail(400, "VALIDATION_ERROR", "A nonnegative batch revision and command key are required.");
        var canonical = JsonSerializer.SerializeToUtf8Bytes(new { command = "ReturnGlasses", showtimeId,
            request.IssuedCount, request.ReturnedCount, request.BatchRevision, stockRevision }, Json);
        string hash = Convert.ToHexString(SHA256.HashData(canonical));
        var prior = await db.GlassReturns.AsNoTracking().SingleOrDefaultAsync(x => x.ActorEmployeeId == actorId && x.IdempotencyKey == key, ct);
        if (prior != null)
        {
            if (prior.RequestHash != hash) Fail(409, "IDEMPOTENCY_KEY_REUSED", "The command key was already used with different input.");
            return new GlassReturnResult(JsonSerializer.Deserialize<GlassReturnCommandDto>(prior.ResponseJson, Json)!, true);
        }
        var stock = await db.GlassStocks.SingleAsync(x => x.Id == 1, ct);
        if (stock.Revision != stockRevision) Fail(409, "GLASS_STOCK_REVISION_CONFLICT", "Stock changed; reload before submitting a new command.");
        var show = await db.Showtimes.SingleOrDefaultAsync(x => x.Id == showtimeId, ct);
        if (show == null) Fail(404, "SHOWTIME_NOT_FOUND", "Showtime not found.");
        if (show!.FormatCode != "3D") Fail(400, "GLASS_RETURN_NOT_3D", "Only 3D showtimes use glasses.");
        var now = cinema.Now;
        if (now < show.EndsAtUtc) Fail(409, "GLASS_RETURN_NOT_ENDED", "The showtime has not ended.");
        var batch = await db.GlassIssuanceBatches.SingleOrDefaultAsync(x => x.ShowtimeId == showtimeId, ct);
        if (await db.GlassReturns.AnyAsync(x => x.ShowtimeId == showtimeId, ct))
            Fail(409, "GLASS_RETURN_ALREADY_COMPLETED", "This showtime was already returned.");
        if ((batch?.Revision ?? 0) != request.BatchRevision) Fail(409, "GLASS_BATCH_REVISION_CONFLICT", "Batch changed; reload before submitting a new command.");
        int issued = request.IssuedCount!.Value, returned = request.ReturnedCount!.Value;
        int sold = await db.Tickets.CountAsync(x => x.ShowtimeId == showtimeId, ct);
        if (issued > sold) Fail(400, "GLASS_RETURN_COUNTS_INVALID", "Issued glasses cannot exceed sold tickets.");
        int actualLoss = issued - returned, accountedLoss = batch?.AccountedLossCount ?? 0;
        int additional = actualLoss - accountedLoss;
        if (additional < 0)
            throw new CinemaRuleException(409, "GLASS_RECONCILIATION_REQUIRED", "Manager must reconcile recorded losses before this return.",
                details: new() { ["actualLoss"] = actualLoss, ["accountedLoss"] = accountedLoss, ["difference"] = additional });
        if (additional > stock.ReadyCount) Fail(409, "GLASS_STOCK_INSUFFICIENT", "Ready stock cannot cover additional losses.");
        if ((long)stock.DamagedLostCount + additional > int.MaxValue || additional > 0 && stock.Revision == long.MaxValue
            || batch?.Revision == long.MaxValue)
            Fail(400, "GLASS_COUNT_OVERFLOW", "The stock count or revision exceeds its supported range.");

        if (batch == null)
        {
            batch = new GlassIssuanceBatch { ShowtimeId = showtimeId, AccountedLossCount = actualLoss };
            db.GlassIssuanceBatches.Add(batch);
        }
        else { batch.AccountedLossCount = actualLoss; batch.Revision++; }
        await db.SaveChangesAsync(ct);

        GlassStockTransaction? ledger = null;
        if (additional > 0)
        {
            ledger = new GlassStockTransaction
            {
                Operation = "ReturnLoss", Quantity = additional, Reason = "Đối chiếu hao hụt khi hoàn trả kính",
                DeltaReady = -additional, DeltaDamagedLost = additional, ReadyBefore = stock.ReadyCount,
                DamagedLostBefore = stock.DamagedLostCount, ReadyAfter = stock.ReadyCount - additional,
                DamagedLostAfter = stock.DamagedLostCount + additional, StockRevisionAfter = stock.Revision + 1,
                CreatedAtUtc = now, ActorEmployeeId = actorId, ShowtimeId = showtimeId, BatchId = batch.Id, ResponseJson = "{}"
            };
            stock.ReadyCount = ledger.ReadyAfter; stock.DamagedLostCount = ledger.DamagedLostAfter; stock.Revision++;
            db.GlassStockTransactions.Add(ledger);
            await db.SaveChangesAsync(ct);
        }
        var completed = new GlassReturn
        {
            ShowtimeId = showtimeId, BatchId = batch.Id, StockTransactionId = ledger?.Id, IssuedCount = issued, ReturnedCount = returned,
            ActualLossCount = actualLoss, PreviouslyAccountedLoss = accountedLoss, AdditionalLoss = additional,
            CompletedAtUtc = now, ActorEmployeeId = actorId, StockRevisionAfter = stock.Revision, BatchRevisionAfter = batch.Revision,
            IdempotencyKey = key, RequestHash = hash, ResponseJson = "{}"
        };
        db.GlassReturns.Add(completed);
        await db.SaveChangesAsync(ct);
        var affected = additional > 0 ? await Affected(stock.ReadyCount, ct) : [];
        var response = new GlassReturnCommandDto(ReturnDto(completed), StockDto(stock),
            new GlassBatchDto(batch.Id, batch.ShowtimeId, batch.AccountedLossCount, batch.Revision), affected);
        completed.ResponseJson = JsonSerializer.Serialize(response, Json);
        if (ledger != null) ledger.ResponseJson = completed.ResponseJson;
        return new GlassReturnResult(response, false);
    }, ct);

    private static GlassReturnDto ReturnDto(GlassReturn x) => new(x.Id, x.ShowtimeId, x.BatchId, x.StockTransactionId,
        x.IssuedCount, x.ReturnedCount, x.ActualLossCount, x.PreviouslyAccountedLoss, x.AdditionalLoss, x.CompletedAtUtc,
        x.ActorEmployeeId, x.StockRevisionAfter, x.BatchRevisionAfter);
}
