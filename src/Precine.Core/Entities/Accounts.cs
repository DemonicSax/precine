namespace Precine.Core.Entities;

public sealed class EmployeeAccount
{
    public long Id { get; set; }
    public string? FullName { get; set; }
    public string? Email { get; set; }
    public string? PhoneNumber { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public string? Address { get; set; }
    public int ProfileRevision { get; set; } = 1;
    public string Username { get; set; } = "";
    public string UsernameNormalized { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public long RoleId { get; set; } = Security.PermissionCatalog.StaffRoleId;
    public Role Role { get; set; } = null!;
    public bool IsActive { get; set; } = true;
    public bool MustChangePassword { get; set; }
    public int SecurityVersion { get; set; } = 1;
}

public sealed class Role
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string NameNormalized { get; set; } = "";
    public bool IsSystem { get; set; }
    public int Revision { get; set; } = 1;
    public int PermissionVersion { get; set; } = 1;
    public ICollection<RolePermission> Permissions { get; set; } = new List<RolePermission>();
}

public sealed class RolePermission
{
    public long RoleId { get; set; }
    public string PermissionKey { get; set; } = "";
}

public sealed class CustomerAccount
{
    public long Id { get; set; }
    public string Email { get; set; } = "";
    public string EmailNormalized { get; set; } = "";
    public string FullName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public int SecurityVersion { get; set; } = 1;
}

public sealed class PasswordResetChallenge
{
    public Guid Id { get; set; }
    public long CustomerId { get; set; }
    public string CodeHash { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? ConsumedAtUtc { get; set; }
}
