using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Precine.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PrecineDbContext))]
[Migration("20261011090000_EmployeeRbac")]
public sealed class EmployeeRbac : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE `Roles` (
              `Id` bigint NOT NULL AUTO_INCREMENT,
              `Name` varchar(50) NOT NULL,
              `NameNormalized` varchar(50) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL,
              `IsSystem` tinyint(1) NOT NULL,
              `Revision` int NOT NULL,
              PRIMARY KEY (`Id`), UNIQUE KEY `IX_Roles_NameNormalized` (`NameNormalized`)
            ) CHARACTER SET utf8mb4;
            INSERT INTO `Roles` VALUES (1,'Admin','ADMIN',1,1),(2,'Manager','MANAGER',1,1),(3,'Staff','STAFF',1,1);
            CREATE TABLE `RolePermissions` (
              `RoleId` bigint NOT NULL,
              `PermissionKey` varchar(80) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL,
              PRIMARY KEY (`RoleId`,`PermissionKey`),
              CONSTRAINT `FK_RolePermissions_Roles_RoleId` FOREIGN KEY (`RoleId`) REFERENCES `Roles` (`Id`) ON DELETE CASCADE
            ) CHARACTER SET utf8mb4;
            INSERT INTO `RolePermissions` (`RoleId`,`PermissionKey`) VALUES
              (1,'dashboard.view'),(1,'movies.manage'),(1,'rooms.view'),(1,'rooms.manage'),(1,'showtimes.manage'),(1,'pricing.manage'),(1,'promotions.manage'),(1,'food.manage'),(1,'reports.view'),(1,'sales.view'),(1,'glass.view'),(1,'glass.adjust'),(1,'employees.manage'),(1,'roles.manage'),
              (2,'dashboard.view'),(2,'movies.manage'),(2,'rooms.view'),(2,'showtimes.manage'),(2,'pricing.manage'),(2,'promotions.manage'),(2,'food.manage'),(2,'reports.view'),(2,'sales.view'),(2,'glass.view'),(2,'glass.adjust'),
              (3,'dashboard.view'),(3,'rooms.view'),(3,'sales.view'),(3,'sales.print'),(3,'counter.sell'),(3,'glass.view'),(3,'glass.return');
            ALTER TABLE `EmployeeAccounts` ADD `RoleId` bigint NULL;
            UPDATE `EmployeeAccounts` e INNER JOIN `Roles` r ON r.`Name`=e.`Role` SET e.`RoleId`=r.`Id`;
            ALTER TABLE `EmployeeAccounts` MODIFY `RoleId` bigint NOT NULL;
            ALTER TABLE `EmployeeAccounts` ADD INDEX `IX_EmployeeAccounts_RoleId` (`RoleId`), ADD CONSTRAINT `FK_EmployeeAccounts_Roles_RoleId` FOREIGN KEY (`RoleId`) REFERENCES `Roles` (`Id`) ON DELETE RESTRICT;
            ALTER TABLE `EmployeeAccounts` DROP CHECK `CK_Employee_Role`, DROP COLUMN `Role`;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Refuse before any persistent DDL if a custom role cannot fit the legacy three-role schema.
        migrationBuilder.Sql("""
            CREATE TEMPORARY TABLE `PrecineRbacRollbackGuard` (`Valid` int NOT NULL CHECK (`Valid`=1));
            INSERT INTO `PrecineRbacRollbackGuard` SELECT IF(COUNT(*)=0,1,0) FROM `EmployeeAccounts` e JOIN `Roles` r ON r.`Id`=e.`RoleId` WHERE r.`Name` NOT IN ('Admin','Manager','Staff');
            DROP TEMPORARY TABLE `PrecineRbacRollbackGuard`;
            ALTER TABLE `EmployeeAccounts` ADD `Role` varchar(16) NULL;
            UPDATE `EmployeeAccounts` e JOIN `Roles` r ON r.`Id`=e.`RoleId` SET e.`Role`=r.`Name`;
            ALTER TABLE `EmployeeAccounts` MODIFY `Role` varchar(16) NOT NULL, ADD CONSTRAINT `CK_Employee_Role` CHECK (`Role` IN ('Admin','Manager','Staff'));
            ALTER TABLE `EmployeeAccounts` DROP FOREIGN KEY `FK_EmployeeAccounts_Roles_RoleId`, DROP INDEX `IX_EmployeeAccounts_RoleId`, DROP COLUMN `RoleId`;
            DROP TABLE `RolePermissions`;
            DROP TABLE `Roles`;
            """);
    }
}
