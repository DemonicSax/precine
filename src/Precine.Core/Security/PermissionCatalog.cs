namespace Precine.Core.Security;

public sealed record PermissionDefinition(string Key, string Group, string Label, string Description, bool IsSensitive = false, bool AdminOnly = false, string Operation = "special");

public static class PermissionCatalog
{
    public const long AdminRoleId = 1, ManagerRoleId = 2, StaffRoleId = 3;
    public static readonly IReadOnlyDictionary<string, string[]> LegacyExpansions = new Dictionary<string, string[]>
    {
        ["movies.manage"] = ["movies.view", "movies.create", "movies.edit", "movies.delete", "genres.view", "genres.create", "genres.edit", "genres.delete"],
        ["showtimes.manage"] = ["showtimes.view", "showtimes.create", "showtimes.edit", "showtimes.delete"],
        ["rooms.manage"] = ["rooms.create", "rooms.edit", "rooms.delete"],
        ["pricing.manage"] = ["pricing.view", "pricing.create", "pricing.edit", "pricing.delete"],
        ["promotions.manage"] = ["promotions.view", "promotions.create", "promotions.edit", "promotions.delete"],
        ["food.manage"] = ["food.view", "food.create", "food.edit", "food.delete"],
        ["employees.manage"] = ["employees.view", "employees.create", "employees.edit", "employees.reset", "employees.disable"],
        ["counter.sell"] = ["counter.view", "counter.sell"],
        ["glass.adjust"] = ["glass.receive", "glass.adjust"],
        ["glass.view"] = ["glass.view", "glass.returns.view"],
        ["roles.manage"] = ["roles.manage", "permissions.manage"]
    };
    public static readonly IReadOnlyList<PermissionDefinition> All = Array.AsReadOnly(Build().ToArray());

    private static IEnumerable<PermissionDefinition> Build()
    {
        yield return new("dashboard.view", "Tổng quan", "Xem", "Mở trang tổng quan", Operation: "view");
        foreach (var (key, title) in new[] { ("movies", "Phim"), ("genres", "Thể loại phim"), ("showtimes", "Lịch chiếu"), ("rooms", "Phòng chiếu"), ("pricing", "Giá vé"), ("promotions", "Khuyến mãi"), ("food", "F&B") })
            foreach (var (operation, label) in new[] { ("view", "Xem"), ("create", "Thêm"), ("edit", "Sửa"), ("delete", "Xóa") })
                yield return new(key + "." + operation, title, label, label + " " + title.ToLowerInvariant(), key == "pricing" && operation != "view", Operation: operation);
        foreach (var (operation, label) in new[] { ("view", "Xem"), ("create", "Thêm"), ("edit", "Sửa"), ("reset", "Reset mật khẩu"), ("disable", "Vô hiệu hóa/kích hoạt") })
            yield return new("employees." + operation, "Nhân viên", label, label + " tài khoản nhân viên", operation != "view", Operation: operation is "view" or "create" or "edit" ? operation : "special");
        yield return new("reports.view", "Báo cáo doanh thu", "Xem", "Doanh thu và phân tích", true, Operation: "view");
        yield return new("counter.view", "Bán vé tại quầy", "Xem", "Mở màn hình bán vé", Operation: "view");
        yield return new("counter.sell", "Bán vé tại quầy", "Bán vé", "Giữ ghế, báo giá và thanh toán giả lập");
        yield return new("sales.view", "Lịch sử giao dịch", "Xem", "Lịch sử và biên nhận", Operation: "view");
        yield return new("sales.print", "Lịch sử giao dịch", "In/In lại vé", "Đọc dữ liệu in giao dịch");
        yield return new("glass.view", "Kho kính", "Xem", "Đọc tồn kho và giao dịch kính", Operation: "view");
        yield return new("glass.receive", "Kho kính", "Nhập kính", "Ghi nhận kính mới nhập");
        yield return new("glass.adjust", "Kho kính", "Điều chỉnh kho", "Đối chiếu kính hỏng/mất", true);
        yield return new("glass.returns.view", "Hoàn kính", "Xem", "Xem đợt phát và lịch sử hoàn kính", Operation: "view");
        yield return new("glass.return", "Hoàn kính", "Ghi nhận hoàn kính", "Hoàn kính theo đợt phát");
        yield return new("roles.manage", "Quản lý vai trò", "Quản lý vai trò", "Tạo, đổi tên và xóa vai trò", true, true);
        yield return new("permissions.manage", "Phân quyền", "Cấu hình quyền", "Lưu quyền của vai trò", true, true);
    }

    public static string[] Defaults(long roleId)
    {
        string[] legacy = roleId switch
        {
            AdminRoleId => ["dashboard.view", "movies.manage", "rooms.view", "rooms.manage", "showtimes.manage", "pricing.manage", "promotions.manage", "food.manage", "reports.view", "sales.view", "glass.view", "glass.adjust", "employees.manage", "roles.manage"],
            ManagerRoleId => ["dashboard.view", "movies.manage", "rooms.view", "showtimes.manage", "pricing.manage", "promotions.manage", "food.manage", "reports.view", "sales.view", "glass.view", "glass.adjust"],
            StaffRoleId => ["dashboard.view", "rooms.view", "sales.view", "sales.print", "counter.sell", "glass.view", "glass.return"],
            _ => []
        };
        return legacy.SelectMany(key => LegacyExpansions.TryGetValue(key, out var expanded) ? expanded : [key]).Distinct(StringComparer.Ordinal).ToArray();
    }
}
