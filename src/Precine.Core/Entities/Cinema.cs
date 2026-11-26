namespace Precine.Core.Entities;

public sealed class Room
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public bool IsDeleted { get; set; }
    public long Revision { get; set; } = 1;
}

public sealed class Seat
{
    public long Id { get; set; }
    public long RoomId { get; set; }
    public string RowLetter { get; set; } = "";
    public int SeatNumber { get; set; }
    public string Code { get; set; } = "";
    public string Tier { get; set; } = "Regular";
}

public sealed class RoomFormat
{
    public long RoomId { get; set; }
    public string FormatCode { get; set; } = "";
}

public sealed class ScreeningFormat
{
    public string Code { get; set; } = "";
}

public sealed class AgeRating
{
    public string Code { get; set; } = "";
    public bool AllowsChild { get; set; }
}

public sealed class CustomerType
{
    public string Code { get; set; } = "";
    public decimal Factor { get; set; }
}

public sealed class GlassStock
{
    public int Id { get; set; } = 1;
    public int ReadyCount { get; set; }
    public int DamagedLostCount { get; set; }
    public long Revision { get; set; } = 1;
}
