using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Precine.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PrecineDbContext))]
[Migration("20261019140000_GranularRolePermissions")]
public sealed class GranularRolePermissions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'movies.view' FROM `RolePermissions` WHERE `PermissionKey`='movies.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'movies.create' FROM `RolePermissions` WHERE `PermissionKey`='movies.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'movies.edit' FROM `RolePermissions` WHERE `PermissionKey`='movies.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'movies.delete' FROM `RolePermissions` WHERE `PermissionKey`='movies.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'genres.view' FROM `RolePermissions` WHERE `PermissionKey`='movies.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'genres.create' FROM `RolePermissions` WHERE `PermissionKey`='movies.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'genres.edit' FROM `RolePermissions` WHERE `PermissionKey`='movies.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'genres.delete' FROM `RolePermissions` WHERE `PermissionKey`='movies.manage';
            DELETE FROM `RolePermissions` WHERE `PermissionKey`='movies.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'showtimes.view' FROM `RolePermissions` WHERE `PermissionKey`='showtimes.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'showtimes.create' FROM `RolePermissions` WHERE `PermissionKey`='showtimes.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'showtimes.edit' FROM `RolePermissions` WHERE `PermissionKey`='showtimes.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'showtimes.delete' FROM `RolePermissions` WHERE `PermissionKey`='showtimes.manage';
            DELETE FROM `RolePermissions` WHERE `PermissionKey`='showtimes.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'rooms.create' FROM `RolePermissions` WHERE `PermissionKey`='rooms.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'rooms.edit' FROM `RolePermissions` WHERE `PermissionKey`='rooms.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'rooms.delete' FROM `RolePermissions` WHERE `PermissionKey`='rooms.manage';
            DELETE FROM `RolePermissions` WHERE `PermissionKey`='rooms.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'pricing.view' FROM `RolePermissions` WHERE `PermissionKey`='pricing.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'pricing.create' FROM `RolePermissions` WHERE `PermissionKey`='pricing.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'pricing.edit' FROM `RolePermissions` WHERE `PermissionKey`='pricing.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'pricing.delete' FROM `RolePermissions` WHERE `PermissionKey`='pricing.manage';
            DELETE FROM `RolePermissions` WHERE `PermissionKey`='pricing.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'promotions.view' FROM `RolePermissions` WHERE `PermissionKey`='promotions.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'promotions.create' FROM `RolePermissions` WHERE `PermissionKey`='promotions.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'promotions.edit' FROM `RolePermissions` WHERE `PermissionKey`='promotions.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'promotions.delete' FROM `RolePermissions` WHERE `PermissionKey`='promotions.manage';
            DELETE FROM `RolePermissions` WHERE `PermissionKey`='promotions.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'food.view' FROM `RolePermissions` WHERE `PermissionKey`='food.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'food.create' FROM `RolePermissions` WHERE `PermissionKey`='food.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'food.edit' FROM `RolePermissions` WHERE `PermissionKey`='food.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'food.delete' FROM `RolePermissions` WHERE `PermissionKey`='food.manage';
            DELETE FROM `RolePermissions` WHERE `PermissionKey`='food.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'employees.view' FROM `RolePermissions` WHERE `PermissionKey`='employees.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'employees.create' FROM `RolePermissions` WHERE `PermissionKey`='employees.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'employees.edit' FROM `RolePermissions` WHERE `PermissionKey`='employees.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'employees.reset' FROM `RolePermissions` WHERE `PermissionKey`='employees.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'employees.disable' FROM `RolePermissions` WHERE `PermissionKey`='employees.manage';
            DELETE FROM `RolePermissions` WHERE `PermissionKey`='employees.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'counter.view' FROM `RolePermissions` WHERE `PermissionKey`='counter.sell';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'glass.receive' FROM `RolePermissions` WHERE `PermissionKey`='glass.adjust';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `RoleId`,'permissions.manage' FROM `RolePermissions` WHERE `PermissionKey`='roles.manage';
            INSERT IGNORE INTO `RolePermissions` (`RoleId`,`PermissionKey`) SELECT `Id`,'permissions.manage' FROM `Roles` WHERE `Id`=1 AND `IsSystem`=1;
            """);
    }
    // Refuse partial grants before mutation: collapsing a view-only role must never grant writes.
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
            CREATE TEMPORARY TABLE `PrecineGranularRollbackGuard` (`Valid` int NOT NULL CHECK (`Valid`=1));
            INSERT INTO `PrecineGranularRollbackGuard` SELECT IF(EXISTS(SELECT RoleId FROM RolePermissions WHERE PermissionKey IN ('movies.view','movies.create','movies.edit','movies.delete','genres.view','genres.create','genres.edit','genres.delete') GROUP BY RoleId HAVING COUNT(*) <> 8),0,1);
            INSERT INTO `PrecineGranularRollbackGuard` SELECT IF(EXISTS(SELECT RoleId FROM RolePermissions WHERE PermissionKey IN ('showtimes.view','showtimes.create','showtimes.edit','showtimes.delete') GROUP BY RoleId HAVING COUNT(*) <> 4),0,1);
            INSERT INTO `PrecineGranularRollbackGuard` SELECT IF(EXISTS(SELECT RoleId FROM RolePermissions WHERE PermissionKey IN ('rooms.create','rooms.edit','rooms.delete') GROUP BY RoleId HAVING COUNT(*) <> 3),0,1);
            INSERT INTO `PrecineGranularRollbackGuard` SELECT IF(EXISTS(SELECT RoleId FROM RolePermissions WHERE PermissionKey IN ('pricing.view','pricing.create','pricing.edit','pricing.delete') GROUP BY RoleId HAVING COUNT(*) <> 4),0,1);
            INSERT INTO `PrecineGranularRollbackGuard` SELECT IF(EXISTS(SELECT RoleId FROM RolePermissions WHERE PermissionKey IN ('promotions.view','promotions.create','promotions.edit','promotions.delete') GROUP BY RoleId HAVING COUNT(*) <> 4),0,1);
            INSERT INTO `PrecineGranularRollbackGuard` SELECT IF(EXISTS(SELECT RoleId FROM RolePermissions WHERE PermissionKey IN ('food.view','food.create','food.edit','food.delete') GROUP BY RoleId HAVING COUNT(*) <> 4),0,1);
            INSERT INTO `PrecineGranularRollbackGuard` SELECT IF(EXISTS(SELECT RoleId FROM RolePermissions WHERE PermissionKey IN ('employees.view','employees.create','employees.edit','employees.reset','employees.disable') GROUP BY RoleId HAVING COUNT(*) <> 5),0,1);
            INSERT INTO `PrecineGranularRollbackGuard` SELECT IF(EXISTS(SELECT RoleId FROM RolePermissions WHERE PermissionKey IN ('counter.view','counter.sell') GROUP BY RoleId HAVING COUNT(*) <> 2),0,1);
            INSERT INTO `PrecineGranularRollbackGuard` SELECT IF(EXISTS(SELECT RoleId FROM RolePermissions WHERE PermissionKey IN ('glass.receive','glass.adjust') GROUP BY RoleId HAVING COUNT(*) <> 2),0,1);
            INSERT INTO `PrecineGranularRollbackGuard` SELECT IF(EXISTS(SELECT RoleId FROM RolePermissions WHERE PermissionKey IN ('roles.manage','permissions.manage') GROUP BY RoleId HAVING COUNT(*) <> 2),0,1);
            DROP TEMPORARY TABLE `PrecineGranularRollbackGuard`;
            INSERT IGNORE INTO RolePermissions (RoleId,PermissionKey) SELECT RoleId,'movies.manage' FROM RolePermissions WHERE PermissionKey IN ('movies.view','movies.create','movies.edit','movies.delete','genres.view','genres.create','genres.edit','genres.delete') GROUP BY RoleId HAVING COUNT(*)=8;
            DELETE FROM RolePermissions WHERE PermissionKey IN ('movies.view','movies.create','movies.edit','movies.delete','genres.view','genres.create','genres.edit','genres.delete');
            INSERT IGNORE INTO RolePermissions (RoleId,PermissionKey) SELECT RoleId,'showtimes.manage' FROM RolePermissions WHERE PermissionKey IN ('showtimes.view','showtimes.create','showtimes.edit','showtimes.delete') GROUP BY RoleId HAVING COUNT(*)=4;
            DELETE FROM RolePermissions WHERE PermissionKey IN ('showtimes.view','showtimes.create','showtimes.edit','showtimes.delete');
            INSERT IGNORE INTO RolePermissions (RoleId,PermissionKey) SELECT RoleId,'rooms.manage' FROM RolePermissions WHERE PermissionKey IN ('rooms.create','rooms.edit','rooms.delete') GROUP BY RoleId HAVING COUNT(*)=3;
            DELETE FROM RolePermissions WHERE PermissionKey IN ('rooms.create','rooms.edit','rooms.delete');
            INSERT IGNORE INTO RolePermissions (RoleId,PermissionKey) SELECT RoleId,'pricing.manage' FROM RolePermissions WHERE PermissionKey IN ('pricing.view','pricing.create','pricing.edit','pricing.delete') GROUP BY RoleId HAVING COUNT(*)=4;
            DELETE FROM RolePermissions WHERE PermissionKey IN ('pricing.view','pricing.create','pricing.edit','pricing.delete');
            INSERT IGNORE INTO RolePermissions (RoleId,PermissionKey) SELECT RoleId,'promotions.manage' FROM RolePermissions WHERE PermissionKey IN ('promotions.view','promotions.create','promotions.edit','promotions.delete') GROUP BY RoleId HAVING COUNT(*)=4;
            DELETE FROM RolePermissions WHERE PermissionKey IN ('promotions.view','promotions.create','promotions.edit','promotions.delete');
            INSERT IGNORE INTO RolePermissions (RoleId,PermissionKey) SELECT RoleId,'food.manage' FROM RolePermissions WHERE PermissionKey IN ('food.view','food.create','food.edit','food.delete') GROUP BY RoleId HAVING COUNT(*)=4;
            DELETE FROM RolePermissions WHERE PermissionKey IN ('food.view','food.create','food.edit','food.delete');
            INSERT IGNORE INTO RolePermissions (RoleId,PermissionKey) SELECT RoleId,'employees.manage' FROM RolePermissions WHERE PermissionKey IN ('employees.view','employees.create','employees.edit','employees.reset','employees.disable') GROUP BY RoleId HAVING COUNT(*)=5;
            DELETE FROM RolePermissions WHERE PermissionKey IN ('employees.view','employees.create','employees.edit','employees.reset','employees.disable');
            DELETE FROM RolePermissions WHERE PermissionKey IN ('counter.view');
            DELETE FROM RolePermissions WHERE PermissionKey IN ('glass.receive');
            DELETE FROM RolePermissions WHERE PermissionKey IN ('permissions.manage');
            """);
}
