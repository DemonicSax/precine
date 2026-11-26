using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Precine.Infrastructure.Persistence;

internal sealed class MariaDbMigrationCompatibilityInterceptor : DbCommandInterceptor
{
    internal static readonly MariaDbMigrationCompatibilityInterceptor Instance = new();
    // shortcut: matches Oracle provider 10.0.9 SQL; recheck when upgrading the provider.
    private const string ProviderLockSql = "SELECT GET_LOCK('__EFMigrationsLock',-1);";
    private const string CompatibleLockSql = "SELECT GET_LOCK('__EFMigrationsLock',10);";
    private const string RbacDropCheckSql = "ALTER TABLE `EmployeeAccounts` DROP CHECK `CK_Employee_Role`, DROP COLUMN `Role`;";
    private const string RbacRoleMappingSql = "UPDATE `EmployeeAccounts` e INNER JOIN `Roles` r ON r.`Name`=e.`Role` SET e.`RoleId`=r.`Id`;";

    private static bool IsMigrationLock(DbCommand command, CommandEventData data, string sql)
        => data.CommandSource == CommandSource.Migrations && command.CommandText == sql
            && command.Connection?.ServerVersion.Contains("MariaDB", StringComparison.OrdinalIgnoreCase) == true;

    private static void Rewrite(DbCommand command, CommandEventData data)
    {
        // MariaDB rejects a negative timeout; leave MySQL and all other commands unchanged.
        if (IsMigrationLock(command, data, ProviderLockSql)) command.CommandText = CompatibleLockSql;
    }

    private static void RewriteRbacMigration(DbCommand command, CommandEventData data)
    {
        if (data.CommandSource == CommandSource.Migrations
            && command.Connection?.ServerVersion.Contains("MariaDB", StringComparison.OrdinalIgnoreCase) == true)
            // The migration seeds IDs 1/2/3; CASE compares using the legacy Role column's collation.
            command.CommandText = command.CommandText.Replace(RbacRoleMappingSql,
                "UPDATE `EmployeeAccounts` e INNER JOIN `Roles` r ON r.`Id`=CASE e.`Role` WHEN 'Admin' THEN 1 WHEN 'Manager' THEN 2 WHEN 'Staff' THEN 3 END SET e.`RoleId`=r.`Id`;", StringComparison.Ordinal)
                .Replace(RbacDropCheckSql,
                "ALTER TABLE `EmployeeAccounts` DROP CONSTRAINT `CK_Employee_Role`, DROP COLUMN `Role`;", StringComparison.Ordinal);
    }

    public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
    {
        RewriteRbacMigration(command, eventData);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        RewriteRbacMigration(command, eventData);
        return ValueTask.FromResult(result);
    }

    private static object? CheckGranted(DbCommand command, CommandExecutedEventData data, object? result)
    {
        if (!IsMigrationLock(command, data, CompatibleLockSql)) return result;
        // MariaDB reports Int32; the Oracle provider unboxes an Int64 after interception.
        if (result is 1 or 1L) return 1L;
        if (result is 0 or 0L)
            throw new TimeoutException("Timed out waiting for the EF migration lock.");
        throw new InvalidOperationException("MariaDB did not grant the EF migration lock.");
    }

    public override InterceptionResult<object> ScalarExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
    {
        Rewrite(command, eventData);
        return result;
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
    {
        Rewrite(command, eventData);
        return ValueTask.FromResult(result);
    }

    public override object? ScalarExecuted(DbCommand command, CommandExecutedEventData eventData, object? result)
    {
        return CheckGranted(command, eventData, result);
    }

    public override ValueTask<object?> ScalarExecutedAsync(DbCommand command, CommandExecutedEventData eventData, object? result, CancellationToken cancellationToken = default)
    {
        return ValueTask.FromResult(CheckGranted(command, eventData, result));
    }
}
