using Microsoft.EntityFrameworkCore;
using Precine.Core.Entities;

namespace Precine.Infrastructure.Persistence;
public sealed partial class PrecineDbContext
{
    private static void ConfigureCatalog(ModelBuilder model)
    {
        model.Entity<Genre>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            e.HasIndex(x => x.Name).IsUnique();
        });
        model.Entity<Movie>(e =>
        {
            e.Property(x => x.StartDate).HasConversion(v => v.ToDateTime(TimeOnly.MinValue), v => DateOnly.FromDateTime(v)).HasColumnType("date");
            e.Property(x => x.EndDate).HasConversion(v => v.ToDateTime(TimeOnly.MinValue), v => DateOnly.FromDateTime(v)).HasColumnType("date");
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Director).HasMaxLength(200);
            e.Property(x => x.Cast).HasMaxLength(2000);
            e.Property(x => x.Description).HasMaxLength(10000);
            e.Property(x => x.PosterPath).HasMaxLength(200);
            e.Property(x => x.AgeRatingCode).HasMaxLength(3);
            e.Property(x => x.Revision).IsConcurrencyToken();
            e.HasOne<AgeRating>().WithMany().HasForeignKey(x => x.AgeRatingCode).OnDelete(DeleteBehavior.Restrict);
            e.ToTable("Movies", t =>
            {
                t.HasCheckConstraint("CK_Movie_Duration", "`DurationMinutes` > 0");
                t.HasCheckConstraint("CK_Movie_Dates", "`EndDate` >= `StartDate`");
            });
        });
        model.Entity<MovieGenre>(e =>
        {
            e.HasKey(x => new { x.MovieId, x.GenreId });
            e.HasOne<Movie>().WithMany().HasForeignKey(x => x.MovieId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Genre>().WithMany().HasForeignKey(x => x.GenreId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<MovieFormat>(e =>
        {
            e.HasKey(x => new { x.MovieId, x.FormatCode });
            e.Property(x => x.FormatCode).HasMaxLength(4);
            e.HasOne<Movie>().WithMany().HasForeignKey(x => x.MovieId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<ScreeningFormat>().WithMany().HasForeignKey(x => x.FormatCode).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<SchedulingGuard>(e =>
        {
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasData(new SchedulingGuard());
            e.ToTable("SchedulingGuards", t => t.HasCheckConstraint("CK_SchedulingGuard_Singleton", "`Id` = 1"));
        });
        model.Entity<Showtime>(e =>
        {
            e.Property(x => x.FormatCode).HasMaxLength(4);
            e.Property(x => x.StartsAtUtc).HasColumnType("datetime(6)");
            e.Property(x => x.EndsAtUtc).HasColumnType("datetime(6)");
            e.Property(x => x.Revision).IsConcurrencyToken();
            e.HasIndex(x => new { x.RoomId, x.StartsAtUtc });
            e.HasIndex(x => new { x.MovieId, x.StartsAtUtc });
            e.HasOne<Movie>().WithMany().HasForeignKey(x => x.MovieId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Room>().WithMany().HasForeignKey(x => x.RoomId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ScreeningFormat>().WithMany().HasForeignKey(x => x.FormatCode).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<PricingVersion>().WithMany().HasForeignKey(x => x.PricingVersionId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<MovieBasePriceVersion>().WithMany().HasForeignKey(x => x.MovieBasePriceVersionId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable("Showtimes", t => t.HasCheckConstraint("CK_Showtime_End", "`EndsAtUtc` > `StartsAtUtc`"));
        });
        model.Entity<ShowtimeBlock>(e =>
        {
            e.Property(x => x.ExpiresAtUtc).HasColumnType("datetime(6)");
            e.HasIndex(x => x.ShowtimeId);
            e.HasOne<Showtime>().WithMany().HasForeignKey(x => x.ShowtimeId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable("ShowtimeBlocks", t => t.HasCheckConstraint("CK_ShowtimeBlock_Expiry", "`IsSold` = 1 OR `ExpiresAtUtc` IS NOT NULL"));
        });
        model.Entity<PricingVersion>(e =>
        {
            foreach (var name in new[]
            {
                "RegularSurcharge",
                "VipSurcharge",
                "TwoDSurcharge",
                "ThreeDSurcharge",
                "ImaxSurcharge",
                "WeekdaySurcharge",
                "WeekendSurcharge"
            }

            )
                e.Property<decimal>(name).HasPrecision(14, 2);
            foreach (var name in new[]
            {
                "AdultFactor",
                "ChildFactor",
                "SeniorFactor",
                "StudentFactor"
            }

            )
                e.Property<decimal>(name).HasPrecision(8, 4);
            e.Property(x => x.EffectiveAtUtc).HasColumnType("datetime(6)");
            e.Property(x => x.CreatedAtUtc).HasColumnType("datetime(6)");
            e.Property(x => x.LockedAtUtc).HasColumnType("datetime(6)");
            e.Property(x => x.Revision).IsConcurrencyToken();
            e.HasIndex(x => x.EffectiveAtUtc).IsUnique();
            e.HasOne<EmployeeAccount>().WithMany().HasForeignKey(x => x.ChangedByEmployeeId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable("PricingVersions", t => t.HasCheckConstraint("CK_Pricing_Values", "`RegularSurcharge` >= 0 AND `VipSurcharge` >= 0 AND `TwoDSurcharge` >= 0 AND `ThreeDSurcharge` >= 0 AND `ImaxSurcharge` >= 0 AND `WeekdaySurcharge` >= 0 AND `WeekendSurcharge` >= 0 AND `AdultFactor` > 0 AND `ChildFactor` > 0 AND `SeniorFactor` > 0 AND `StudentFactor` > 0"));
        });
        model.Entity<MovieBasePriceVersion>(e =>
        {
            e.Property(x => x.Price).HasPrecision(14, 2);
            e.Property(x => x.EffectiveAtUtc).HasColumnType("datetime(6)");
            e.Property(x => x.CreatedAtUtc).HasColumnType("datetime(6)");
            e.Property(x => x.LockedAtUtc).HasColumnType("datetime(6)");
            e.Property(x => x.Revision).IsConcurrencyToken();
            e.HasIndex(x => new { x.MovieId, x.EffectiveAtUtc }).IsUnique();
            e.HasOne<Movie>().WithMany().HasForeignKey(x => x.MovieId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<EmployeeAccount>().WithMany().HasForeignKey(x => x.ChangedByEmployeeId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable("MovieBasePriceVersions", t => t.HasCheckConstraint("CK_BasePrice_Positive", "`Price` >= 0"));
        });
        model.Entity<UploadedImage>(e =>
        {
            e.Property(x => x.Path).HasMaxLength(200);
            e.HasIndex(x => x.Path).IsUnique();
            e.Property(x => x.CreatedAtUtc).HasColumnType("datetime(6)");
        });
        foreach (var entity in new[]
        {
            typeof(Showtime),
            typeof(ShowtimeBlock),
            typeof(PricingVersion),
            typeof(MovieBasePriceVersion),
            typeof(UploadedImage)
        }

        )
            foreach (var property in model.Entity(entity).Metadata.GetProperties())
                if (property.ClrType == typeof(DateTime) || property.ClrType == typeof(DateTime? ))
                    property.SetValueConverter(new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime, DateTime>(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc)));
    }
}

