namespace Precine.Infrastructure.Booking;
public sealed record BookingSelection(long ShowtimeId, long[]? SeatIds, string[]? CustomerTypes);
public sealed record BookingPayment(string? QuoteToken, string? PaymentMethod, string? IdempotencyKey, string? DemoResult);
public sealed record BookingCartEntry(long ItemId, int Quantity);
public sealed record BookingCartWrite(BookingCartEntry[]? Items);
public sealed record BookingPromotion(long Id, string Name, decimal DiscountPercent, long Revision);
public sealed record BookingFoodItem(long ItemId, long CategoryId, string CategoryName, string Name, string Description, string ImagePath, int Quantity, decimal UnitPrice, decimal Amount, bool IsHidden, long Revision);
public sealed record BookingSeatItem(long SeatId, string Code, string Tier, string CustomerType, decimal BasePrice, decimal Surcharges, decimal Factor, decimal DiscountPercent, decimal Amount);
public sealed record BookingQuote(string QuoteToken, decimal Total, DateTime ServerNowUtc, DateTime ExpiresAtUtc, string AgeRatingCode, long PricingVersionId, long MovieBasePriceVersionId, IReadOnlyList<BookingSeatItem> Items, decimal TicketTotal, decimal FoodTotal, IReadOnlyList<BookingFoodItem> FoodItems, BookingPromotion? Promotion);
