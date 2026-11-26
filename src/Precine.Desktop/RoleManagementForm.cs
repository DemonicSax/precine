using System.Net;

namespace Precine.Desktop;

internal sealed class RoleManagementForm : ManagementForm
{
    private List<RoleRow> roles = [];
    private List<PermissionRow> permissions = [];
    private RoleRow? selected;
    private TextBox roleName = null!;
    private DataGridView permissionGrid = null!;
    private Label context = null!;
    private Button rename = null!, delete = null!, save = null!;
    private readonly bool permissionsOnly;
    protected override bool StretchGrids => false;
    public RoleManagementForm(EmployeeApi api) : this(api, false) { }
    public RoleManagementForm(EmployeeApi api, bool permissionsOnly) : base(api, permissionsOnly ? "Precine • Phân quyền" : "Precine • Quản lý vai trò")
    {
        this.permissionsOnly = permissionsOnly;
        PrepareLoading(LoadAsync);
        Shown += async (_, _) => await Run(LoadAsync);
    }

    private async Task LoadAsync()
    {
        var selectedId = selected?.Id;
        permissions = await Api.SendAsync<List<PermissionRow>>(HttpMethod.Get, "api/v1/permissions", operationToken: LifetimeToken) ?? [];
        roles = await Api.SendAsync<List<RoleRow>>(HttpMethod.Get, "api/v1/roles", operationToken: LifetimeToken) ?? [];
        Render(selectedId);
    }

    private Button ActionButton(string id, string text, Func<Task> action)
    {
        var button = new Button { Name = id, AccessibleName = id, Text = text, UseMnemonic = false, AutoSize = true, MinimumSize = new Size(110, 36) };
        DesktopTheme.Button(button, id == "saveRoleButton", id == "deleteRoleButton");
        button.Click += async (_, _) => await Run(action);
        return button;
    }

    private void Render(long? selectedId)
    {
        Clear();
        Label("Quyền áp dụng theo vai trò • Mỗi nhân viên thuộc đúng một vai trò");
        var layout = new TableLayoutPanel { Name = "roleManagementLayout", Width = 1100, Height = 520, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 260));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Content.Controls.Add(layout);
        var left = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 0, 16, 0) };
        var list = new ListBox { Name = "roleList", AccessibleName = "Danh sách vai trò", Dock = DockStyle.Fill, IntegralHeight = false, DisplayMember = "Label" };
        foreach (var role in roles) list.Items.Add(new RoleChoice(role, $"{role.Name} · {role.EmployeeCount} nhân viên"));
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 184, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        Button details = null!;
        Task ViewSelectedRole(Control returnFocus)
        {
            if (list.SelectedItem is not RoleChoice choice) return Task.CompletedTask;
            bool edit = ViewRoleDetails(choice.Role);
            var target = edit ? roleName : returnFocus;
            if (!IsDisposed && IsHandleCreated && !target.IsDisposed)
                BeginInvoke(new Action(() => { if (!target.IsDisposed && !busy) { target.Focus(); if (edit) roleName.SelectAll(); } }));
            return Task.CompletedTask;
        }
        details = ActionButton("viewRoleDetailsButton", "Xem chi tiết", () => ViewSelectedRole(details));
        details.AccessibleName = "Xem chi tiết vai trò";
        actions.Controls.Add(details);
        actions.Controls.Add(ActionButton("newRoleButton", "Thêm vai trò", () => { ShowCreate(); return Task.CompletedTask; }));
        rename = ActionButton("renameRoleButton", "Đổi tên", () => { roleName.Focus(); roleName.SelectAll(); return Task.CompletedTask; });
        delete = ActionButton("deleteRoleButton", "Xóa vai trò", DeleteAsync);
        actions.Controls.Add(rename); actions.Controls.Add(delete);
        left.Controls.Add(list); if (!permissionsOnly) left.Controls.Add(actions); layout.Controls.Add(left, 0, 0);
        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, BackColor = DesktopTheme.Surface, Padding = new Padding(16) };
        foreach (int height in new[] { 24, 38, 44 }) right.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); right.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        right.Controls.Add(new Label { Text = permissionsOnly ? "Quyền của vai trò đang chọn" : "Tên vai trò", UseMnemonic = false, Dock = DockStyle.Fill, Font = DesktopTheme.Strong }, 0, 0);
        roleName = new TextBox { Name = "roleName", AccessibleName = "Tên vai trò", Dock = DockStyle.Fill, MaxLength = 50 };
        context = new Label { Name = "roleContext", Dock = DockStyle.Fill, UseMnemonic = false, ForeColor = DesktopTheme.Muted };
        if (!permissionsOnly) right.Controls.Add(roleName, 0, 1); right.Controls.Add(context, 0, 2);
        permissionGrid = new BufferedGrid { Name = "rolePermissions", AccessibleName = "Quyền theo nhóm", Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, RowHeadersVisible = false };
        permissionGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "feature", HeaderText = "Chức năng", ReadOnly = true, FillWeight = 150 });
        foreach (var (key, title) in new[] { ("view", "Xem"), ("create", "Thêm"), ("edit", "Sửa"), ("delete", "Xóa"), ("special", "Thao tác riêng") })
            permissionGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = key, HeaderText = title, FillWeight = key == "special" ? 110 : 55 });
        DesktopTheme.Grid(permissionGrid); permissionGrid.ReadOnly = false;
        if (permissionsOnly) right.Controls.Add(permissionGrid, 0, 3);
        save = ActionButton(permissionsOnly ? "savePermissionsButton" : "saveRoleButton", permissionsOnly ? "Lưu phân quyền" : "Lưu vai trò", SaveAsync);
        right.Controls.Add(save, 0, 4); layout.Controls.Add(right, 1, 0);
        permissionGrid.CurrentCellDirtyStateChanged += (_, _) => { if (permissionGrid.IsCurrentCellDirty) permissionGrid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
        list.SelectedIndexChanged += (_, _) => { details.Enabled = list.SelectedItem is RoleChoice; if (list.SelectedItem is RoleChoice choice) SelectRole(choice.Role); };
        list.MouseDoubleClick += async (_, e) =>
        {
            if (permissionsOnly || busy || e.Button != MouseButtons.Left) return;
            int index = list.IndexFromPoint(e.Location);
            if (index < 0 || index >= list.Items.Count) return;
            list.SelectedIndex = index;
            await Run(() => ViewSelectedRole(list));
        };
        var index = roles.FindIndex(x => x.Id == selectedId);
        if (roles.Count > 0) list.SelectedIndex = index >= 0 ? index : 0;
        else { details.Enabled = rename.Enabled = delete.Enabled = save.Enabled = false; context.Text = "Chưa có vai trò."; }
        Button("reloadRolesButton", "Tải lại", LoadAsync);
        Status.Text = permissionsOnly ? "Chỉ thu hồi phiên khi quyền thực sự thay đổi." : "Vai trò hệ thống khóa tên và xóa.";
    }

    private void SelectRole(RoleRow role)
    {
        selected = role;
        roleName.Text = role.Name; roleName.ReadOnly = role.IsSystem;
        rename.Enabled = delete.Enabled = !role.IsSystem; save.Enabled = permissionsOnly || !role.IsSystem;
        context.Text = $"{role.EmployeeCount} nhân viên • Phiên bản {role.Revision}" + (role.IsSystem ? " • Vai trò hệ thống: khóa tên/xóa" : "");
        permissionGrid.Rows.Clear();
        foreach (var group in permissions.GroupBy(p => p.Group))
        {
            var specials = group.Where(p => p.Operation == "special").ToArray();
            for (int index = 0; index < Math.Max(1, specials.Length); index++)
            {
                var row = permissionGrid.Rows[permissionGrid.Rows.Add(group.Key, "—", "—", "—", "—", "—")];
                foreach (DataGridViewCell placeholder in row.Cells) placeholder.ReadOnly = true;
                foreach (var p in group.Where(p => p.Operation != "special" && index == 0).Concat(specials.Skip(index).Take(1)))
                {
                    var column = permissionGrid.Columns[p.Operation]?.Index ?? throw new InvalidOperationException("Thao tác quyền không được hỗ trợ.");
                    var cell = new DataGridViewCheckBoxCell { ValueType = typeof(bool), Value = role.Permissions.Contains(p.Key), Tag = p,
                        ToolTipText = p.Label + " — " + p.Description };
                    if (p.AdminOnly) cell.Style.ForeColor = DesktopTheme.Muted;
                    row.Cells[column] = cell;
                    cell.ReadOnly = p.AdminOnly;
                    if (p.Operation == "special") row.Cells[0].Value = group.Key + " • " + p.Label;
                }
            }
        }
    }

    private bool ViewRoleDetails(RoleRow role)
    {
        using var dialog = new ReadOnlyDetailDialog("Chi tiết vai trò", role.Name, "Chỉnh sửa");
        dialog.Section("Vai trò");
        dialog.Field("roleDetailName", "Tên vai trò", role.Name);
        dialog.Field("roleDetailType", "Loại", role.IsSystem ? "Vai trò hệ thống" : "Vai trò tùy chỉnh");
        dialog.Field("roleDetailCount", "Số nhân viên", role.EmployeeCount.ToString());
        var granted = permissions.Where(p => role.Permissions.Contains(p.Key, StringComparer.Ordinal)).ToArray();
        if (granted.Length == 0) dialog.Field("roleDetailPermissions", "Quyền được cấp", "Chưa được cấp quyền");
        foreach (var group in granted.GroupBy(p => p.Group).OrderBy(g => g.Key))
        {
            dialog.Section(group.Key);
            foreach (var permission in group.OrderBy(p => p.Label))
            {
                var flags = permission.AdminOnly ? "Chỉ Admin" : "";
                dialog.Field("roleDetailPermission" + permission.Key, permission.Label, string.IsNullOrEmpty(flags) ? permission.Description : flags + "\n" + permission.Description);
            }
        }
        return dialog.ShowDialog(this) == DialogResult.OK;
    }

    private void ShowCreate()
    {
        Clear(); Label("Vai trò mới bắt đầu chưa có quyền. Sau khi tạo, chọn quyền và lưu.");
        var name = TextField("newRoleName", "Tên vai trò");
        Button("saveNewRoleButton", "Tạo vai trò", async () =>
        {
            var role = await Api.SendAsync<RoleRow>(HttpMethod.Post, "api/v1/roles", new { name = name.Text, permissions = Array.Empty<string>() }, operationToken: LifetimeToken);
            selected = role; await LoadAsync(); Result(OperationResult.Success, "Đã tạo vai trò.");
        });
        Button("roleBackButton", "Quay lại", LoadAsync);
    }

    private async Task SaveAsync()
    {
        if (selected is null) return;
        permissionGrid.EndEdit();
        var keys = permissionGrid.Rows.Cast<DataGridViewRow>().SelectMany(r => r.Cells.Cast<DataGridViewCell>()).Where(c => c.Tag is PermissionRow && c.Value is true).Select(c => ((PermissionRow)c.Tag!).Key).ToArray();
        if (permissionsOnly)
        {
            if (MessageBox.Show(this, $"Đổi quyền thực sự sẽ yêu cầu {selected.EmployeeCount} nhân viên đăng nhập lại. Tiếp tục?", "Lưu quyền", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            await MutateAsync(HttpMethod.Put, new { permissions = keys });
        }
        else await MutateAsync(HttpMethod.Put, new { name = roleName.Text });
    }

    private async Task DeleteAsync()
    {
        if (selected is null || selected.IsSystem) return;
        if (MessageBox.Show(this, $"Xóa vai trò {selected.Name}? Chỉ xóa được khi không còn nhân viên sử dụng.", "Xóa vai trò", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        await MutateAsync(HttpMethod.Delete, null);
    }

    private async Task MutateAsync(HttpMethod method, object? body)
    {
        if (selected is null) return;
        try { await Api.SendAsync<object>(method, $"api/v1/roles/{selected.Id}", body, selected.Revision, LifetimeToken); await LoadAsync(); Result(OperationResult.Success, method == HttpMethod.Delete ? "Đã xóa vai trò." : "Đã lưu vai trò và phân quyền."); }
        catch (EmployeeApiException e) when (e.Status == HttpStatusCode.Conflict && e.Code == "REVISION_CONFLICT")
        { Result(OperationResult.Conflict, "Vai trò đã được người khác sửa. Dữ liệu đang nhập được giữ; tải lại và đối chiếu trước khi lưu lại."); }
    }

    private sealed record RoleChoice(RoleRow Role, string Label);
}
