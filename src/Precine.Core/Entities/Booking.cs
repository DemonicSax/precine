namespace Precine.Core.Entities;
public sealed class BookingOwner
{
    public string Key { get; set; } = "";
    public Guid? ActiveSessionId { get; set; }
}

public sealed class BookingSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string OwnerKey { get; set; } = "";
    public long ShowtimeId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public string Status { get; set; } = "Active";
    public long Revision { get; set; } = 1;
}

public sealed class SeatOccupancy
{
    public long Id { get; set; }
    public long ShowtimeId { get; set; }
    public long SeatId { get; set; }
    public Guid SessionId { get; set; }
    public Guid? TicketId { get; set; }
    public string CustomerType { get; set; } = "Adult";
}

public sealed class BookingSale
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SessionId { get; set; }
    public long ShowtimeId { get; set; }
    public string CustomerFullName { get; set; } = "";
    public string CustomerEmail { get; set; } = "";
    public string OwnerKey { get; set; } = "";
    public string IdempotencyKey { get; set; } = "";
    public string RequestHash { get; set; } = "";
    public string PaymentMethod { get; set; } = "";
    public string Channel { get; set; } = "";
    public decimal Total { get; set; }
    public decimal TicketTotal { get; set; }
    public decimal FoodTotal { get; set; }
    public long? PromotionId { get; set; }
    public string PromotionName { get; set; } = "";
    public decimal PromotionDiscountPercent { get; set; }
    public DateTime CompletedAtUtc { get; set; }
}

public sealed class Ticket
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TicketCode { get; set; } = "";
    public Guid SaleId { get; set; }
    public long ShowtimeId { get; set; }
    public long SeatId { get; set; }
    public string SeatCode { get; set; } = "";
    public string SeatTier { get; set; } = "";
    public string CustomerType { get; set; } = "";
    public string MovieTitle { get; set; } = "";
    public string RoomName { get; set; } = "";
    public string FormatCode { get; set; } = "";
    public string AgeRatingCode { get; set; } = "";
    public DateTime StartsAtUtc { get; set; }
    public DateTime EndsAtUtc { get; set; }
    public decimal Amount { get; set; }
    public decimal BasePrice { get; set; }
    public decimal Surcharges { get; set; }
    public decimal Factor { get; set; }
    public decimal DiscountPercent { get; set; }
    public long PricingVersionId { get; set; }
    public long MovieBasePriceVersionId { get; set; }
}

