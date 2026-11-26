using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace Precine.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M5GlassesLedgerBatchesReturns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "GlassIssuanceBatches",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    ShowtimeId = table.Column<long>(type: "bigint", nullable: false),
                    AccountedLossCount = table.Column<int>(type: "int", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GlassIssuanceBatches", x => x.Id);
                    table.UniqueConstraint("AK_GlassIssuanceBatches_Id_ShowtimeId", x => new { x.Id, x.ShowtimeId });
                    table.CheckConstraint("CK_GlassBatch_Loss", "`AccountedLossCount` >= 0");
                    table.CheckConstraint("CK_GlassBatch_Revision", "`Revision` > 0");
                    table.ForeignKey(
                        name: "FK_GlassIssuanceBatches_Showtimes_ShowtimeId",
                        column: x => x.ShowtimeId,
                        principalTable: "Showtimes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "GlassStockTransactions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    StockId = table.Column<int>(type: "int", nullable: false),
                    Operation = table.Column<string>(type: "varchar(24)", maxLength: 24, nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                    DeltaReady = table.Column<int>(type: "int", nullable: false),
                    DeltaDamagedLost = table.Column<int>(type: "int", nullable: false),
                    ReadyBefore = table.Column<int>(type: "int", nullable: false),
                    DamagedLostBefore = table.Column<int>(type: "int", nullable: false),
                    ReadyAfter = table.Column<int>(type: "int", nullable: false),
                    DamagedLostAfter = table.Column<int>(type: "int", nullable: false),
                    StockRevisionAfter = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ActorEmployeeId = table.Column<long>(type: "bigint", nullable: false),
                    ShowtimeId = table.Column<long>(type: "bigint", nullable: true),
                    BatchId = table.Column<long>(type: "bigint", nullable: true),
                    IdempotencyKey = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: true, collation: "utf8mb4_bin"),
                    RequestHash = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true, collation: "utf8mb4_bin"),
                    ResponseJson = table.Column<string>(type: "longtext", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GlassStockTransactions", x => x.Id);
                    table.CheckConstraint("CK_GlassLedger_Balance", "`ReadyAfter` = `ReadyBefore` + `DeltaReady` AND `DamagedLostAfter` = `DamagedLostBefore` + `DeltaDamagedLost`");
                    table.CheckConstraint("CK_GlassLedger_Counts", "`ReadyBefore` >= 0 AND `DamagedLostBefore` >= 0 AND `ReadyAfter` >= 0 AND `DamagedLostAfter` >= 0");
                    table.CheckConstraint("CK_GlassLedger_Deltas", "(`Operation` = 'ReceiveReady' AND `DeltaReady` = `Quantity` AND `DeltaDamagedLost` = 0) OR (`Operation` IN ('ReadyToDamagedLost','ReturnLoss') AND `DeltaReady` = -`Quantity` AND `DeltaDamagedLost` = `Quantity`) OR (`Operation` = 'DamagedLostToReady' AND `DeltaReady` = `Quantity` AND `DeltaDamagedLost` = -`Quantity`)");
                    table.CheckConstraint("CK_GlassLedger_Link", "(`BatchId` IS NULL AND `ShowtimeId` IS NULL AND `Operation` <> 'ReturnLoss') OR (`BatchId` IS NOT NULL AND `ShowtimeId` IS NOT NULL AND `Operation` <> 'ReceiveReady')");
                    table.CheckConstraint("CK_GlassLedger_Operation", "`Operation` IN ('ReceiveReady','ReadyToDamagedLost','DamagedLostToReady','ReturnLoss')");
                    table.CheckConstraint("CK_GlassLedger_QuantityReason", "`Quantity` > 0 AND CHAR_LENGTH(TRIM(`Reason`)) BETWEEN 1 AND 500 AND BINARY `Reason` = BINARY TRIM(`Reason`)");
                    table.CheckConstraint("CK_GlassLedger_ReplayScope", "(`Operation` = 'ReturnLoss' AND `IdempotencyKey` IS NULL AND `RequestHash` IS NULL) OR (`Operation` <> 'ReturnLoss' AND `IdempotencyKey` IS NOT NULL AND CHAR_LENGTH(TRIM(`IdempotencyKey`)) BETWEEN 1 AND 128 AND `RequestHash` IS NOT NULL AND CHAR_LENGTH(`RequestHash`) = 64)");
                    table.CheckConstraint("CK_GlassLedger_Response", "JSON_VALID(`ResponseJson`) = 1 AND JSON_TYPE(`ResponseJson`) = 'OBJECT'");
                    table.CheckConstraint("CK_GlassLedger_Revision", "`StockRevisionAfter` > 0");
                    table.ForeignKey(
                        name: "FK_GlassStockTransactions_EmployeeAccounts_ActorEmployeeId",
                        column: x => x.ActorEmployeeId,
                        principalTable: "EmployeeAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GlassStockTransactions_GlassIssuanceBatches_BatchId_Showtime~",
                        columns: x => new { x.BatchId, x.ShowtimeId },
                        principalTable: "GlassIssuanceBatches",
                        principalColumns: new[] { "Id", "ShowtimeId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GlassStockTransactions_GlassStocks_StockId",
                        column: x => x.StockId,
                        principalTable: "GlassStocks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GlassStockTransactions_Showtimes_ShowtimeId",
                        column: x => x.ShowtimeId,
                        principalTable: "Showtimes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "GlassReturns",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    ShowtimeId = table.Column<long>(type: "bigint", nullable: false),
                    BatchId = table.Column<long>(type: "bigint", nullable: false),
                    StockTransactionId = table.Column<long>(type: "bigint", nullable: true),
                    IssuedCount = table.Column<int>(type: "int", nullable: false),
                    ReturnedCount = table.Column<int>(type: "int", nullable: false),
                    ActualLossCount = table.Column<int>(type: "int", nullable: false),
                    PreviouslyAccountedLoss = table.Column<int>(type: "int", nullable: false),
                    AdditionalLoss = table.Column<int>(type: "int", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ActorEmployeeId = table.Column<long>(type: "bigint", nullable: false),
                    StockRevisionAfter = table.Column<long>(type: "bigint", nullable: false),
                    BatchRevisionAfter = table.Column<long>(type: "bigint", nullable: false),
                    IdempotencyKey = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false, collation: "utf8mb4_bin"),
                    RequestHash = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_bin"),
                    ResponseJson = table.Column<string>(type: "longtext", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GlassReturns", x => x.Id);
                    table.CheckConstraint("CK_GlassReturn_Counts", "`ReturnedCount` >= 0 AND `IssuedCount` >= `ReturnedCount` AND `ActualLossCount` >= 0 AND `PreviouslyAccountedLoss` >= 0 AND `AdditionalLoss` >= 0");
                    table.CheckConstraint("CK_GlassReturn_Equations", "`ActualLossCount` = `IssuedCount` - `ReturnedCount` AND `AdditionalLoss` = `ActualLossCount` - `PreviouslyAccountedLoss`");
                    table.CheckConstraint("CK_GlassReturn_Ledger", "(`AdditionalLoss` = 0 AND `StockTransactionId` IS NULL) OR (`AdditionalLoss` > 0 AND `StockTransactionId` IS NOT NULL)");
                    table.CheckConstraint("CK_GlassReturn_Replay", "CHAR_LENGTH(TRIM(`IdempotencyKey`)) BETWEEN 1 AND 128 AND CHAR_LENGTH(`RequestHash`) = 64 AND JSON_VALID(`ResponseJson`) = 1 AND JSON_TYPE(`ResponseJson`) = 'OBJECT'");
                    table.CheckConstraint("CK_GlassReturn_Revision", "`StockRevisionAfter` > 0 AND `BatchRevisionAfter` > 0");
                    table.ForeignKey(
                        name: "FK_GlassReturns_EmployeeAccounts_ActorEmployeeId",
                        column: x => x.ActorEmployeeId,
                        principalTable: "EmployeeAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GlassReturns_GlassIssuanceBatches_BatchId_ShowtimeId",
                        columns: x => new { x.BatchId, x.ShowtimeId },
                        principalTable: "GlassIssuanceBatches",
                        principalColumns: new[] { "Id", "ShowtimeId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GlassReturns_GlassStockTransactions_StockTransactionId",
                        column: x => x.StockTransactionId,
                        principalTable: "GlassStockTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GlassReturns_Showtimes_ShowtimeId",
                        column: x => x.ShowtimeId,
                        principalTable: "Showtimes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_GlassIssuanceBatches_ShowtimeId",
                table: "GlassIssuanceBatches",
                column: "ShowtimeId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GlassReturns_ActorEmployeeId_IdempotencyKey",
                table: "GlassReturns",
                columns: new[] { "ActorEmployeeId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GlassReturns_BatchId",
                table: "GlassReturns",
                column: "BatchId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GlassReturns_BatchId_ShowtimeId",
                table: "GlassReturns",
                columns: new[] { "BatchId", "ShowtimeId" });

            migrationBuilder.CreateIndex(
                name: "IX_GlassReturns_CompletedAtUtc_Id",
                table: "GlassReturns",
                columns: new[] { "CompletedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_GlassReturns_ShowtimeId",
                table: "GlassReturns",
                column: "ShowtimeId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GlassReturns_StockTransactionId",
                table: "GlassReturns",
                column: "StockTransactionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GlassStockTransactions_ActorEmployeeId_IdempotencyKey",
                table: "GlassStockTransactions",
                columns: new[] { "ActorEmployeeId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GlassStockTransactions_BatchId_ShowtimeId",
                table: "GlassStockTransactions",
                columns: new[] { "BatchId", "ShowtimeId" });

            migrationBuilder.CreateIndex(
                name: "IX_GlassStockTransactions_CreatedAtUtc_Id",
                table: "GlassStockTransactions",
                columns: new[] { "CreatedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_GlassStockTransactions_Id_BatchId_ShowtimeId",
                table: "GlassStockTransactions",
                columns: new[] { "Id", "BatchId", "ShowtimeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GlassStockTransactions_ShowtimeId_Id",
                table: "GlassStockTransactions",
                columns: new[] { "ShowtimeId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_GlassStockTransactions_StockId",
                table: "GlassStockTransactions",
                column: "StockId");

            // MySQL EF provider ignores column collation annotations when generating scripts.
            // Enforce exact, case-sensitive replay keys/hashes in both migration and exported SQL.
            migrationBuilder.Sql("ALTER TABLE `GlassStockTransactions` MODIFY COLUMN `IdempotencyKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NULL, MODIFY COLUMN `RequestHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NULL;");
            migrationBuilder.Sql("ALTER TABLE `GlassReturns` MODIFY COLUMN `IdempotencyKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL, MODIFY COLUMN `RequestHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL;");

            // EF alternate keys cannot contain nullable properties. Keep the modeled single-ID FK,
            // then enforce the exact ledger/batch/showtime relationship using this composite DB FK.
            migrationBuilder.AddForeignKey(
                name: "FK_GlassReturns_LossLedger_Batch_Showtime",
                table: "GlassReturns",
                columns: new[] { "StockTransactionId", "BatchId", "ShowtimeId" },
                principalTable: "GlassStockTransactions",
                principalColumns: new[] { "Id", "BatchId", "ShowtimeId" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GlassReturns");

            migrationBuilder.DropTable(
                name: "GlassStockTransactions");

            migrationBuilder.DropTable(
                name: "GlassIssuanceBatches");
        }
    }
}
