using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Precine.Infrastructure.Persistence;

namespace Precine.Api.Endpoints;

public static partial class IdentityEndpoints
{
    private static string? ProfileError(EmployeePersonalProfile profile, TimeProvider clock, bool creating = false)
    {
        if (creating && profile.FullName is null) return "Họ và tên là bắt buộc khi tạo tài khoản.";
        if (profile.FullName?.Length > 200) return "Họ và tên tối đa 200 ký tự.";
        if (profile.Email is not null && !ValidEmail(profile.Email)) return "Email liên hệ không hợp lệ (tối đa 254 ký tự).";
        if (profile.PhoneNumber is { } phone && (phone.Length > 32 || phone.Count(char.IsAsciiDigit) is < 7 or > 15
            || phone.Where((c, i) => !char.IsAsciiDigit(c) && !" -().".Contains(c) && !(c == '+' && i == 0)).Any()))
            return "Số điện thoại cần 7–15 chữ số, có thể có dấu + ở đầu, khoảng trắng, dấu gạch hoặc ngoặc; tối đa 32 ký tự.";
        var today = DateOnly.FromDateTime(clock.GetUtcNow().AddHours(7).DateTime);
        if (profile.DateOfBirth is { } date && (date.Year < 1000 || date > today)) return "Ngày sinh phải từ năm 1000 đến hôm nay.";
        if (profile.Address?.Length > 500) return "Địa chỉ tối đa 500 ký tự.";
        return null;
    }

    private static async Task<IResult> UpdateOwnEmployeeProfile(EmployeePersonalProfile input, ClaimsPrincipal user,
        HttpRequest request, PrecineDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!TryRevision(request, out var revision)) return Error(400, "REVISION_REQUIRED", "Cần If-Match là phiên bản hồ sơ.");
        var profile = input.Trimmed();
        if (ProfileError(profile, clock) is { } error) return Error(400, "VALIDATION_ERROR", error);
        var updated = await WriteProfile(db, AccountId(user), Version(user), revision, profile, ct);
        return updated == 1 ? Results.NoContent() : Error(409, "REVISION_CONFLICT", "Hồ sơ đã thay đổi; hãy tải lại trước khi lưu.");
    }

    private static Task<int> WriteProfile(PrecineDbContext db, long id, int securityVersion, int profileRevision,
        EmployeePersonalProfile profile, CancellationToken ct) =>
        db.EmployeeAccounts.Where(x => x.Id == id && x.SecurityVersion == securityVersion && x.ProfileRevision == profileRevision)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.FullName, profile.FullName).SetProperty(x => x.Email, profile.Email)
                .SetProperty(x => x.PhoneNumber, profile.PhoneNumber).SetProperty(x => x.DateOfBirth, profile.DateOfBirth)
                .SetProperty(x => x.Address, profile.Address).SetProperty(x => x.ProfileRevision, x => x.ProfileRevision + 1), ct);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EmployeePersonalProfile(string? FullName = null, string? Email = null, string? PhoneNumber = null,
    DateOnly? DateOfBirth = null, string? Address = null)
{
    public EmployeePersonalProfile Trimmed() => this with
    {
        FullName = Optional(FullName), Email = Optional(Email), PhoneNumber = Optional(PhoneNumber), Address = Optional(Address)
    };
    private static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
