using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Precine.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PrecineDbContext))]
[Migration("20261008090000_M5BookingKeyBinaryCollation")]
public sealed class M5BookingKeyBinaryCollation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The MySQL provider omits column collation annotations from generated DDL.
        // Drop only the dependent FK while changing both sides; preserve all data.
        migrationBuilder.DropForeignKey("FK_BookingSessions_BookingOwners_OwnerKey", "BookingSessions");
        migrationBuilder.Sql("ALTER TABLE `BookingOwners` MODIFY COLUMN `Key` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL;");
        migrationBuilder.Sql("ALTER TABLE `BookingSessions` MODIFY COLUMN `OwnerKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL;");
        migrationBuilder.Sql("ALTER TABLE `BookingSales` MODIFY COLUMN `OwnerKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL, MODIFY COLUMN `IdempotencyKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL;");
        migrationBuilder.AddForeignKey("FK_BookingSessions_BookingOwners_OwnerKey", "BookingSessions", "OwnerKey", "BookingOwners", principalColumn: "Key", onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
        => throw new NotSupportedException("Forward-only collation correction: case-distinct payment keys cannot safely merge on rollback.");
}
