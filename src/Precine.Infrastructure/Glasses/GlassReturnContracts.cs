namespace Precine.Infrastructure.Glasses;

public sealed record GlassReturnRequest(int? IssuedCount, int? ReturnedCount, long? BatchRevision, string? IdempotencyKey);
public sealed record GlassReturnDto(long Id, long ShowtimeId, long BatchId, long? StockTransactionId,
    int IssuedCount, int ReturnedCount, int ActualLossCount, int PreviouslyAccountedLoss, int AdditionalLoss,
    DateTime CompletedAtUtc, long ActorEmployeeId, long StockRevisionAfter, long BatchRevisionAfter);
public sealed record GlassReturnCommandDto(GlassReturnDto Return, GlassStockDto Stock, GlassBatchDto Batch,
    GlassAffectedShowtimeDto[] AffectedShowtimes);
public sealed record GlassReturnResult(GlassReturnCommandDto Response, bool Replayed);
public sealed record GlassReturnDetailDto(long ShowtimeId, string FormatCode, DateTime StartsAtUtc, DateTime EndsAtUtc,
    int SoldTicketCount, int LinkedAccountedLoss, long BatchRevision, GlassReturnDto? ExistingReturn, GlassStockDto Stock);
public sealed record GlassReturnPage(GlassReturnDto[] Items, int Total, int Page, int PageSize);
