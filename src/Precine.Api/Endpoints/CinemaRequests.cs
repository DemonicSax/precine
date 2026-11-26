namespace Precine.Api.Endpoints;
public sealed record RoomWrite(string? Name, string[]? Formats);
public sealed record GenreWrite(string? Name);
public sealed record MovieWrite(string? Title, string? Director, string? Cast, string? Description, int DurationMinutes, string? AgeRatingCode, string? PosterPath, DateOnly StartDate, DateOnly EndDate, string[]? Formats, long[]? GenreIds, decimal BasePrice);
public sealed record ShowtimeWrite(long MovieId, long RoomId, string? FormatCode, DateTime StartsAtUtc);
public sealed record BasePriceWrite(decimal Price, DateTime EffectiveAtUtc);
public sealed record PricingWrite(decimal RegularSurcharge, decimal VipSurcharge, decimal TwoDSurcharge, decimal ThreeDSurcharge, decimal ImaxSurcharge, decimal WeekdaySurcharge, decimal WeekendSurcharge, decimal AdultFactor, decimal ChildFactor, decimal SeniorFactor, decimal StudentFactor, DateTime EffectiveAtUtc);
