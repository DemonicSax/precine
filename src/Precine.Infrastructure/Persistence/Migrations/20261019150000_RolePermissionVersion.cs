using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Precine.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PrecineDbContext))]
[Migration("20261019150000_RolePermissionVersion")]
public sealed class RolePermissionVersion : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.AddColumn<int>(name: "PermissionVersion", table: "Roles", type: "int", nullable: false, defaultValue: 1);
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropColumn(name: "PermissionVersion", table: "Roles");
}
