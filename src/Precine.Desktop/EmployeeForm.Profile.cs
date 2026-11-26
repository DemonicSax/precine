namespace Precine.Desktop;

internal sealed partial class EmployeeForm
{
    private async Task ShowOwnProfileAsync()
    {
        var profile = await api.SendAsync<EmployeeProfile>(HttpMethod.Get, "api/v1/auth/employees/me");
        if (profile is null) return;
        using var update = new PaintBatch(this);
        ShowWorkspace(); shell.Active("myProfileButton", "Tài khoản của tôi"); Clear("Tài khoản của tôi");
        content.Controls.Add(DesktopTheme.Note($"Tên đăng nhập: {profile.Username} • Vai trò: {profile.Role}"));
        var read = ProfileFields(profile.FullName, profile.Email, profile.PhoneNumber, profile.DateOfBirth, profile.Address);
        Group("Thao tác hồ sơ");
        Action("Lưu hồ sơ", async () =>
        {
            var data = read(); if (data is null) return;
            await api.SendAsync<object>(HttpMethod.Put, "api/v1/auth/employees/me", data, profile.ProfileRevision);
            await ShowOwnProfileAsync(); Result(OperationResult.Success, "Đã lưu thông tin cá nhân.");
        });
        Action("Tải lại hồ sơ", ShowOwnProfileAsync);
        Action("Quay lại", ShowHomeAsync);
        status.Text = "Email liên hệ không dùng để đăng nhập. Có thể để trống thông tin chưa có.";
    }

    private Func<EmployeePersonalData?> ProfileFields(string? fullName = null, string? email = null,
        string? phone = null, DateOnly? birth = null, string? address = null, bool creating = false)
    {
        var fields = new TableLayoutPanel { Name = "employeePersonalFields", Width = 900, AutoSize = true,
            ColumnCount = 2, RowCount = 3, Margin = new Padding(0, 0, 0, 12) };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        void Add(string label, Control input)
        {
            var group = new TableLayoutPanel { Dock = DockStyle.Fill, Height = 76, ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 0, 16, 8) };
            group.RowStyles.Add(new RowStyle(SizeType.Absolute, 24)); group.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            group.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = DesktopTheme.Text, Font = DesktopTheme.Strong });
            input.AccessibleName = label; input.Dock = DockStyle.Top; input.Font = DesktopTheme.Body;
            group.Controls.Add(input); fields.Controls.Add(group);
        }
        TextBox Text(string id, string label, string? value, int max)
        {
            var input = new TextBox { Name = id, Text = value ?? "", MaxLength = max };
            Add(label, input); return input;
        }
        var name = Text("employeeFullName", creating ? "Họ và tên *" : "Họ và tên", fullName, 200);
        var mail = Text("employeeEmail", "Email liên hệ", email, 254);
        var number = Text("employeePhoneNumber", "Số điện thoại", phone, 32);
        var date = Text("employeeDateOfBirth", "Ngày sinh (ngày/tháng/năm)", birth?.ToString("dd/MM/yyyy"), 10);
        date.PlaceholderText = "dd/MM/yyyy hoặc để trống";
        var location = Text("employeeAddress", "Địa chỉ", address, 500);
        fields.SetColumnSpan(location.Parent!, 2);
        content.Controls.Add(fields);
        return () =>
        {
            if (creating && string.IsNullOrWhiteSpace(name.Text)) { Result(OperationResult.Invalid, "Nhập họ và tên nhân viên."); name.Focus(); return null; }
            DateOnly? birthday = null;
            if (!string.IsNullOrWhiteSpace(date.Text))
            {
                if (!DateOnly.TryParseExact(date.Text.Trim(), "dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var parsed))
                { Result(OperationResult.Invalid, "Ngày sinh phải có dạng ngày/tháng/năm hợp lệ."); date.Focus(); return null; }
                birthday = parsed;
            }
            return new EmployeePersonalData(name.Text, mail.Text, number.Text, birthday, location.Text);
        };
    }
}

internal sealed record EmployeePersonalData(string? FullName, string? Email, string? PhoneNumber, DateOnly? DateOfBirth, string? Address);
