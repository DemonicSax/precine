using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace Precine.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M2CatalogSchedulingPricing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Genres",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    Name = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Genres", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Movies",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    Title = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    Director = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    Cast = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: false),
                    Description = table.Column<string>(type: "varchar(10000)", maxLength: 10000, nullable: false),
                    DurationMinutes = table.Column<int>(type: "int", nullable: false),
                    AgeRatingCode = table.Column<string>(type: "varchar(3)", maxLength: 3, nullable: false),
                    PosterPath = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    StartDate = table.Column<DateTime>(type: "date", nullable: false),
                    EndDate = table.Column<DateTime>(type: "date", nullable: false),
                    IsDeleted = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Movies", x => x.Id);
                    table.CheckConstraint("CK_Movie_Dates", "`EndDate` >= `StartDate`");
                    table.CheckConstraint("CK_Movie_Duration", "`DurationMinutes` > 0");
                    table.ForeignKey(
                        name: "FK_Movies_AgeRatings_AgeRatingCode",
                        column: x => x.AgeRatingCode,
                        principalTable: "AgeRatings",
                        principalColumn: "Code",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PricingVersions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    RegularSurcharge = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    VipSurcharge = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    TwoDSurcharge = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    ThreeDSurcharge = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    ImaxSurcharge = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    WeekdaySurcharge = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    WeekendSurcharge = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    AdultFactor = table.Column<decimal>(type: "decimal(8,4)", precision: 8, scale: 4, nullable: false),
                    ChildFactor = table.Column<decimal>(type: "decimal(8,4)", precision: 8, scale: 4, nullable: false),
                    SeniorFactor = table.Column<decimal>(type: "decimal(8,4)", precision: 8, scale: 4, nullable: false),
                    StudentFactor = table.Column<decimal>(type: "decimal(8,4)", precision: 8, scale: 4, nullable: false),
                    EffectiveAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ChangedByEmployeeId = table.Column<long>(type: "bigint", nullable: true),
                    LockedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PricingVersions", x => x.Id);
                    table.CheckConstraint("CK_Pricing_Values", "`RegularSurcharge` >= 0 AND `VipSurcharge` >= 0 AND `TwoDSurcharge` >= 0 AND `ThreeDSurcharge` >= 0 AND `ImaxSurcharge` >= 0 AND `WeekdaySurcharge` >= 0 AND `WeekendSurcharge` >= 0 AND `AdultFactor` > 0 AND `ChildFactor` > 0 AND `SeniorFactor` > 0 AND `StudentFactor` > 0");
                    table.ForeignKey(
                        name: "FK_PricingVersions_EmployeeAccounts_ChangedByEmployeeId",
                        column: x => x.ChangedByEmployeeId,
                        principalTable: "EmployeeAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "SchedulingGuards",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SchedulingGuards", x => x.Id);
                    table.CheckConstraint("CK_SchedulingGuard_Singleton", "`Id` = 1");
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "UploadedImages",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    Path = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UploadedImages", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "MovieBasePriceVersions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    MovieId = table.Column<long>(type: "bigint", nullable: false),
                    Price = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    EffectiveAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ChangedByEmployeeId = table.Column<long>(type: "bigint", nullable: true),
                    LockedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MovieBasePriceVersions", x => x.Id);
                    table.CheckConstraint("CK_BasePrice_Positive", "`Price` >= 0");
                    table.ForeignKey(
                        name: "FK_MovieBasePriceVersions_EmployeeAccounts_ChangedByEmployeeId",
                        column: x => x.ChangedByEmployeeId,
                        principalTable: "EmployeeAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MovieBasePriceVersions_Movies_MovieId",
                        column: x => x.MovieId,
                        principalTable: "Movies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "MovieFormats",
                columns: table => new
                {
                    MovieId = table.Column<long>(type: "bigint", nullable: false),
                    FormatCode = table.Column<string>(type: "varchar(4)", maxLength: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MovieFormats", x => new { x.MovieId, x.FormatCode });
                    table.ForeignKey(
                        name: "FK_MovieFormats_Movies_MovieId",
                        column: x => x.MovieId,
                        principalTable: "Movies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MovieFormats_ScreeningFormats_FormatCode",
                        column: x => x.FormatCode,
                        principalTable: "ScreeningFormats",
                        principalColumn: "Code",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "MovieGenres",
                columns: table => new
                {
                    MovieId = table.Column<long>(type: "bigint", nullable: false),
                    GenreId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MovieGenres", x => new { x.MovieId, x.GenreId });
                    table.ForeignKey(
                        name: "FK_MovieGenres_Genres_GenreId",
                        column: x => x.GenreId,
                        principalTable: "Genres",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MovieGenres_Movies_MovieId",
                        column: x => x.MovieId,
                        principalTable: "Movies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Showtimes",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    MovieId = table.Column<long>(type: "bigint", nullable: false),
                    RoomId = table.Column<long>(type: "bigint", nullable: false),
                    FormatCode = table.Column<string>(type: "varchar(4)", maxLength: 4, nullable: false),
                    StartsAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    EndsAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    PricingVersionId = table.Column<long>(type: "bigint", nullable: true),
                    MovieBasePriceVersionId = table.Column<long>(type: "bigint", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Showtimes", x => x.Id);
                    table.CheckConstraint("CK_Showtime_End", "`EndsAtUtc` > `StartsAtUtc`");
                    table.ForeignKey(
                        name: "FK_Showtimes_MovieBasePriceVersions_MovieBasePriceVersionId",
                        column: x => x.MovieBasePriceVersionId,
                        principalTable: "MovieBasePriceVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Showtimes_Movies_MovieId",
                        column: x => x.MovieId,
                        principalTable: "Movies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Showtimes_PricingVersions_PricingVersionId",
                        column: x => x.PricingVersionId,
                        principalTable: "PricingVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Showtimes_Rooms_RoomId",
                        column: x => x.RoomId,
                        principalTable: "Rooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Showtimes_ScreeningFormats_FormatCode",
                        column: x => x.FormatCode,
                        principalTable: "ScreeningFormats",
                        principalColumn: "Code",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ShowtimeBlocks",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    ShowtimeId = table.Column<long>(type: "bigint", nullable: false),
                    IsSold = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShowtimeBlocks", x => x.Id);
                    table.CheckConstraint("CK_ShowtimeBlock_Expiry", "`IsSold` = 1 OR `ExpiresAtUtc` IS NOT NULL");
                    table.ForeignKey(
                        name: "FK_ShowtimeBlocks_Showtimes_ShowtimeId",
                        column: x => x.ShowtimeId,
                        principalTable: "Showtimes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.InsertData(
                table: "SchedulingGuards",
                column: "Id",
                value: 1);

            migrationBuilder.CreateIndex(
                name: "IX_Genres_Name",
                table: "Genres",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MovieBasePriceVersions_ChangedByEmployeeId",
                table: "MovieBasePriceVersions",
                column: "ChangedByEmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_MovieBasePriceVersions_MovieId_EffectiveAtUtc",
                table: "MovieBasePriceVersions",
                columns: new[] { "MovieId", "EffectiveAtUtc" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MovieFormats_FormatCode",
                table: "MovieFormats",
                column: "FormatCode");

            migrationBuilder.CreateIndex(
                name: "IX_MovieGenres_GenreId",
                table: "MovieGenres",
                column: "GenreId");

            migrationBuilder.CreateIndex(
                name: "IX_Movies_AgeRatingCode",
                table: "Movies",
                column: "AgeRatingCode");

            migrationBuilder.CreateIndex(
                name: "IX_PricingVersions_ChangedByEmployeeId",
                table: "PricingVersions",
                column: "ChangedByEmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_PricingVersions_EffectiveAtUtc",
                table: "PricingVersions",
                column: "EffectiveAtUtc",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShowtimeBlocks_ShowtimeId",
                table: "ShowtimeBlocks",
                column: "ShowtimeId");

            migrationBuilder.CreateIndex(
                name: "IX_Showtimes_FormatCode",
                table: "Showtimes",
                column: "FormatCode");

            migrationBuilder.CreateIndex(
                name: "IX_Showtimes_MovieBasePriceVersionId",
                table: "Showtimes",
                column: "MovieBasePriceVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_Showtimes_MovieId_StartsAtUtc",
                table: "Showtimes",
                columns: new[] { "MovieId", "StartsAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Showtimes_PricingVersionId",
                table: "Showtimes",
                column: "PricingVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_Showtimes_RoomId_StartsAtUtc",
                table: "Showtimes",
                columns: new[] { "RoomId", "StartsAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_UploadedImages_Path",
                table: "UploadedImages",
                column: "Path",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MovieFormats");

            migrationBuilder.DropTable(
                name: "MovieGenres");

            migrationBuilder.DropTable(
                name: "SchedulingGuards");

            migrationBuilder.DropTable(
                name: "ShowtimeBlocks");

            migrationBuilder.DropTable(
                name: "UploadedImages");

            migrationBuilder.DropTable(
                name: "Genres");

            migrationBuilder.DropTable(
                name: "Showtimes");

            migrationBuilder.DropTable(
                name: "MovieBasePriceVersions");

            migrationBuilder.DropTable(
                name: "PricingVersions");

            migrationBuilder.DropTable(
                name: "Movies");
        }
    }
}

