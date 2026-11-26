using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Precine.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PrecineDbContext))]
[Migration("20261019143000_GlassReturnViewPermission")]
public sealed class GlassReturnViewPermission : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("INSERT IGNORE INTO RolePermissions (RoleId,PermissionKey) SELECT RoleId,'glass.returns.view' FROM RolePermissions WHERE PermissionKey='glass.view';");
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TEMPORARY TABLE `PrecineGlassViewRollbackGuard` (`Valid` int NOT NULL CHECK (`Valid`=1));
        INSERT INTO `PrecineGlassViewRollbackGuard` SELECT IF(EXISTS(SELECT RoleId FROM RolePermissions WHERE PermissionKey IN ('glass.view','glass.returns.view') GROUP BY RoleId HAVING COUNT(*)<>2),0,1);
        DROP TEMPORARY TABLE `PrecineGlassViewRollbackGuard`;
        DELETE FROM RolePermissions WHERE PermissionKey='glass.returns.view';
        """);
}
