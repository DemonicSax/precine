namespace Precine.Desktop;

internal static class PermissionChangeDialog
{
    public static void Show(IWin32Window owner)
    {
        using var dialog = new Form { Name = "permissionChangeDialog", Text = "Quyền truy cập đã thay đổi", ClientSize = new Size(480, 160),
            Font = DesktopTheme.Body, BackColor = DesktopTheme.Surface, ForeColor = DesktopTheme.Text,
            FormBorderStyle = FormBorderStyle.FixedDialog, ControlBox = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent };
        var message = new Label { Name = "permissionChangeMessage", Text = "Vui lòng đăng nhập lại để tiếp tục.", Dock = DockStyle.Fill, Padding = new Padding(20), TextAlign = ContentAlignment.MiddleLeft };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 60, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(12) };
        var login = new Button { Name = "permissionChangeLoginButton", Text = "Đăng nhập lại", AutoSize = true, DialogResult = DialogResult.OK };
        DesktopTheme.Button(login, primary: true); actions.Controls.Add(login);
        dialog.Controls.Add(message); dialog.Controls.Add(actions); dialog.AcceptButton = dialog.CancelButton = login;
        dialog.ShowDialog(owner);
    }
}
