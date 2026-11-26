using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Precine.Core.Entities;

namespace Precine.Infrastructure.Persistence;
public sealed partial class PrecineDbContext
{
    private static void ConfigureBooking(ModelBuilder model)
    {
        model.Entity<BookingOwner>(e =>
        {
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(64).UseCollation("utf8mb4_bin");
        });
        model.Entity<BookingSession>(e =>
        {
            e.Property(x => x.OwnerKey).HasMaxLength(64).UseCollation("utf8mb4_bin");
            e.Property(x => x.Status).HasMaxLength(12);
            e.Property(x => x.Revision).IsConcurrencyToken();
            e.HasIndex(x => new { x.OwnerKey, x.Status });
            e.HasIndex(x => new { x.Status, x.ExpiresAtUtc });
            e.HasOne<BookingOwner>().WithMany().HasForeignKey(x => x.OwnerKey).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Showtime>().WithMany().HasForeignKey(x => x.ShowtimeId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable("BookingSessions", t =>
            {
                t.HasCheckConstraint("CK_BookingSession_Status", "`Status` IN ('Active','Released','Expired','Completed')");
                t.HasCheckConstraint("CK_BookingSession_Deadline", "`ExpiresAtUtc` > `CreatedAtUtc`");
            });
        });
        model.Entity<SeatOccupancy>(e =>
        {
            e.HasIndex(x => new { x.ShowtimeId, x.SeatId }).IsUnique();
            e.Property(x => x.CustomerType).HasMaxLength(16);
            e.HasOne<Showtime>().WithMany().HasForeignKey(x => x.ShowtimeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Seat>().WithMany().HasForeignKey(x => x.SeatId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<BookingSession>().WithMany().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Ticket>().WithMany().HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<CustomerType>().WithMany().HasForeignKey(x => x.CustomerType).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<BookingSale>(e =>
        {
            e.Property(x => x.CustomerFullName).HasMaxLength(200);
            e.Property(x => x.CustomerEmail).HasMaxLength(254);
            e.Property(x => x.OwnerKey).HasMaxLength(64).UseCollation("utf8mb4_bin");
            e.Property(x => x.IdempotencyKey).HasMaxLength(128).UseCollation("utf8mb4_bin");
            e.Property(x => x.RequestHash).HasMaxLength(64);
            e.Property(x => x.PaymentMethod).HasMaxLength(12);
            e.Property(x => x.Channel).HasMaxLength(12);
            e.Property(x => x.Total).HasPrecision(14, 2);
            e.HasIndex(x => x.SessionId).IsUnique();
            e.HasIndex(x => new { x.OwnerKey, x.IdempotencyKey }).IsUnique();
            e.HasOne<BookingSession>().WithMany().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Showtime>().WithMany().HasForeignKey(x => x.ShowtimeId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable("BookingSales", t =>
            {
                t.HasCheckConstraint("CK_BookingSale_Method", "(`Channel`='Online' AND `PaymentMethod`='Online') OR (`Channel`='Counter' AND `PaymentMethod` IN ('Cash','QR'))");
                t.HasCheckConstraint("CK_BookingSale_Total", "`Total` >= 0");
            });
        });
        model.Entity<Ticket>(e =>
        {
            e.Property(x => x.TicketCode).HasMaxLength(40);
            e.HasIndex(x => x.TicketCode).IsUnique();
            e.HasIndex(x => new { x.ShowtimeId, x.SeatId }).IsUnique();
            e.Property(x => x.MovieTitle).HasMaxLength(200);
            e.Property(x => x.RoomName).HasMaxLength(100);
            e.Property(x => x.SeatCode).HasMaxLength(3);
            e.Property(x => x.SeatTier).HasMaxLength(16);
            e.Property(x => x.CustomerType).HasMaxLength(16);
            e.Property(x => x.FormatCode).HasMaxLength(4);
            e.Property(x => x.AgeRatingCode).HasMaxLength(3);
            foreach (var n in new[]
            {
                "Amount",
                "BasePrice",
                "Surcharges",
                "DiscountPercent"
            }

            )
                e.Property<decimal>(n).HasPrecision(14, 2);
            e.Property(x => x.Factor).HasPrecision(8, 4);
            e.HasOne<BookingSale>().WithMany().HasForeignKey(x => x.SaleId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Showtime>().WithMany().HasForeignKey(x => x.ShowtimeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Seat>().WithMany().HasForeignKey(x => x.SeatId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<PricingVersion>().WithMany().HasForeignKey(x => x.PricingVersionId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<MovieBasePriceVersion>().WithMany().HasForeignKey(x => x.MovieBasePriceVersionId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ShowtimeBlock>(e =>
        {
            e.HasIndex(x => x.BookingSessionId).IsUnique();
            e.HasOne<BookingSession>().WithMany().HasForeignKey(x => x.BookingSessionId).OnDelete(DeleteBehavior.Restrict);
        });
        foreach (var type in new[]
        {
            typeof(BookingSession),
            typeof(BookingSale),
            typeof(Ticket)
        }

        )
            foreach (var p in model.Entity(type).Metadata.GetProperties())
                if (p.ClrType == typeof(DateTime))
                {
                    p.SetColumnType("datetime(6)");
                    p.SetValueConverter(new ValueConverter<DateTime, DateTime>(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc)));
                }
    }
}
