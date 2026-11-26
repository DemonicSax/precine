using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace Precine.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M3BookingHoldsSalesTickets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "BookingSessionId",
                table: "ShowtimeBlocks",
                type: "char(36)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "BookingOwners",
                columns: table => new
                {
                    Key = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_bin"),
                    ActiveSessionId = table.Column<Guid>(type: "char(36)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BookingOwners", x => x.Key);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "BookingSessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    OwnerKey = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_bin"),
                    ShowtimeId = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Status = table.Column<string>(type: "varchar(12)", maxLength: 12, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BookingSessions", x => x.Id);
                    table.CheckConstraint("CK_BookingSession_Deadline", "`ExpiresAtUtc` > `CreatedAtUtc`");
                    table.CheckConstraint("CK_BookingSession_Status", "`Status` IN ('Active','Released','Expired','Completed')");
                    table.ForeignKey(
                        name: "FK_BookingSessions_BookingOwners_OwnerKey",
                        column: x => x.OwnerKey,
                        principalTable: "BookingOwners",
                        principalColumn: "Key",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BookingSessions_Showtimes_ShowtimeId",
                        column: x => x.ShowtimeId,
                        principalTable: "Showtimes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "BookingSales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    SessionId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ShowtimeId = table.Column<long>(type: "bigint", nullable: false),
                    CustomerFullName = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    CustomerEmail = table.Column<string>(type: "varchar(254)", maxLength: 254, nullable: false),
                    OwnerKey = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_bin"),
                    IdempotencyKey = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false, collation: "utf8mb4_bin"),
                    RequestHash = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    PaymentMethod = table.Column<string>(type: "varchar(12)", maxLength: 12, nullable: false),
                    Channel = table.Column<string>(type: "varchar(12)", maxLength: 12, nullable: false),
                    Total = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BookingSales", x => x.Id);
                    table.CheckConstraint("CK_BookingSale_Method", "(`Channel`='Online' AND `PaymentMethod`='Online') OR (`Channel`='Counter' AND `PaymentMethod` IN ('Cash','QR'))");
                    table.CheckConstraint("CK_BookingSale_Total", "`Total` >= 0");
                    table.ForeignKey(
                        name: "FK_BookingSales_BookingSessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "BookingSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BookingSales_Showtimes_ShowtimeId",
                        column: x => x.ShowtimeId,
                        principalTable: "Showtimes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Tickets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    TicketCode = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                    SaleId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ShowtimeId = table.Column<long>(type: "bigint", nullable: false),
                    SeatId = table.Column<long>(type: "bigint", nullable: false),
                    SeatCode = table.Column<string>(type: "varchar(3)", maxLength: 3, nullable: false),
                    SeatTier = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    CustomerType = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    MovieTitle = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    RoomName = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    FormatCode = table.Column<string>(type: "varchar(4)", maxLength: 4, nullable: false),
                    AgeRatingCode = table.Column<string>(type: "varchar(3)", maxLength: 3, nullable: false),
                    StartsAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    EndsAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    BasePrice = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    Surcharges = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    Factor = table.Column<decimal>(type: "decimal(8,4)", precision: 8, scale: 4, nullable: false),
                    DiscountPercent = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    PricingVersionId = table.Column<long>(type: "bigint", nullable: false),
                    MovieBasePriceVersionId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tickets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Tickets_BookingSales_SaleId",
                        column: x => x.SaleId,
                        principalTable: "BookingSales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Tickets_MovieBasePriceVersions_MovieBasePriceVersionId",
                        column: x => x.MovieBasePriceVersionId,
                        principalTable: "MovieBasePriceVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Tickets_PricingVersions_PricingVersionId",
                        column: x => x.PricingVersionId,
                        principalTable: "PricingVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Tickets_Seats_SeatId",
                        column: x => x.SeatId,
                        principalTable: "Seats",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Tickets_Showtimes_ShowtimeId",
                        column: x => x.ShowtimeId,
                        principalTable: "Showtimes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "SeatOccupancies",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    ShowtimeId = table.Column<long>(type: "bigint", nullable: false),
                    SeatId = table.Column<long>(type: "bigint", nullable: false),
                    SessionId = table.Column<Guid>(type: "char(36)", nullable: false),
                    TicketId = table.Column<Guid>(type: "char(36)", nullable: true),
                    CustomerType = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeatOccupancies", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SeatOccupancies_BookingSessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "BookingSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SeatOccupancies_CustomerTypes_CustomerType",
                        column: x => x.CustomerType,
                        principalTable: "CustomerTypes",
                        principalColumn: "Code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SeatOccupancies_Seats_SeatId",
                        column: x => x.SeatId,
                        principalTable: "Seats",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SeatOccupancies_Showtimes_ShowtimeId",
                        column: x => x.ShowtimeId,
                        principalTable: "Showtimes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SeatOccupancies_Tickets_TicketId",
                        column: x => x.TicketId,
                        principalTable: "Tickets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_ShowtimeBlocks_BookingSessionId",
                table: "ShowtimeBlocks",
                column: "BookingSessionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BookingSales_OwnerKey_IdempotencyKey",
                table: "BookingSales",
                columns: new[] { "OwnerKey", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BookingSales_SessionId",
                table: "BookingSales",
                column: "SessionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BookingSales_ShowtimeId",
                table: "BookingSales",
                column: "ShowtimeId");

            migrationBuilder.CreateIndex(
                name: "IX_BookingSessions_OwnerKey_Status",
                table: "BookingSessions",
                columns: new[] { "OwnerKey", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_BookingSessions_ShowtimeId",
                table: "BookingSessions",
                column: "ShowtimeId");

            migrationBuilder.CreateIndex(
                name: "IX_BookingSessions_Status_ExpiresAtUtc",
                table: "BookingSessions",
                columns: new[] { "Status", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SeatOccupancies_CustomerType",
                table: "SeatOccupancies",
                column: "CustomerType");

            migrationBuilder.CreateIndex(
                name: "IX_SeatOccupancies_SeatId",
                table: "SeatOccupancies",
                column: "SeatId");

            migrationBuilder.CreateIndex(
                name: "IX_SeatOccupancies_SessionId",
                table: "SeatOccupancies",
                column: "SessionId");

            migrationBuilder.CreateIndex(
                name: "IX_SeatOccupancies_ShowtimeId_SeatId",
                table: "SeatOccupancies",
                columns: new[] { "ShowtimeId", "SeatId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SeatOccupancies_TicketId",
                table: "SeatOccupancies",
                column: "TicketId");

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_MovieBasePriceVersionId",
                table: "Tickets",
                column: "MovieBasePriceVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_PricingVersionId",
                table: "Tickets",
                column: "PricingVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_SaleId",
                table: "Tickets",
                column: "SaleId");

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_SeatId",
                table: "Tickets",
                column: "SeatId");

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_ShowtimeId_SeatId",
                table: "Tickets",
                columns: new[] { "ShowtimeId", "SeatId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_TicketCode",
                table: "Tickets",
                column: "TicketCode",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_ShowtimeBlocks_BookingSessions_BookingSessionId",
                table: "ShowtimeBlocks",
                column: "BookingSessionId",
                principalTable: "BookingSessions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ShowtimeBlocks_BookingSessions_BookingSessionId",
                table: "ShowtimeBlocks");

            migrationBuilder.DropTable(
                name: "SeatOccupancies");

            migrationBuilder.DropTable(
                name: "Tickets");

            migrationBuilder.DropTable(
                name: "BookingSales");

            migrationBuilder.DropTable(
                name: "BookingSessions");

            migrationBuilder.DropTable(
                name: "BookingOwners");

            migrationBuilder.DropIndex(
                name: "IX_ShowtimeBlocks_BookingSessionId",
                table: "ShowtimeBlocks");

            migrationBuilder.DropColumn(
                name: "BookingSessionId",
                table: "ShowtimeBlocks");
        }
    }
}
