using Microsoft.EntityFrameworkCore;
using Precine.Core.Entities;

namespace Precine.Infrastructure.Persistence;

public sealed partial class PrecineDbContext(DbContextOptions<PrecineDbContext> options) : DbContext(options)
{
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        => optionsBuilder.AddInterceptors(MariaDbMigrationCompatibilityInterceptor.Instance);

    public DbSet<EmployeeAccount> EmployeeAccounts => Set<EmployeeAccount>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<CustomerAccount> CustomerAccounts => Set<CustomerAccount>();
    public DbSet<PasswordResetChallenge> PasswordResetChallenges => Set<PasswordResetChallenge>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<Seat> Seats => Set<Seat>();
    public DbSet<RoomFormat> RoomFormats => Set<RoomFormat>();
    public DbSet<ScreeningFormat> ScreeningFormats => Set<ScreeningFormat>();
    public DbSet<AgeRating> AgeRatings => Set<AgeRating>();
    public DbSet<CustomerType> CustomerTypes => Set<CustomerType>();
    public DbSet<GlassStock> GlassStocks => Set<GlassStock>();
    public DbSet<Genre> Genres => Set<Genre>();
    public DbSet<Movie> Movies => Set<Movie>();
    public DbSet<MovieGenre> MovieGenres => Set<MovieGenre>();
    public DbSet<MovieFormat> MovieFormats => Set<MovieFormat>();
    public DbSet<Showtime> Showtimes => Set<Showtime>();
    public DbSet<ShowtimeBlock> ShowtimeBlocks => Set<ShowtimeBlock>();
    public DbSet<SchedulingGuard> SchedulingGuards => Set<SchedulingGuard>();
    public DbSet<PricingVersion> PricingVersions => Set<PricingVersion>();
    public DbSet<MovieBasePriceVersion> MovieBasePriceVersions => Set<MovieBasePriceVersion>();
    public DbSet<UploadedImage> UploadedImages => Set<UploadedImage>();

    public DbSet<BookingOwner> BookingOwners => Set<BookingOwner>();
    public DbSet<BookingSession> BookingSessions => Set<BookingSession>();
    public DbSet<SeatOccupancy> SeatOccupancies => Set<SeatOccupancy>();
    public DbSet<BookingSale> BookingSales => Set<BookingSale>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    protected override void OnModelCreating(ModelBuilder model)
    {
        ConfigureCatalog(model);
        ConfigureBooking(model);
        ConfigureCommerce(model);
        ConfigureGlasses(model);
        model.Entity<EmployeeAccount>(e =>
        {
            e.Property(x => x.FullName).HasMaxLength(200);
            e.Property(x => x.Email).HasMaxLength(254);
            e.Property(x => x.PhoneNumber).HasMaxLength(32);
            e.Property(x => x.DateOfBirth).HasConversion(
                value => value.HasValue ? value.Value.ToDateTime(TimeOnly.MinValue) : (DateTime?)null,
                value => value.HasValue ? DateOnly.FromDateTime(value.Value) : (DateOnly?)null).HasColumnType("date");
            e.Property(x => x.Address).HasMaxLength(500);
            e.Property(x => x.ProfileRevision).IsConcurrencyToken().HasDefaultValue(1);
            e.Property(x => x.Username).HasMaxLength(100);
            e.Property(x => x.UsernameNormalized).HasMaxLength(100).UseCollation("utf8mb4_bin");
            e.HasIndex(x => x.UsernameNormalized).IsUnique();
            e.Property(x => x.PasswordHash).HasMaxLength(512);
            e.HasOne(x => x.Role).WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Restrict);
            e.Navigation(x => x.Role).AutoInclude();
            e.Property(x => x.SecurityVersion).IsConcurrencyToken();
            e.ToTable("EmployeeAccounts");
        });
        model.Entity<Role>(e =>
        {
            e.Property(x => x.PermissionVersion).HasDefaultValue(1);
            e.Property(x => x.Name).HasMaxLength(50);
            e.Property(x => x.NameNormalized).HasMaxLength(50).UseCollation("utf8mb4_bin");
            e.HasIndex(x => x.NameNormalized).IsUnique();
            e.Property(x => x.Revision).IsConcurrencyToken();
            e.HasMany(x => x.Permissions).WithOne().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Cascade);
            e.Navigation(x => x.Permissions).AutoInclude();
            e.HasData(new Role { Id = 1, Name = "Admin", NameNormalized = "ADMIN", IsSystem = true }, new Role { Id = 2, Name = "Manager", NameNormalized = "MANAGER", IsSystem = true }, new Role { Id = 3, Name = "Staff", NameNormalized = "STAFF", IsSystem = true });
        });
        model.Entity<RolePermission>(e =>
        {
            e.HasKey(x => new { x.RoleId, x.PermissionKey });
            e.Property(x => x.PermissionKey).HasMaxLength(80).UseCollation("utf8mb4_bin");
            e.HasData(new long[] { 1, 2, 3 }.SelectMany(id => Core.Security.PermissionCatalog.Defaults(id).Select(key => new RolePermission { RoleId = id, PermissionKey = key })));
        });
        model.Entity<CustomerAccount>(e =>
        {
            e.Property(x => x.Email).HasMaxLength(254);
            e.Property(x => x.EmailNormalized).HasMaxLength(254).UseCollation("utf8mb4_bin");
            e.HasIndex(x => x.EmailNormalized).IsUnique();
            e.Property(x => x.FullName).HasMaxLength(200);
            e.Property(x => x.PasswordHash).HasMaxLength(512);
            e.Property(x => x.SecurityVersion).IsConcurrencyToken();
        });
        model.Entity<PasswordResetChallenge>(e =>
        {
            e.Property(x => x.CodeHash).HasMaxLength(512);
            e.Property(x => x.CreatedAtUtc).HasColumnType("datetime(6)");
            e.Property(x => x.ExpiresAtUtc).HasColumnType("datetime(6)");
            e.Property(x => x.ConsumedAtUtc).HasColumnType("datetime(6)");
            e.HasIndex(x => new { x.CustomerId, x.ExpiresAtUtc });
            e.HasOne<CustomerAccount>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<Room>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Revision).IsConcurrencyToken();
        });
        model.Entity<Seat>(e =>
        {
            e.Property(x => x.RowLetter).HasMaxLength(1);
            e.Property(x => x.Code).HasMaxLength(3);
            e.Property(x => x.Tier).HasMaxLength(16);
            e.HasIndex(x => new { x.RoomId, x.Code }).IsUnique();
            e.HasIndex(x => new { x.RoomId, x.RowLetter, x.SeatNumber }).IsUnique();
            e.HasOne<Room>().WithMany().HasForeignKey(x => x.RoomId).OnDelete(DeleteBehavior.Cascade);
            e.ToTable("Seats", t =>
            {
                t.HasCheckConstraint("CK_Seat_Number", "`SeatNumber` BETWEEN 1 AND 10");
                t.HasCheckConstraint("CK_Seat_RowTier", "(`RowLetter` IN ('A','B','C') AND `Tier` = 'Regular') OR (`RowLetter` IN ('D','E','F','G','H','I','J') AND `Tier` = 'VIP')");
            });
        });
        model.Entity<ScreeningFormat>(e =>
        {
            e.HasKey(x => x.Code);
            e.Property(x => x.Code).HasMaxLength(4);
            e.ToTable("ScreeningFormats", t => t.HasCheckConstraint("CK_Format_Code", "`Code` IN ('2D','3D','IMAX')"));
        });
        model.Entity<RoomFormat>(e =>
        {
            e.HasKey(x => new { x.RoomId, x.FormatCode });
            e.Property(x => x.FormatCode).HasMaxLength(4);
            e.HasOne<Room>().WithMany().HasForeignKey(x => x.RoomId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<ScreeningFormat>().WithMany().HasForeignKey(x => x.FormatCode).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<AgeRating>(e => { e.HasKey(x => x.Code); e.Property(x => x.Code).HasMaxLength(3); });
        model.Entity<CustomerType>(e =>
        {
            e.HasKey(x => x.Code);
            e.Property(x => x.Code).HasMaxLength(16);
            e.Property(x => x.Factor).HasPrecision(8, 4);
            e.ToTable("CustomerTypes", t => t.HasCheckConstraint("CK_CustomerType_Factor", "`Factor` > 0"));
        });
        model.Entity<GlassStock>(e =>
        {
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Revision).IsConcurrencyToken();
            e.ToTable("GlassStocks", t =>
            {
                t.HasCheckConstraint("CK_GlassStock_Singleton", "`Id` = 1");
                t.HasCheckConstraint("CK_GlassStock_Counts", "`ReadyCount` >= 0 AND `DamagedLostCount` >= 0");
            });
        });
    }
}




