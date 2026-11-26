using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Precine.Api.Auth;
using Precine.Core.Entities;
using Precine.Infrastructure.Persistence;

namespace Precine.Api.Endpoints;

public static partial class IdentityEndpoints
{
    public static IEndpointRouteBuilder MapPrecineIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        MapRoles(app);
        var auth = app.MapGroup("/api/v1/auth");
        auth.MapPost("/employees/login", EmployeeLogin).RequireRateLimiting("auth");
        auth.MapPost("/customers/login", CustomerLogin).RequireRateLimiting("auth");
        auth.MapPost("/customers/register", Register).RequireRateLimiting("auth");
        auth.MapPost("/employees/change-password", ChangeEmployeePassword).RequireAuthorization("EmployeeOwnPassword");
        auth.MapPost("/customers/change-password", ChangeCustomerPassword).RequireAuthorization("Customer");
        auth.MapPost("/customers/password-reset-challenges", ResetChallenge).RequireRateLimiting("auth");
        auth.MapPost("/customers/reset-password", ResetCustomerPassword).RequireRateLimiting("auth");
        auth.MapPost("/logout", Logout).RequireAuthorization("IdentityOwn");
        auth.MapGet("/employees/me", async (ClaimsPrincipal user, PrecineDbContext db, CancellationToken ct) =>
            Results.Ok(await db.EmployeeAccounts.Where(x => x.Id == AccountId(user)).Select(x => new { x.Id, x.Username, role = x.Role.Name, x.RoleId, roleName = x.Role.Name, permissions = x.Role.Permissions.Select(p => p.PermissionKey).ToArray(), x.MustChangePassword, x.FullName, x.Email, x.PhoneNumber, x.DateOfBirth, x.Address, x.ProfileRevision }).SingleAsync(ct))).RequireAuthorization("Employee");
        auth.MapPut("/employees/me", UpdateOwnEmployeeProfile).RequireAuthorization("Employee");
        auth.MapGet("/customers/me", async (ClaimsPrincipal user, PrecineDbContext db, CancellationToken ct) =>
            Results.Ok(await db.CustomerAccounts.Where(x => x.Id == AccountId(user)).Select(x => new { x.Id, x.Email, x.FullName }).SingleAsync(ct))).RequireAuthorization("Customer");
        var employees = app.MapGroup("/api/v1/employees");
        employees.MapGet("", async (PrecineDbContext db, CancellationToken ct, int page = 1, int pageSize = 20) =>
        {
            if (page < 1 || pageSize < 1 || pageSize > 100 || page > 100000) return Error(400, "VALIDATION_ERROR", "Invalid pagination.");
            return Results.Ok(new { total = await db.EmployeeAccounts.CountAsync(ct), page, pageSize,
                items = await db.EmployeeAccounts.OrderBy(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize).Select(x => new { x.Id, x.Username, role = x.Role.Name, x.RoleId, roleName = x.Role.Name, x.IsActive, x.MustChangePassword, revision = x.SecurityVersion, x.FullName, x.Email, x.PhoneNumber, x.DateOfBirth, x.Address, x.ProfileRevision }).ToListAsync(ct) });
        }).RequireAuthorization("employees.view");
        employees.MapPost("", CreateEmployee).RequireAuthorization("employees.create");
        employees.MapPatch("/{id:long}", UpdateEmployee).RequireAuthorization("EmployeeEdit");
        employees.MapPost("/{id:long}/reset-password", ResetEmployeePassword).RequireAuthorization("employees.reset");
        app.MapGet("/api/v1/reference-data", async (PrecineDbContext db, CancellationToken ct) => Results.Ok(new {
            screeningFormats = await db.ScreeningFormats.AsNoTracking().ToListAsync(ct), ageRatings = await db.AgeRatings.AsNoTracking().ToListAsync(ct),
            customerTypes = await db.CustomerTypes.AsNoTracking().ToListAsync(ct), seatTiers = new[] { "Regular", "VIP" }
        }));

        return app;
    }

    private static async Task<IResult> EmployeeLogin(EmployeeLoginRequest input, PrecineDbContext db, IPasswordHasher<EmployeeAccount> hasher, IdentityTokenService tokens, TimeProvider clock, CancellationToken ct)
    {
        if (!ValidIdentity(input.Username, 100) || !ValidPasswordInput(input.Password)) return Error(400, "VALIDATION_ERROR", "Username and password are required.");
        var normalized = Normalize(input.Username);
        var account = await db.EmployeeAccounts.SingleOrDefaultAsync(x => x.UsernameNormalized == normalized, ct);
        if (account is null || !account.IsActive || hasher.VerifyHashedPassword(account, account.PasswordHash, input.Password!) == PasswordVerificationResult.Failed)
            return Error(401, "INVALID_CREDENTIALS", "Invalid credentials.");
        return Results.Ok(tokens.Issue(account.Id, account.SecurityVersion, account.Role.Name, account.MustChangePassword, true, clock, account.Role.PermissionVersion));
    }
    private static async Task<IResult> CustomerLogin(CustomerLoginRequest input, PrecineDbContext db, IPasswordHasher<CustomerAccount> hasher, IdentityTokenService tokens, TimeProvider clock, CancellationToken ct)
    {
        if (!ValidEmail(input.Email) || !ValidPasswordInput(input.Password)) return Error(400, "VALIDATION_ERROR", "Email and password are required.");
        var normalized = Normalize(input.Email);
        var account = await db.CustomerAccounts.SingleOrDefaultAsync(x => x.EmailNormalized == normalized, ct);
        if (account is null || hasher.VerifyHashedPassword(account, account.PasswordHash, input.Password!) == PasswordVerificationResult.Failed)
            return Error(401, "INVALID_CREDENTIALS", "Invalid credentials.");
        return Results.Ok(tokens.Issue(account.Id, account.SecurityVersion, "Customer", false, false, clock));
    }
    private static async Task<IResult> Register(RegisterRequest input, PrecineDbContext db, IPasswordHasher<CustomerAccount> hasher, CancellationToken ct)
    {
        if (!ValidEmail(input.Email) || !ValidText(input.FullName, 200) || !ValidNewPassword(input.Password)) return Error(400, "VALIDATION_ERROR", "Valid email, full name and password of 8–128 characters are required.");
        var account = new CustomerAccount { Email = input.Email!.Trim(), EmailNormalized = Normalize(input.Email), FullName = input.FullName!.Trim(), SecurityVersion = 1 };
        account.PasswordHash = hasher.HashPassword(account, input.Password!);
        db.CustomerAccounts.Add(account);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (Duplicate(ex)) { return Error(409, "EMAIL_EXISTS", "Email is already registered."); }
        return Results.Created($"/api/v1/auth/customers/me", new { account.Id, account.Email, account.FullName });
    }
    private static async Task<IResult> ChangeEmployeePassword(ChangePasswordRequest input, ClaimsPrincipal user, PrecineDbContext db, IPasswordHasher<EmployeeAccount> hasher, CancellationToken ct)
    {
        if (!ValidNewPassword(input.NewPassword) || !ValidPasswordInput(input.OldPassword) || input.NewPassword == input.OldPassword) return Error(400, "VALIDATION_ERROR", "Provide a different new password of 8–128 characters.");
        var id = AccountId(user); var version = Version(user);
        var account = await db.EmployeeAccounts.SingleAsync(x => x.Id == id, ct);
        if (hasher.VerifyHashedPassword(account, account.PasswordHash, input.OldPassword!) == PasswordVerificationResult.Failed) return Error(400, "OLD_PASSWORD_INVALID", "Current password is incorrect.");
        var hash = hasher.HashPassword(account, input.NewPassword!);
        var changed = await db.EmployeeAccounts.Where(x => x.Id == id && x.SecurityVersion == version && x.IsActive).ExecuteUpdateAsync(set => set.SetProperty(x => x.PasswordHash, hash).SetProperty(x => x.MustChangePassword, false).SetProperty(x => x.SecurityVersion, x => x.SecurityVersion + 1), ct);
        return changed == 1 ? Results.NoContent() : Error(409, "IDENTITY_CHANGED", "Account changed; sign in again.");
    }
    private static async Task<IResult> ChangeCustomerPassword(ChangePasswordRequest input, ClaimsPrincipal user, PrecineDbContext db, IPasswordHasher<CustomerAccount> hasher, CancellationToken ct)
    {
        if (!ValidNewPassword(input.NewPassword) || !ValidPasswordInput(input.OldPassword) || input.NewPassword == input.OldPassword) return Error(400, "VALIDATION_ERROR", "Provide a different new password of 8–128 characters.");
        var id = AccountId(user); var version = Version(user);
        var account = await db.CustomerAccounts.SingleAsync(x => x.Id == id, ct);
        if (hasher.VerifyHashedPassword(account, account.PasswordHash, input.OldPassword!) == PasswordVerificationResult.Failed) return Error(400, "OLD_PASSWORD_INVALID", "Current password is incorrect.");
        var hash = hasher.HashPassword(account, input.NewPassword!);
        var changed = await db.CustomerAccounts.Where(x => x.Id == id && x.SecurityVersion == version).ExecuteUpdateAsync(set => set.SetProperty(x => x.PasswordHash, hash).SetProperty(x => x.SecurityVersion, x => x.SecurityVersion + 1), ct);
        return changed == 1 ? Results.NoContent() : Error(409, "IDENTITY_CHANGED", "Account changed; sign in again.");
    }
    private static async Task<IResult> ResetChallenge(ResetChallengeRequest input, PrecineDbContext db, IConfiguration config, TimeProvider clock, CancellationToken ct)
    {
        if (!config.GetValue<bool>("DemoMode")) return Error(404, "DEMO_DISABLED", "Demo password recovery is disabled.");
        if (!ValidEmail(input.Email)) return Error(400, "VALIDATION_ERROR", "Valid email is required.");
        var normalized = Normalize(input.Email);
        var account = await db.CustomerAccounts.SingleOrDefaultAsync(x => x.EmailNormalized == normalized, ct);
        var code = RandomNumberGenerator.GetInt32(1000000).ToString("D6");
        var id = Guid.NewGuid(); var expires = clock.GetUtcNow().UtcDateTime.AddMinutes(5);
        // Same response shape for absent accounts; only a real account gets a persisted challenge.
        if (account is not null)
        {
            db.PasswordResetChallenges.Add(new PasswordResetChallenge { Id = id, CustomerId = account.Id, CodeHash = CodeHash(id, code), CreatedAtUtc = clock.GetUtcNow().UtcDateTime, ExpiresAtUtc = expires });
            await db.SaveChangesAsync(ct);
        }
        return Results.Ok(new { challengeId = id, demoCode = code, expiresAtUtc = expires });
    }
    private static async Task<IResult> ResetCustomerPassword(ResetPasswordRequest input, PrecineDbContext db, IPasswordHasher<CustomerAccount> hasher, IConfiguration config, TimeProvider clock, CancellationToken ct)
    {
        if (!config.GetValue<bool>("DemoMode")) return Error(404, "DEMO_DISABLED", "Demo password recovery is disabled.");
        if (!ValidNewPassword(input.NewPassword) || input.Code is null || input.Code.Length != 6 || input.Code.Any(c => c < '0' || c > '9')) return Error(400, "VALIDATION_ERROR", "A six digit code and password of 8–128 characters are required.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Lock customer before consuming challenge: competing resets serialize, time is read after waiting.
        var challenge = await db.PasswordResetChallenges.AsNoTracking().SingleOrDefaultAsync(x => x.Id == input.ChallengeId, ct);
        if (challenge is null) return Error(400, "RESET_INVALID", "Reset challenge is invalid or expired.");
        var lockedAccounts = await db.CustomerAccounts.FromSqlInterpolated($"SELECT * FROM CustomerAccounts WHERE Id = {challenge.CustomerId} FOR UPDATE").ToListAsync(ct);
        var account = lockedAccounts.Single();
        var now = clock.GetUtcNow().UtcDateTime;
        var hash = CodeHash(input.ChallengeId, input.Code);
        var consumed = await db.PasswordResetChallenges.Where(x => x.Id == input.ChallengeId && x.CodeHash == hash && x.ConsumedAtUtc == null && x.ExpiresAtUtc > now)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.ConsumedAtUtc, now), ct);
        if (consumed != 1) return Error(400, "RESET_INVALID", "Reset challenge is invalid or expired.");
        account.PasswordHash = hasher.HashPassword(account, input.NewPassword!); account.SecurityVersion++;
        await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        return Results.NoContent();
    }
    private static async Task<IResult> Logout(ClaimsPrincipal user, PrecineDbContext db, CancellationToken ct)
    {
        var id = AccountId(user); var version = Version(user);
        if (user.FindFirstValue("sub")!.StartsWith("employee:", StringComparison.Ordinal))
            await db.EmployeeAccounts.Where(x => x.Id == id && x.SecurityVersion == version).ExecuteUpdateAsync(set => set.SetProperty(x => x.SecurityVersion, x => x.SecurityVersion + 1), ct);
        else await db.CustomerAccounts.Where(x => x.Id == id && x.SecurityVersion == version).ExecuteUpdateAsync(set => set.SetProperty(x => x.SecurityVersion, x => x.SecurityVersion + 1), ct);
        return Results.NoContent();
    }
    private static async Task<IResult> CreateEmployee(CreateEmployeeRequest input, HttpContext context, PrecineDbContext db, IPasswordHasher<EmployeeAccount> hasher, TimeProvider clock, CancellationToken ct)
    {
        if (!ValidIdentity(input.Username, 100) || input.Username!.Any(char.IsWhiteSpace)) return Error(400, "VALIDATION_ERROR", "Tên đăng nhập không hợp lệ.");
        var profile = new EmployeePersonalProfile(input.FullName, input.Email, input.PhoneNumber, input.DateOfBirth, input.Address).Trimmed();
        if (ProfileError(profile, clock, true) is { } error) return Error(400, "VALIDATION_ERROR", error);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockRoleAdministration(db, ct);
        var role = await db.Roles.SingleOrDefaultAsync(x => input.RoleId != null ? x.Id == input.RoleId : x.Name == input.Role, ct);
        if (role is null) return Error(404, "ROLE_NOT_FOUND", "Vai trò không tồn tại.");
        if (role.Id == Precine.Core.Security.PermissionCatalog.AdminRoleId && !EmployeeAuthorization.HasPermission(context, "roles.manage"))
            return Error(403, "FORBIDDEN", "Chỉ Admin được gán vai trò Admin.");
        var account = new EmployeeAccount { Username = input.Username!.Trim(), UsernameNormalized = Normalize(input.Username), RoleId = role.Id, Role = role, IsActive = true, MustChangePassword = true, SecurityVersion = 1 };
        account.FullName = profile.FullName; account.Email = profile.Email; account.PhoneNumber = profile.PhoneNumber;
        account.DateOfBirth = profile.DateOfBirth; account.Address = profile.Address;
        account.PasswordHash = hasher.HashPassword(account, "Cine@123456"); db.EmployeeAccounts.Add(account);
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateException ex) when (Duplicate(ex)) { return Error(409, "USERNAME_EXISTS", "Username is already used."); }
        await transaction.CommitAsync(ct);
        return Results.Created($"/api/v1/employees/{account.Id}", new { account.Id, account.Username, role = account.Role.Name, account.RoleId, roleName = account.Role.Name, account.IsActive, account.MustChangePassword, revision = account.SecurityVersion, account.FullName, account.Email, account.PhoneNumber, account.DateOfBirth, account.Address, account.ProfileRevision });
    }
    private static async Task<IResult> UpdateEmployee(long id, UpdateEmployeeRequest input, HttpRequest request, PrecineDbContext db, Precine.Api.Booking.EmployeeConnections connections, TimeProvider clock, CancellationToken ct)
    {
        if (input.IsActive is not null && !EmployeeAuthorization.HasPermission(request.HttpContext, "employees.disable")
            || (input.Role is not null || input.RoleId is not null || input.Profile is not null) && !EmployeeAuthorization.HasPermission(request.HttpContext, "employees.edit"))
            return Error(403, "FORBIDDEN", "Bạn không có quyền thực hiện thao tác này.");
        if (!TryRevision(request, out var revision)) return Error(400, "REVISION_REQUIRED", "Supply numeric If-Match revision.");
        if (input.Role is null && input.RoleId is null && input.IsActive is null && input.Profile is null) return Error(400, "VALIDATION_ERROR", "Cung cấp vai trò hoặc trạng thái tài khoản.");
        var profile = input.Profile?.Trimmed();
        if (profile is not null && ProfileError(profile, clock) is { } error) return Error(400, "VALIDATION_ERROR", error);
        if (profile is not null && input.ProfileRevision is not > 0) return Error(400, "REVISION_REQUIRED", "Cần phiên bản hồ sơ trước khi lưu.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockRoleAdministration(db, ct);
        var account = await db.EmployeeAccounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (account is null) return Error(404, "EMPLOYEE_NOT_FOUND", "Employee not found.");
        var role = input.Role is null && input.RoleId is null ? account.Role : await db.Roles.SingleOrDefaultAsync(x => input.RoleId != null ? x.Id == input.RoleId : x.Name == input.Role, ct);
        if (role is null) return Error(404, "ROLE_NOT_FOUND", "Vai trò không tồn tại.");
        var roleId = role.Id; var active = input.IsActive ?? account.IsActive;
        if ((account.RoleId == Precine.Core.Security.PermissionCatalog.AdminRoleId || roleId == Precine.Core.Security.PermissionCatalog.AdminRoleId)
            && !EmployeeAuthorization.HasPermission(request.HttpContext, "roles.manage"))
            return Error(403, "FORBIDDEN", "Chỉ Admin được quản trị tài khoản Admin.");
        if (account.SecurityVersion != revision) return Error(409, "REVISION_CONFLICT", "Tài khoản đã thay đổi; hãy tải lại.");
        var guard = EmployeeChangeError(account.Id == AccountId(request.HttpContext.User), account.RoleId, roleId, account.IsActive, active,
            await db.EmployeeAccounts.CountAsync(x => x.RoleId == Precine.Core.Security.PermissionCatalog.AdminRoleId && x.IsActive, ct));
        if (guard is not null) return Error(409, guard, guard == "LAST_ADMIN" ? "Phải giữ ít nhất một Admin đang hoạt động." : "Không được tự đổi vai trò hoặc vô hiệu hóa chính mình.");
        if (profile is not null)
        {
            if (await WriteProfile(db, id, revision, input.ProfileRevision!.Value, profile, ct) != 1)
                return Error(409, "REVISION_CONFLICT", "Hồ sơ đã thay đổi; hãy tải lại.");
        }
        var updated = await db.EmployeeAccounts.Where(x => x.Id == id && x.SecurityVersion == revision).ExecuteUpdateAsync(set => set.SetProperty(x => x.RoleId, roleId).SetProperty(x => x.IsActive, active).SetProperty(x => x.SecurityVersion, x => x.SecurityVersion + 1), ct);
        if (updated == 1) { await transaction.CommitAsync(ct); connections.Revoke([id]); }
        return updated == 1 ? Results.NoContent() : Error(409, "REVISION_CONFLICT", "Account changed; reload before editing.");
    }
    private static async Task<IResult> ResetEmployeePassword(long id, HttpRequest request, PrecineDbContext db, IPasswordHasher<EmployeeAccount> hasher, CancellationToken ct)
    {
        if (!TryRevision(request, out var revision)) return Error(400, "REVISION_REQUIRED", "Supply numeric If-Match revision.");
        var account = await db.EmployeeAccounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (account is null) return Error(404, "EMPLOYEE_NOT_FOUND", "Employee not found.");
        if (account.RoleId == Precine.Core.Security.PermissionCatalog.AdminRoleId && !EmployeeAuthorization.HasPermission(request.HttpContext, "roles.manage"))
            return Error(403, "FORBIDDEN", "Chỉ Admin được quản trị tài khoản Admin.");
        var hash = hasher.HashPassword(account, "Cine@123456");
        var updated = await db.EmployeeAccounts.Where(x => x.Id == id && x.SecurityVersion == revision).ExecuteUpdateAsync(set => set.SetProperty(x => x.PasswordHash, hash).SetProperty(x => x.MustChangePassword, true).SetProperty(x => x.SecurityVersion, x => x.SecurityVersion + 1), ct);
        return updated == 1 ? Results.NoContent() : Error(409, "REVISION_CONFLICT", "Account changed; reload before resetting.");
    }
    private static bool TryRevision(HttpRequest request, out int revision) => int.TryParse(request.Headers.IfMatch.ToString().Trim('"'), out revision) && revision > 0;
    private static bool ValidText(string? value, int max) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= max;
    private static bool ValidPasswordInput(string? value) => !string.IsNullOrEmpty(value) && value.Length <= 128;
    private static bool ValidNewPassword(string? value) => value is not null && value.Length is >= 8 and <= 128 && !string.IsNullOrWhiteSpace(value);
    private static bool ValidEmail(string? value) => ValidIdentity(value, 254) && MailAddress.TryCreate(value!.Trim(), out var parsed) && parsed.Address.Equals(value.Trim(), StringComparison.OrdinalIgnoreCase);
    private static bool ValidIdentity(string? value, int max)
    {
        if (!ValidText(value, max)) return false;
        try { return Normalize(value).Length <= max; }
        catch (ArgumentException) { return false; }
    }
    private static string Normalize(string? value) => value!.Trim().Normalize(NormalizationForm.FormKC).ToUpperInvariant();
    private static long AccountId(ClaimsPrincipal user) => long.Parse(user.FindFirstValue("accountId")!);
    private static int Version(ClaimsPrincipal user) => int.Parse(user.FindFirstValue("sv")!);
    private static string CodeHash(Guid id, string code) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{id}:{code}")));
    private static bool Duplicate(DbUpdateException error) => error.InnerException is MySqlException { Number: 1062 };
    private static IResult Error(int status, string code, string detail) => Results.Problem(statusCode: status, title: code, detail: detail, extensions: new Dictionary<string, object?> { ["code"] = code });
}

public sealed record EmployeeLoginRequest(string? Username, string? Password);
public sealed record CustomerLoginRequest(string? Email, string? Password);
public sealed record RegisterRequest(string? Email, string? FullName, string? Password);
public sealed record ChangePasswordRequest(string? OldPassword, string? NewPassword);
public sealed record ResetChallengeRequest(string? Email);
public sealed record ResetPasswordRequest(Guid ChallengeId, string? Code, string? NewPassword);
public sealed record CreateEmployeeRequest(string? Username, string? Role = null, long? RoleId = null, string? FullName = null, string? Email = null, string? PhoneNumber = null, DateOnly? DateOfBirth = null, string? Address = null);
public sealed record UpdateEmployeeRequest(string? Role = null, bool? IsActive = null, long? RoleId = null, EmployeePersonalProfile? Profile = null, int? ProfileRevision = null);




