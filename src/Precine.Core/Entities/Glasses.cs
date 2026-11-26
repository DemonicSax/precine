namespace Precine.Core.Entities;

/// <summary>Append-only stock movement and immutable response snapshot; no inventory audit beyond glasses.</summary>
public sealed class GlassStockTransaction
{
    public long Id { get; set; }
    public int StockId { get; set; } = 1;
    public string Operation { get; set; } = "";
    public int Quantity { get; set; }
    public string Reason { get; set; } = "";
    public int DeltaReady { get; set; }
    public int DeltaDamagedLost { get; set; }
    public int ReadyBefore { get; set; }
    public int DamagedLostBefore { get; set; }
    public int ReadyAfter { get; set; }
    public int DamagedLostAfter { get; set; }
    public long StockRevisionAfter { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public long ActorEmployeeId { get; set; }
    public long? ShowtimeId { get; set; }
    public long? BatchId { get; set; }
    // Automatic ReturnLoss movements have no client command key; returns own their replay scope.
    public string? IdempotencyKey { get; set; }
    public string? RequestHash { get; set; }
    public string ResponseJson { get; set; } = "";
}

/// <summary>One logical batch per showtime; created by future commands, never by migration or GET.</summary>
public sealed class GlassIssuanceBatch
{
    public long Id { get; set; }
    public long ShowtimeId { get; set; }
    public int AccountedLossCount { get; set; }
    public long Revision { get; set; } = 1;
}

/// <summary>Immutable reconciliation result. StockTransactionId exists only for positive AdditionalLoss.</summary>
public sealed class GlassReturn
{
    public long Id { get; set; }
    public long ShowtimeId { get; set; }
    public long BatchId { get; set; }
    public long? StockTransactionId { get; set; }
    public int IssuedCount { get; set; }
    public int ReturnedCount { get; set; }
    public int ActualLossCount { get; set; }
    public int PreviouslyAccountedLoss { get; set; }
    public int AdditionalLoss { get; set; }
    public DateTime CompletedAtUtc { get; set; }
    public long ActorEmployeeId { get; set; }
    public long StockRevisionAfter { get; set; }
    public long BatchRevisionAfter { get; set; }
    public string IdempotencyKey { get; set; } = "";
    public string RequestHash { get; set; } = "";
    public string ResponseJson { get; set; } = "";
}
