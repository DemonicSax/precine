using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Precine.Core.Entities;
using Precine.Core.Security;
using Precine.Infrastructure.Persistence;

namespace Precine.Api.Auth;

public static class PrecineAuthentication
{
    public const string EmployeeScheme = "EmployeeJwt";
    public const string CustomerScheme = "CustomerJwt";

    public static IServiceCollection AddPrecineAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var employee = TokenSettings.Read(configuration, "Employee");
        var customer = TokenSettings.Read(configuration, "Customer");
        if (employee.Key.SequenceEqual(customer.Key)) throw new InvalidOperationException("Employee and customer signing keys must differ.");
        services.AddSingleton(new IdentityTokenService(employee, customer));
        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        services.AddScoped<IPasswordHasher<EmployeeAccount>, PasswordHasher<EmployeeAccount>>();
        services.AddScoped<IPasswordHasher<CustomerAccount>, PasswordHasher<CustomerAccount>>();
        services.AddAuthentication().AddJwtBearer(EmployeeScheme, options => Configure(options, employee, true))
            .AddJwtBearer(CustomerScheme, options => Configure(options, customer, false));
        services.AddHttpContextAccessor();
        services.TryAddSingleton<Precine.Api.Booking.EmployeeConnections>();
        services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();
        services.AddAuthorization(options =>
        {
            options.AddPolicy("EmployeeOwnPassword", policy => policy.AddAuthenticationSchemes(EmployeeScheme).RequireAuthenticatedUser());
            foreach (var permission in PermissionCatalog.All)
                options.AddPolicy(permission.Key, policy => policy.AddAuthenticationSchemes(EmployeeScheme).RequireAuthenticatedUser().RequireClaim("restricted", "false").AddRequirements(new PermissionRequirement(permission.Key)));
            options.AddPolicy("Employee", policy => policy.AddAuthenticationSchemes(EmployeeScheme).RequireAuthenticatedUser().RequireClaim("restricted", "false"));
            options.AddPolicy("MediaUpload", policy => policy.AddAuthenticationSchemes(EmployeeScheme).RequireAuthenticatedUser().RequireClaim("restricted", "false")
                .RequireAssertion(context => context.Resource is HttpContext http && new[] { "movies.create", "movies.edit", "food.create", "food.edit" }.Any(key => EmployeeAuthorization.HasPermission(http, key))));
            foreach (var (name, keys) in new[] {
                ("EmployeeEdit", new[] { "employees.edit", "employees.disable" }),
                ("EmployeeRoleOptions", new[] { "employees.view", "employees.create", "employees.edit" }),
                ("ShowtimeEditOptions", new[] { "showtimes.create", "showtimes.edit" }),
                ("PromotionEditOptions", new[] { "promotions.create", "promotions.edit" }),
                ("GlassStockWrite", new[] { "glass.receive", "glass.adjust" }),
                ("GlassShowsRead", new[] { "glass.view", "glass.returns.view" }) })
                options.AddPolicy(name, policy => policy.AddAuthenticationSchemes(EmployeeScheme).RequireAuthenticatedUser().RequireClaim("restricted", "false")
                    .RequireAssertion(context => context.Resource is HttpContext http && keys.Any(key => EmployeeAuthorization.HasPermission(http, key))));
            options.AddPolicy("Booking", policy => policy.AddAuthenticationSchemes(EmployeeScheme, CustomerScheme).RequireAuthenticatedUser().RequireClaim("restricted", "false").AddRequirements(new PermissionRequirement("counter.sell", AllowCustomer: true)));
            options.AddPolicy("SaleRead", policy => policy.AddAuthenticationSchemes(EmployeeScheme, CustomerScheme).RequireAuthenticatedUser().RequireClaim("restricted", "false").AddRequirements(new PermissionRequirement("sales.view", AllowCustomer: true)));
            options.AddPolicy("Customer", policy => policy.AddAuthenticationSchemes(CustomerScheme).RequireAuthenticatedUser().RequireClaim("restricted", "false"));
            options.AddPolicy("IdentityOwn", policy => policy.AddAuthenticationSchemes(EmployeeScheme, CustomerScheme).RequireAuthenticatedUser());
        });
        var permitLimit = configuration.GetValue<int?>("Auth:RateLimit:PermitLimit") ?? 10;
        if (permitLimit is < 1 or > 10000) throw new InvalidOperationException("Auth rate limit must be 1–10000.");
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = 429;
            options.OnRejected = async (context, cancellationToken) =>
            {
                context.HttpContext.Response.Headers.RetryAfter = "60";
                await Results.Problem(statusCode: 429, title: "RATE_LIMITED", detail: "Too many authentication requests; try again later.",
                    extensions: new Dictionary<string, object?> { ["code"] = "RATE_LIMITED" }).ExecuteAsync(context.HttpContext);
            };
            options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });
        return services;
    }

    private static void Configure(JwtBearerOptions options, TokenSettings settings, bool employee)
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(settings.Key),
            ValidateIssuer = true, ValidIssuer = settings.Issuer, ValidateAudience = true, ValidAudience = settings.Audience,
            ValidateLifetime = true, ClockSkew = TimeSpan.Zero, NameClaimType = "sub", RoleClaimType = "role",
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256]
        };
        options.Events = new JwtBearerEvents { OnMessageReceived = context => { if (context.Request.Path.StartsWithSegments("/hubs/seats") && !context.Request.Headers.ContainsKey("Authorization")) context.Token = context.Request.Query["access_token"]; return Task.CompletedTask; }, OnTokenValidated = async context =>
        {
            var principal = context.Principal!;
            if (!long.TryParse(principal.FindFirstValue("accountId"), out var id) || !int.TryParse(principal.FindFirstValue("sv"), out var version)
                || principal.FindFirstValue("sub") != $"{(employee ? "employee" : "customer")}:{id}") { context.Fail("Invalid identity."); return; }
            var db = context.HttpContext.RequestServices.GetRequiredService<PrecineDbContext>();
            if (employee)
            {
                var account = await db.EmployeeAccounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, context.HttpContext.RequestAborted);
                if (account is null || !account.IsActive || account.SecurityVersion != version
                    || principal.FindFirstValue("restricted") != account.MustChangePassword.ToString().ToLowerInvariant()) { context.Fail("Expired identity."); return; }
                if (!int.TryParse(principal.FindFirstValue("pv"), out var permissionVersion)) { context.Fail("Invalid permission identity."); return; }
                if (permissionVersion != account.Role.PermissionVersion)
                {
                    context.HttpContext.Items["PermissionsChanged"] = true;
                    context.Fail("Permissions changed."); return;
                }
                if (principal.FindFirstValue("role") != account.Role.Name) { context.Fail("Expired identity."); return; }
                context.HttpContext.Items[typeof(EmployeeAccount)] = account;
            }
            else if (!await db.CustomerAccounts.AnyAsync(x => x.Id == id && x.SecurityVersion == version, context.HttpContext.RequestAborted)) context.Fail("Expired identity.");
        }, OnChallenge = async context =>
        {
            if (context.HttpContext.Items.ContainsKey("PermissionsChanged"))
            {
                context.HandleResponse();
                if (!context.Response.HasStarted)
                    await Results.Problem(statusCode: 401, title: "PERMISSIONS_CHANGED", detail: "Vui lòng đăng nhập lại để tiếp tục.",
                        extensions: new Dictionary<string, object?> { ["code"] = "PERMISSIONS_CHANGED" }).ExecuteAsync(context.HttpContext);
            }
        }};
    }
}

public sealed record TokenSettings(string Issuer, string Audience, byte[] Key)
{
    public static TokenSettings Read(IConfiguration configuration, string source)
    {
        var prefix = $"Auth:{source}:";
        byte[] key;
        try { key = Convert.FromBase64String(configuration[prefix + "SigningKey"] ?? ""); }
        catch (FormatException) { throw new InvalidOperationException($"{prefix}SigningKey must be base64 random key material."); }
        if (key.Length < 32) throw new InvalidOperationException($"{prefix}SigningKey requires at least 32 random bytes, provided through environment or user secrets.");
        return new(configuration[prefix + "Issuer"] ?? $"Precine.{source}", configuration[prefix + "Audience"] ?? $"Precine.{source}.Client", key);
    }
}

public sealed class IdentityTokenService(TokenSettings employee, TokenSettings customer)
{
    public object Issue(long id, int version, string role, bool restricted, bool isEmployee, TimeProvider clock, int permissionVersion = 1)
    {
        var settings = isEmployee ? employee : customer;
        var now = clock.GetUtcNow().UtcDateTime;
        var expires = now.AddMinutes(restricted ? 10 : 60);
        var claims = new[] { new Claim("sub", $"{(isEmployee ? "employee" : "customer")}:{id}"), new Claim("accountId", id.ToString()),
            new Claim("sv", version.ToString()), new Claim("pv", permissionVersion.ToString()), new Claim("role", role), new Claim("restricted", restricted.ToString().ToLowerInvariant()), new Claim("jti", Guid.NewGuid().ToString()) };
        var token = new JwtSecurityToken(settings.Issuer, settings.Audience, claims, now, expires, new SigningCredentials(new SymmetricSecurityKey(settings.Key), SecurityAlgorithms.HmacSha256));
        return new { accessToken = new JwtSecurityTokenHandler().WriteToken(token), tokenType = "Bearer", expiresAtUtc = expires, role, mustChangePassword = restricted };
    }
}




