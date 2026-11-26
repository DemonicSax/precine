namespace Precine.Infrastructure.Glasses;

public sealed record GlassAdjustmentRequest(string? Operation, int Quantity, string? Reason, long? ShowtimeId, long? BatchRevision, string? IdempotencyKey);
public sealed record GlassStockDto(int ReadyCount, int DamagedLostCount, long Revision, DateTime ServerNowUtc);
public sealed record GlassBatchDto(long Id, long ShowtimeId, int AccountedLossCount, long Revision);
public sealed record GlassTransactionDto(long Id, string Operation, int Quantity, string Reason, int DeltaReady, int DeltaDamagedLost,
    int ReadyBefore, int DamagedLostBefore, int ReadyAfter, int DamagedLostAfter, long StockRevisionAfter,
    DateTime CreatedAtUtc, long ActorEmployeeId, long? ShowtimeId, long? BatchId);
public sealed record GlassAffectedShowtimeDto(long ShowtimeId, DateTime StartsAtUtc, DateTime EndsAtUtc, long ScheduledDemand, long SoldDemand, int ReadyCount);
public sealed record GlassAdjustmentDto(GlassTransactionDto Transaction, GlassStockDto Stock, GlassBatchDto? Batch, GlassAffectedShowtimeDto[] AffectedShowtimes);
public sealed record GlassAdjustmentResult(GlassAdjustmentDto Response, bool Replayed);
public sealed record GlassTransactionPage(GlassTransactionDto[] Items, int Total, int Page, int PageSize);
public sealed record GlassShowtimeDto(long Id, string MovieTitle, string RoomName, DateTime StartsAtUtc, DateTime EndsAtUtc);
public sealed record GlassShowtimePage(GlassShowtimeDto[] Items, int Total, int Page, int PageSize);
public sealed record GlassShortageIntervalDto(DateTime StartsAtUtc, DateTime EndsAtUtc, long ScheduledDemand,
    long SoldDemand, int ReadyCount, bool ScheduledShortage, bool SoldShortage, long[] ShowtimeIds);
public sealed record GlassWarningsDto(GlassStockDto Stock, long PeakScheduledDemand, long PeakSoldDemand,
    GlassAffectedShowtimeDto[] AffectedShowtimes, GlassShortageIntervalDto[] ShortageIntervals);
