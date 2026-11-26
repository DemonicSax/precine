using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Precine.Core.Entities;

namespace Precine.Infrastructure.Persistence;
public sealed partial class PrecineDbContext
{
    public DbSet<GlassStockTransaction> GlassStockTransactions => Set<GlassStockTransaction>();
    public DbSet<GlassIssuanceBatch> GlassIssuanceBatches => Set<GlassIssuanceBatch>();
    public DbSet<GlassReturn> GlassReturns => Set<GlassReturn>();

    private static void ConfigureGlasses(ModelBuilder model)
    {
        model.Entity<GlassIssuanceBatch>(e =>
        {
            e.HasIndex(x => x.ShowtimeId).IsUnique();
            e.HasAlternateKey(x => new { x.Id, x.ShowtimeId });
            e.Property(x => x.Revision).IsConcurrencyToken();
            e.HasOne<Showtime>().WithMany().HasForeignKey(x => x.ShowtimeId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable("GlassIssuanceBatches", t =>
            {
                t.HasCheckConstraint("CK_GlassBatch_Loss", "`AccountedLossCount` >= 0");
                t.HasCheckConstraint("CK_GlassBatch_Revision", "`Revision` > 0");
            });
        });
        model.Entity<GlassStockTransaction>(e =>
        {
            e.Property(x => x.Operation).HasMaxLength(24);
            e.Property(x => x.Reason).HasMaxLength(500);
            e.Property(x => x.IdempotencyKey).HasMaxLength(128).UseCollation("utf8mb4_bin");
            e.Property(x => x.RequestHash).HasMaxLength(64).UseCollation("utf8mb4_bin");
            e.Property(x => x.ResponseJson).HasColumnType("longtext");
            e.HasIndex(x => new { x.ActorEmployeeId, x.IdempotencyKey }).IsUnique();
            e.HasIndex(x => new { x.CreatedAtUtc, x.Id });
            e.HasIndex(x => new { x.ShowtimeId, x.Id });
            e.HasOne<EmployeeAccount>().WithMany().HasForeignKey(x => x.ActorEmployeeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<GlassStock>().WithMany().HasForeignKey(x => x.StockId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Showtime>().WithMany().HasForeignKey(x => x.ShowtimeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<GlassIssuanceBatch>().WithMany().HasForeignKey(x => new { x.BatchId, x.ShowtimeId })
                .HasPrincipalKey(x => new { x.Id, x.ShowtimeId }).OnDelete(DeleteBehavior.Restrict);
            // Nullable unique principal index supports the additional composite DB FK in the migration.
            e.HasIndex(x => new { x.Id, x.BatchId, x.ShowtimeId }).IsUnique();
            e.ToTable("GlassStockTransactions", t =>
            {
                t.HasCheckConstraint("CK_GlassLedger_Operation", "`Operation` IN ('ReceiveReady','ReadyToDamagedLost','DamagedLostToReady','ReturnLoss')");
                t.HasCheckConstraint("CK_GlassLedger_QuantityReason", "`Quantity` > 0 AND CHAR_LENGTH(TRIM(`Reason`)) BETWEEN 1 AND 500 AND BINARY `Reason` = BINARY TRIM(`Reason`)");
                t.HasCheckConstraint("CK_GlassLedger_Counts", "`ReadyBefore` >= 0 AND `DamagedLostBefore` >= 0 AND `ReadyAfter` >= 0 AND `DamagedLostAfter` >= 0");
                t.HasCheckConstraint("CK_GlassLedger_Balance", "`ReadyAfter` = `ReadyBefore` + `DeltaReady` AND `DamagedLostAfter` = `DamagedLostBefore` + `DeltaDamagedLost`");
                t.HasCheckConstraint("CK_GlassLedger_Deltas", "(`Operation` = 'ReceiveReady' AND `DeltaReady` = `Quantity` AND `DeltaDamagedLost` = 0) OR (`Operation` IN ('ReadyToDamagedLost','ReturnLoss') AND `DeltaReady` = -`Quantity` AND `DeltaDamagedLost` = `Quantity`) OR (`Operation` = 'DamagedLostToReady' AND `DeltaReady` = `Quantity` AND `DeltaDamagedLost` = -`Quantity`)");
                t.HasCheckConstraint("CK_GlassLedger_Link", "(`BatchId` IS NULL AND `ShowtimeId` IS NULL AND `Operation` <> 'ReturnLoss') OR (`BatchId` IS NOT NULL AND `ShowtimeId` IS NOT NULL AND `Operation` <> 'ReceiveReady')");
                t.HasCheckConstraint("CK_GlassLedger_ReplayScope", "(`Operation` = 'ReturnLoss' AND `IdempotencyKey` IS NULL AND `RequestHash` IS NULL) OR (`Operation` <> 'ReturnLoss' AND `IdempotencyKey` IS NOT NULL AND CHAR_LENGTH(TRIM(`IdempotencyKey`)) BETWEEN 1 AND 128 AND `RequestHash` IS NOT NULL AND CHAR_LENGTH(`RequestHash`) = 64)");
                t.HasCheckConstraint("CK_GlassLedger_Response", "JSON_VALID(`ResponseJson`) = 1 AND JSON_TYPE(`ResponseJson`) = 'OBJECT'");
                t.HasCheckConstraint("CK_GlassLedger_Revision", "`StockRevisionAfter` > 0");
            });
        });
        model.Entity<GlassReturn>(e =>
        {
            e.Property(x => x.IdempotencyKey).HasMaxLength(128).UseCollation("utf8mb4_bin");
            e.Property(x => x.RequestHash).HasMaxLength(64).UseCollation("utf8mb4_bin");
            e.Property(x => x.ResponseJson).HasColumnType("longtext");
            e.HasIndex(x => x.ShowtimeId).IsUnique();
            e.HasIndex(x => x.BatchId).IsUnique();
            e.HasIndex(x => x.StockTransactionId).IsUnique();
            e.HasIndex(x => new { x.ActorEmployeeId, x.IdempotencyKey }).IsUnique();
            e.HasIndex(x => new { x.CompletedAtUtc, x.Id });
            e.HasOne<EmployeeAccount>().WithMany().HasForeignKey(x => x.ActorEmployeeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Showtime>().WithMany().HasForeignKey(x => x.ShowtimeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<GlassIssuanceBatch>().WithMany().HasForeignKey(x => new { x.BatchId, x.ShowtimeId })
                .HasPrincipalKey(x => new { x.Id, x.ShowtimeId }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<GlassStockTransaction>().WithMany().HasForeignKey(x => x.StockTransactionId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable("GlassReturns", t =>
            {
                t.HasCheckConstraint("CK_GlassReturn_Counts", "`ReturnedCount` >= 0 AND `IssuedCount` >= `ReturnedCount` AND `ActualLossCount` >= 0 AND `PreviouslyAccountedLoss` >= 0 AND `AdditionalLoss` >= 0");
                t.HasCheckConstraint("CK_GlassReturn_Equations", "`ActualLossCount` = `IssuedCount` - `ReturnedCount` AND `AdditionalLoss` = `ActualLossCount` - `PreviouslyAccountedLoss`");
                t.HasCheckConstraint("CK_GlassReturn_Ledger", "(`AdditionalLoss` = 0 AND `StockTransactionId` IS NULL) OR (`AdditionalLoss` > 0 AND `StockTransactionId` IS NOT NULL)");
                t.HasCheckConstraint("CK_GlassReturn_Replay", "CHAR_LENGTH(TRIM(`IdempotencyKey`)) BETWEEN 1 AND 128 AND CHAR_LENGTH(`RequestHash`) = 64 AND JSON_VALID(`ResponseJson`) = 1 AND JSON_TYPE(`ResponseJson`) = 'OBJECT'");
                t.HasCheckConstraint("CK_GlassReturn_Revision", "`StockRevisionAfter` > 0 AND `BatchRevisionAfter` > 0");
            });
        });
        foreach (var type in new[] { typeof(GlassStockTransaction), typeof(GlassReturn) })
        {
            foreach (var p in model.Entity(type).Metadata.GetProperties().Where(p => p.ClrType == typeof(DateTime)))
            {
                p.SetColumnType("datetime(6)");
                p.SetValueConverter(new ValueConverter<DateTime, DateTime>(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc)));
            }
        }
    }
}
