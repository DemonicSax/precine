using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace Precine.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M4PromotionsFoodHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "FoodTotal",
                table: "BookingSales",
                type: "decimal(14,2)",
                precision: 14,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "PromotionDiscountPercent",
                table: "BookingSales",
                type: "decimal(7,2)",
                precision: 7,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<long>(
                name: "PromotionId",
                table: "BookingSales",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PromotionName",
                table: "BookingSales",
                type: "varchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<decimal>(
                name: "TicketTotal",
                table: "BookingSales",
                type: "decimal(14,2)",
                precision: 14,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "FoodCategories",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    Name = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FoodCategories", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Promotions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    Name = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    DiscountPercent = table.Column<decimal>(type: "decimal(7,2)", precision: 7, scale: 2, nullable: false),
                    StartsOn = table.Column<DateTime>(type: "date", nullable: false),
                    EndsOn = table.Column<DateTime>(type: "date", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Promotions", x => x.Id);
                    table.CheckConstraint("CK_Promotion_Dates", "`EndsOn` >= `StartsOn`");
                    table.CheckConstraint("CK_Promotion_Percent", "`DiscountPercent` > 0 AND `DiscountPercent` <= 100");
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "FoodItems",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    CategoryId = table.Column<long>(type: "bigint", nullable: false),
                    Name = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: false),
                    ImagePath = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                    Price = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    IsHidden = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    IsDeleted = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FoodItems", x => x.Id);
                    table.CheckConstraint("CK_Food_Price", "`Price` > 0");
                    table.ForeignKey(
                        name: "FK_FoodItems_FoodCategories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "FoodCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PromotionMovies",
                columns: table => new
                {
                    PromotionId = table.Column<long>(type: "bigint", nullable: false),
                    MovieId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromotionMovies", x => new { x.PromotionId, x.MovieId });
                    table.ForeignKey(
                        name: "FK_PromotionMovies_Movies_MovieId",
                        column: x => x.MovieId,
                        principalTable: "Movies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PromotionMovies_Promotions_PromotionId",
                        column: x => x.PromotionId,
                        principalTable: "Promotions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "BookingCartItems",
                columns: table => new
                {
                    SessionId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ItemId = table.Column<long>(type: "bigint", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BookingCartItems", x => new { x.SessionId, x.ItemId });
                    table.CheckConstraint("CK_Cart_Quantity", "`Quantity` BETWEEN 1 AND 99");
                    table.ForeignKey(
                        name: "FK_BookingCartItems_BookingSessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "BookingSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BookingCartItems_FoodItems_ItemId",
                        column: x => x.ItemId,
                        principalTable: "FoodItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "SaleFoodItems",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    SaleId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ItemId = table.Column<long>(type: "bigint", nullable: false),
                    CategoryId = table.Column<long>(type: "bigint", nullable: false),
                    CategoryName = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    Name = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: false),
                    ImagePath = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SaleFoodItems", x => x.Id);
                    table.CheckConstraint("CK_SaleFood_Quantity", "`Quantity` BETWEEN 1 AND 99");
                    table.ForeignKey(
                        name: "FK_SaleFoodItems_BookingSales_SaleId",
                        column: x => x.SaleId,
                        principalTable: "BookingSales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaleFoodItems_FoodItems_ItemId",
                        column: x => x.ItemId,
                        principalTable: "FoodItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_BookingSales_CompletedAtUtc_Id",
                table: "BookingSales",
                columns: new[] { "CompletedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_BookingSales_OwnerKey_CompletedAtUtc_Id",
                table: "BookingSales",
                columns: new[] { "OwnerKey", "CompletedAtUtc", "Id" });

            migrationBuilder.Sql("UPDATE `BookingSales` SET `TicketTotal` = `Total`, `FoodTotal` = 0;");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Sale_Parts",
                table: "BookingSales",
                sql: "`TicketTotal` >= 0 AND `FoodTotal` >= 0 AND `Total` = `TicketTotal` + `FoodTotal`");

            migrationBuilder.CreateIndex(
                name: "IX_BookingCartItems_ItemId",
                table: "BookingCartItems",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_FoodItems_CategoryId",
                table: "FoodItems",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_PromotionMovies_MovieId",
                table: "PromotionMovies",
                column: "MovieId");

            migrationBuilder.CreateIndex(
                name: "IX_Promotions_StartsOn_EndsOn",
                table: "Promotions",
                columns: new[] { "StartsOn", "EndsOn" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleFoodItems_ItemId",
                table: "SaleFoodItems",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_SaleFoodItems_SaleId",
                table: "SaleFoodItems",
                column: "SaleId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BookingCartItems");

            migrationBuilder.DropTable(
                name: "PromotionMovies");

            migrationBuilder.DropTable(
                name: "SaleFoodItems");

            migrationBuilder.DropTable(
                name: "Promotions");

            migrationBuilder.DropTable(
                name: "FoodItems");

            migrationBuilder.DropTable(
                name: "FoodCategories");

            migrationBuilder.DropIndex(
                name: "IX_BookingSales_CompletedAtUtc_Id",
                table: "BookingSales");

            migrationBuilder.DropIndex(
                name: "IX_BookingSales_OwnerKey_CompletedAtUtc_Id",
                table: "BookingSales");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Sale_Parts",
                table: "BookingSales");

            migrationBuilder.DropColumn(
                name: "FoodTotal",
                table: "BookingSales");

            migrationBuilder.DropColumn(
                name: "PromotionDiscountPercent",
                table: "BookingSales");

            migrationBuilder.DropColumn(
                name: "PromotionId",
                table: "BookingSales");

            migrationBuilder.DropColumn(
                name: "PromotionName",
                table: "BookingSales");

            migrationBuilder.DropColumn(
                name: "TicketTotal",
                table: "BookingSales");
        }
    }
}

