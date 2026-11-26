namespace Precine.Desktop;

internal sealed partial class EmployeeForm
{
    private async Task ViewEmployeeDetailsAsync(EmployeeRow employee)
    {
        using var dialog = new ReadOnlyDetailDialog("Chi tiết nhân viên", string.IsNullOrWhiteSpace(employee.FullName) ? employee.Username : employee.FullName, "Sửa nhân viên");
        dialog.Section("Hồ sơ nhân viên");
        dialog.Field("employeeDetailUsername", "Tên đăng nhập", employee.Username);
        dialog.Field("employeeDetailFullName", "Họ và tên", employee.FullName);
        dialog.Field("employeeDetailEmail", "Email", employee.Email);
        dialog.Field("employeeDetailPhone", "Số điện thoại", employee.PhoneNumber);
        dialog.Field("employeeDetailDob", "Ngày sinh", employee.DateOfBirth?.ToString("dd/MM/yyyy"));
        dialog.Field("employeeDetailAddress", "Địa chỉ", employee.Address);
        dialog.Section("Tài khoản");
        dialog.Field("employeeDetailRole", "Vai trò", string.IsNullOrWhiteSpace(employee.RoleName) ? employee.Role : employee.RoleName);
        dialog.Field("employeeDetailActive", "Trạng thái", employee.IsActive ? "Đang hoạt động" : "Không hoạt động");
        dialog.Field("employeeDetailMustChangePassword", "Phải đổi mật khẩu", employee.MustChangePassword ? "Có" : "Không");
        dialog.AddAction("resetDetailEmployeeButton", "Reset mật khẩu", DialogResult.Retry, destructive: true);
        var result = dialog.ShowDialog(this);
        if (result == DialogResult.OK) await ShowEditAsync(employee);
        else if (result == DialogResult.Retry) await ResetEmployeeAsync(employee);
    }

    private async Task ResetEmployeeAsync(EmployeeRow employee)
    {
        if (MessageBox.Show(this, $"Reset mật khẩu của {employee.Username} về Cine@123456? Tài khoản phải đổi mật khẩu lần đăng nhập tiếp theo.", "Xác nhận reset", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) { status.Text = "Đã bỏ qua."; return; }
        await api.SendAsync<object>(HttpMethod.Post, $"api/v1/employees/{employee.Id}/reset-password", revision: employee.Revision);
        if (employee.Id == currentId) { SignOut(); Result(OperationResult.Success, "Mật khẩu đã reset. Đăng nhập lại."); return; }
        await ShowEmployeesAsync();
        Result(OperationResult.Success, "Đã reset về Cine@123456. Nhân viên phải đổi mật khẩu khi đăng nhập.");
    }
}
