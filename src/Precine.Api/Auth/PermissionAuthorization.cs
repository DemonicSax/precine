using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Precine.Core.Entities;
using Precine.Core.Security;

namespace Precine.Api.Auth;

public sealed record PermissionRequirement(string Key, bool AllowCustomer = false) : IAuthorizationRequirement;

public static class EmployeeAuthorization
{
    public static bool HasPermission(HttpContext context, string key) =>
        context.Items[typeof(EmployeeAccount)] is EmployeeAccount account
        && context.User.Identity?.IsAuthenticated == true
        && context.User.FindFirstValue("sub") == $"employee:{account.Id}"
        && context.User.FindFirstValue("restricted") == "false"
        && int.TryParse(context.User.FindFirstValue("sv"), out var version) && version == account.SecurityVersion
        && account.IsActive && !account.MustChangePassword
        && PermissionCatalog.All.Any(p => p.Key == key && (!p.AdminOnly || account.RoleId == PermissionCatalog.AdminRoleId && account.Role.IsSystem))
        && account.Role.Permissions.Any(p => p.PermissionKey == key);

    public static bool IsCustomer(ClaimsPrincipal user) => user.Identity?.IsAuthenticated == true
        && long.TryParse(user.FindFirstValue("accountId"), out var id)
        && user.FindFirstValue("sub") == $"customer:{id}";
}

public sealed class PermissionAuthorizationHandler(IHttpContextAccessor accessor) : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        var http = context.Resource as HttpContext ?? accessor.HttpContext;
        if (context.User.Identity?.IsAuthenticated == true && context.User.FindFirstValue("restricted") == "false"
            && (requirement.AllowCustomer && EmployeeAuthorization.IsCustomer(context.User)
                || http is not null && EmployeeAuthorization.HasPermission(http, requirement.Key)))
            context.Succeed(requirement);
        return Task.CompletedTask;
    }
}
