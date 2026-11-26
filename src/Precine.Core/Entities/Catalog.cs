namespace Precine.Core.Entities;
public sealed class Genre
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
}

public sealed class Movie
{
    public long Id { get; set; }
    public string Title { get; set; } = "";
    public string Director { get; set; } = "";
    public string Cast { get; set; } = "";
    public string Description { get; set; } = "";
    public int DurationMinutes { get; set; }
    public string AgeRatingCode { get; set; } = "P";
    public string PosterPath { get; set; } = "";
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public bool IsDeleted { get; set; }
    public long Revision { get; set; } = 1;
}

public sealed class MovieGenre
{
    public long MovieId { get; set; }
    public long GenreId { get; set; }
}

public sealed class MovieFormat
{
    public long MovieId { get; set; }
    public string FormatCode { get; set; } = "";
}

public sealed class SchedulingGuard
{
    public int Id { get; set; } = 1;
}

public sealed class Showtime
{
    public long Id { get; set; }
    public long MovieId { get; set; }
    public long RoomId { get; set; }
    public string FormatCode { get; set; } = "";
    public DateTime StartsAtUtc { get; set; }
    public DateTime EndsAtUtc { get; set; }
    public long? PricingVersionId { get; set; }
    public long? MovieBasePriceVersionId { get; set; }
    public long Revision { get; set; } = 1;
}

/// <summary>M3 integration boundary: persist one block per sold ticket or held allocation. Ticket blocks never expire.</summary>
public sealed class ShowtimeBlock
{
    public Guid? BookingSessionId { get; set; }
    public long Id { get; set; }
    public long ShowtimeId { get; set; }
    public bool IsSold { get; set; }
    public DateTime? ExpiresAtUtc { get; set; }
}

public sealed class PricingVersion
{
    public long Id { get; set; }
    public decimal RegularSurcharge { get; set; }
    public decimal VipSurcharge { get; set; }
    public decimal TwoDSurcharge { get; set; }
    public decimal ThreeDSurcharge { get; set; }
    public decimal ImaxSurcharge { get; set; }
    public decimal WeekdaySurcharge { get; set; }
    public decimal WeekendSurcharge { get; set; }
    public decimal AdultFactor { get; set; } = 1;
    public decimal ChildFactor { get; set; } = .7m;
    public decimal SeniorFactor { get; set; } = .8m;
    public decimal StudentFactor { get; set; } = .8m;
    public DateTime EffectiveAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public long? ChangedByEmployeeId { get; set; }
    public DateTime? LockedAtUtc { get; set; }
    public long Revision { get; set; } = 1;
}

public sealed class MovieBasePriceVersion
{
    public long Id { get; set; }
    public long MovieId { get; set; }
    public decimal Price { get; set; }
    public DateTime EffectiveAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public long? ChangedByEmployeeId { get; set; }
    public DateTime? LockedAtUtc { get; set; }
    public long Revision { get; set; } = 1;
}

public sealed class UploadedImage
{
    public long Id { get; set; }
    public string Path { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
}

