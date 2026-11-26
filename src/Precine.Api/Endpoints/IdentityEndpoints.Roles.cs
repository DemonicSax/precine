using Microsoft.EntityFrameworkCore;
using Precine.Api.Booking;
using Precine.Core.Entities;
using Precine.Core.Security;
using Precine.Infrastructure.Persistence;

namespace Precine.Api.Endpoints;

public static partial class IdentityEndpoints
{
    private static void MapRoles(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/permissions", () => Results.Ok(PermissionCatalog.All)).RequireAuthorization("permissions.manage");
        app.MapGet("/api/v1/roles/options", async (PrecineDbContext db, CancellationToken ct) => Results.Ok(await db.Roles.AsNoTracking().OrderBy(x => x.Id)
            .Select(x => new RoleRow(x.Id, x.Name, x.IsSystem, x.Revision, Array.Empty<string>(), 0)).ToListAsync(ct))).RequireAuthorization("EmployeeRoleOptions");
        var roles = app.MapGroup("/api/v1/roles").RequireAuthorization("roles.manage");
        roles.MapGet("", async (PrecineDbContext db, CancellationToken ct) => Results.Ok(await RoleRows(db).ToListAsync(ct)));
        roles.MapGet("/{id:long}", async (long id, PrecineDbContext db, CancellationToken ct) =>
        {
            var role = await RoleRows(db, id).SingleOrDefaultAsync(ct);
            return role is null ? Error(404, "ROLE_NOT_FOUND", "Vai trò không tồn tại.") : Results.Ok(role);
        });
        roles.MapPost("", CreateRole);
        roles.MapPut("/{id:long}", UpdateRole);
        roles.MapDelete("/{id:long}", DeleteRole);
    }

    private static IQueryable<RoleRow> RoleRows(PrecineDbContext db, long? id = null) => db.Roles.AsNoTracking().Where(x => id == null || x.Id == id).OrderBy(x => x.Id).Select(x => new RoleRow(
        x.Id, x.Name, x.IsSystem, x.Revision, x.Permissions.Select(p => p.PermissionKey).ToArray(), db.EmployeeAccounts.Count(e => e.RoleId == x.Id)));

    // One existing row serializes role assignment/deletion and the last-active-Admin guard.
    private static Task LockRoleAdministration(PrecineDbContext db, CancellationToken ct) =>
        db.Roles.FromSqlRaw("SELECT * FROM Roles WHERE Id = 1 FOR UPDATE").IgnoreAutoIncludes().ToListAsync(ct);

    public static string? EmployeeChangeError(bool self, long oldRoleId, long newRoleId, bool wasActive, bool active, int activeAdmins)
    {
        if (self && oldRoleId != newRoleId) return "SELF_ROLE_CHANGE";
        if (self && !active) return "SELF_DISABLE";
        if (oldRoleId == PermissionCatalog.AdminRoleId && wasActive && (!active || newRoleId != oldRoleId) && activeAdmins <= 1) return "LAST_ADMIN";
        return null;
    }

    public static string? RoleInputError(Role? existing, string? name, string[]? permissions)
    {
        if (name is not null && (!ValidIdentity(name, 50) || name.Trim().Length < 2)) return "VALIDATION_ERROR";
        if (existing is null && name is null) return "VALIDATION_ERROR";
        if (existing is { IsSystem: true } && name is not null && name.Trim() != existing.Name) return "ROLE_SYSTEM_LOCKED";
        if (permissions is not null)
        {
            if (permissions.Length > PermissionCatalog.All.Count || permissions.Any(key => !PermissionCatalog.All.Any(p => p.Key == key)) || permissions.Distinct(StringComparer.Ordinal).Count() != permissions.Length) return "VALIDATION_ERROR";
            var admin = existing is { Id: PermissionCatalog.AdminRoleId, IsSystem: true };
            if (PermissionCatalog.All.Where(p => p.AdminOnly).Any(p => admin ? !permissions.Contains(p.Key) : permissions.Contains(p.Key))) return "PERMISSION_ADMIN_ONLY";
        }
        return null;
    }

    private static IResult RoleError(string code) => Error(400, code, code switch
    {
        "ROLE_SYSTEM_LOCKED" => "Không được đổi tên vai trò hệ thống.",
        "PERMISSION_ADMIN_ONLY" => "Hai quyền quản trị bắt buộc thuộc riêng vai trò hệ thống Admin.",
        _ => "Tên vai trò phải có 2–50 ký tự; danh sách quyền phải hợp lệ và không trùng."
    });

    private static async Task<IResult> CreateRole(CreateRoleRequest input, PrecineDbContext db, CancellationToken ct)
    {
        var error = RoleInputError(null, input.Name, input.Permissions ?? []);
        if (error is not null) return RoleError(error);
        var role = new Role { Name = input.Name!.Trim(), NameNormalized = Normalize(input.Name), Permissions = (input.Permissions ?? []).Select(key => new RolePermission { PermissionKey = key }).ToList() };
        db.Roles.Add(role);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (Duplicate(ex)) { return Error(409, "ROLE_NAME_TAKEN", "Tên vai trò đã được sử dụng."); }
        return Results.Created($"/api/v1/roles/{role.Id}", new RoleRow(role.Id, role.Name, false, role.Revision, role.Permissions.Select(p => p.PermissionKey).ToArray(), 0));
    }

    private static async Task<IResult> UpdateRole(long id, UpdateRoleRequest input, HttpRequest request, PrecineDbContext db, EmployeeConnections connections, CancellationToken ct)
    {
        if (!TryRevision(request, out var revision)) return Error(400, "REVISION_REQUIRED", "Cung cấp If-Match dạng số.");
        if (input.Name is null && input.Permissions is null) return RoleError("VALIDATION_ERROR");
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockRoleAdministration(db, ct);
        var role = await db.Roles.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (role is null) return Error(404, "ROLE_NOT_FOUND", "Vai trò không tồn tại.");
        if (role.Revision != revision) return Error(409, "REVISION_CONFLICT", "Vai trò đã thay đổi; hãy tải lại.");
        var error = RoleInputError(role, input.Name, input.Permissions);
        if (error is not null) return RoleError(error);
        var name = input.Name?.Trim() ?? role.Name;
        var keys = input.Permissions ?? role.Permissions.Select(p => p.PermissionKey).ToArray();
        var permissionsChanged = !keys.Order().SequenceEqual(role.Permissions.Select(p => p.PermissionKey).Order());
        var nameChanged = name != role.Name;
        if (!nameChanged && !permissionsChanged) return Results.NoContent();
        var affected = await db.EmployeeAccounts.Where(x => x.RoleId == id).Select(x => x.Id).ToArrayAsync(ct);
        role.Name = name; role.NameNormalized = Normalize(name); role.Revision++;
        if (permissionsChanged) role.PermissionVersion++;
        var wanted = keys.ToHashSet(StringComparer.Ordinal);
        db.RolePermissions.RemoveRange(role.Permissions.Where(p => !wanted.Contains(p.PermissionKey)).ToArray());
        foreach (var key in wanted.Except(role.Permissions.Select(p => p.PermissionKey))) role.Permissions.Add(new RolePermission { RoleId = id, PermissionKey = key });
        try
        {
            await db.SaveChangesAsync(ct);
            if (nameChanged && !permissionsChanged) await db.EmployeeAccounts.Where(x => x.RoleId == id).ExecuteUpdateAsync(set => set.SetProperty(x => x.SecurityVersion, x => x.SecurityVersion + 1), ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException) { return Error(409, "REVISION_CONFLICT", "Vai trò đã thay đổi; hãy tải lại."); }
        catch (DbUpdateException ex) when (Duplicate(ex)) { return Error(409, "ROLE_NAME_TAKEN", "Tên vai trò đã được sử dụng."); }
        connections.Revoke(affected);
        return Results.NoContent();
    }

    private static async Task<IResult> DeleteRole(long id, HttpRequest request, PrecineDbContext db, CancellationToken ct)
    {
        if (!TryRevision(request, out var revision)) return Error(400, "REVISION_REQUIRED", "Cung cấp If-Match dạng số.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockRoleAdministration(db, ct);
        var role = await db.Roles.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (role is null) return Error(404, "ROLE_NOT_FOUND", "Vai trò không tồn tại.");
        if (role.IsSystem) return Error(409, "ROLE_SYSTEM_LOCKED", "Không được xóa vai trò hệ thống.");
        if (role.Revision != revision) return Error(409, "REVISION_CONFLICT", "Vai trò đã thay đổi; hãy tải lại.");
        if (await db.EmployeeAccounts.AnyAsync(x => x.RoleId == id, ct)) return Error(409, "ROLE_IN_USE", "Vai trò vẫn đang được nhân viên sử dụng.");
        db.Roles.Remove(role);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.NoContent();
    }

    public static async Task RemoveObsoletePermissions(PrecineDbContext db, CancellationToken ct)
    {
        var keys = PermissionCatalog.All.Select(p => p.Key).ToArray();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockRoleAdministration(db, ct);
        var roles = await db.RolePermissions.Where(p => !keys.Contains(p.PermissionKey)).Select(p => p.RoleId).Distinct().ToArrayAsync(ct);
        if (roles.Length > 0)
        {
            await db.RolePermissions.Where(p => !keys.Contains(p.PermissionKey)).ExecuteDeleteAsync(ct);
            await db.Roles.Where(x => roles.Contains(x.Id)).ExecuteUpdateAsync(set => set.SetProperty(x => x.Revision, x => x.Revision + 1), ct);
            await db.EmployeeAccounts.Where(x => roles.Contains(x.RoleId)).ExecuteUpdateAsync(set => set.SetProperty(x => x.SecurityVersion, x => x.SecurityVersion + 1), ct);
        }
        await transaction.CommitAsync(ct);
    }
}

public sealed record CreateRoleRequest(string? Name, string[]? Permissions);
public sealed record UpdateRoleRequest(string? Name = null, string[]? Permissions = null);
public sealed record RoleRow(long Id, string Name, bool IsSystem, int Revision, string[] Permissions, int EmployeeCount);
