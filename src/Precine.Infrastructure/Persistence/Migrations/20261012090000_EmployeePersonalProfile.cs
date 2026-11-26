using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Precine.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PrecineDbContext))]
[Migration("20261012090000_EmployeePersonalProfile")]
public sealed class EmployeePersonalProfile : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("FullName", "EmployeeAccounts", type: "varchar(200)", maxLength: 200, nullable: true);
        migrationBuilder.AddColumn<string>("Email", "EmployeeAccounts", type: "varchar(254)", maxLength: 254, nullable: true);
        migrationBuilder.AddColumn<string>("PhoneNumber", "EmployeeAccounts", type: "varchar(32)", maxLength: 32, nullable: true);
        migrationBuilder.AddColumn<DateOnly>("DateOfBirth", "EmployeeAccounts", type: "date", nullable: true);
        migrationBuilder.AddColumn<string>("Address", "EmployeeAccounts", type: "varchar(500)", maxLength: 500, nullable: true);
        migrationBuilder.AddColumn<int>("ProfileRevision", "EmployeeAccounts", type: "int", nullable: false, defaultValue: 1);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var column in new[] { "FullName", "Email", "PhoneNumber", "DateOfBirth", "Address", "ProfileRevision" })
            migrationBuilder.DropColumn(column, "EmployeeAccounts");
    }
}
