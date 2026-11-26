using System.Net;
using System.Text.Json.Nodes;

namespace Precine.Desktop;

internal sealed partial class EmployeeForm : Form
{
    private readonly CancellationTokenSource lifetime = new();
    private readonly EmployeeApi api;
    private readonly FlowLayoutPanel content = new BufferedFlowPanel() { Name = "contentPanel", AccessibleName = "contentPanel", Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(24) };
    private readonly Label status = new() { Name = "statusLabel", Dock = DockStyle.Bottom, Height = 58, Padding = new Padding(24, 8, 24, 8), ForeColor = Color.DarkRed };
    private FlowLayoutPanel? actionGroup;
    private bool busy;
    private EmployeeToken? session;
    private long currentId;
    private GridPagingState employeePaging => api.Tables.Employees.Paging;
    private readonly DesktopShell shell = new();
    private Panel? loginLayout;
    private int authHeight = 420;
    private ManagementForm? activePage;
    private Action? nextPage;
    private bool switchingPage;
    private readonly Label transition = new() { Name = "navigationLoading", Dock = DockStyle.Fill, BackColor = DesktopTheme.Background, ForeColor = DesktopTheme.Muted, Padding = new Padding(24), Text = "Đang tải trang…", Visible = false };
    private readonly Dictionary<string, Label> dashboardValues = new();
    private DataGridView? dashboardGrid;
    private bool resourcesDisposed;

    public EmployeeForm()
    {
        api = new EmployeeApi(lifetime.Token);
        api.SessionEnded += TableSessionEnded;
        Text = "Precine • Nhân viên";
        ClientSize = new Size(1440, 820);
        MinimumSize = new Size(1120, 720);
        Font = DesktopTheme.Body;
        BackColor = DesktopTheme.Background;
        ForeColor = DesktopTheme.Text;
        DesktopTheme.Status(status);
        content.BackColor = DesktopTheme.Background;
        content.ControlAdded += (_, e) => { DesktopTheme.Control(e.Control!); DesktopTheme.Fit(content); };
        content.SizeChanged += (_, _) => DesktopTheme.Fit(content);
        bool fittingGrid = false;
        content.Layout += (_, _) =>
        {
            if (fittingGrid) return;
            var grid = content.Controls.OfType<DataGridView>().FirstOrDefault();
            if (grid is null) return;
            fittingGrid = true;
            try
            {
                int used = content.Padding.Vertical + content.Controls.Cast<Control>().Where(c => c != grid).Sum(c => c.Height + c.Margin.Vertical);
                grid.Height = Math.Clamp(content.ClientSize.Height - used - 16, 200, 650);
            }
            finally { fittingGrid = false; }
        };
        StartPosition = FormStartPosition.CenterScreen;
        shell.Workspace.Controls.Add(content); shell.Workspace.Controls.Add(transition); Controls.Add(shell);
        Controls.Add(status);
        FormClosing += (_, e) =>
        {
            if (activePage is not null)
            {
                e.Cancel = true;
                SwitchPage(Close);
                return;
            }
            lifetime.Cancel();
        };
        FormClosed += (_, _) => EndEmployeeLifetime();
        Disposed += (_, _) => EndEmployeeLifetime();
        ShowLogin();
    }
    private void EndEmployeeLifetime()
    {
        if (resourcesDisposed) return;
        resourcesDisposed = true;
        api.SessionEnded -= TableSessionEnded;
        sessionNotice = null;
        employeeTableUpdate = employeeTableLayout = null;
        lifetime.Cancel(); api.Dispose(); lifetime.Dispose();
    }
    private void Clear(string heading)
    {
        if (content.Controls.OfType<DataGridView>().Any(x => x.Name == "employeeGrid")) api.Tables.Employees.ViewState = GridViewState.Capture(content);
        AcceptButton = null;
        actionGroup = null; dashboardValues.Clear(); dashboardGrid = null;
        while (content.Controls.Count > 0) content.Controls[0].Dispose();
        var title = DesktopTheme.Heading(heading); title.Name = "headingLabel";
        content.Controls.Add(title); title.ForeColor = DesktopTheme.Text; title.Margin = new Padding(0, 0, 0, 16);
    }
    private TextBox Field(string label, bool password = false, string? id = null)
    {
        var caption = new Label { Text = label, AutoSize = true, Font = DesktopTheme.Strong }; content.Controls.Add(caption); caption.ForeColor = DesktopTheme.Text;
        var input = new TextBox { Name = id ?? "textInput", AccessibleName = id ?? label, Width = 420, UseSystemPasswordChar = password, MaxLength = password ? 128 : 100, Margin = new Padding(0, 0, 0, 10) };
        content.Controls.Add(input);
        return input;
    }
    private Button Action(string label, Func<Task> action, Control? parent = null)
    {
        var button = new Button { Text = label, AutoSize = true, MinimumSize = new Size(140, 34), Margin = new Padding(0, 4, 12, 4) };
        button.Name = label switch
        {
            "Đăng nhập" => "loginButton", "Lưu mật khẩu" => "savePasswordButton", "Đăng xuất" => "logoutButton",
            "Đổi mật khẩu" => "changePasswordButton", "Quản trị nhân viên" => "manageEmployeesButton",
            "Tài khoản của tôi" => "employeeHomeButton", "Tạo nhân viên" => "newEmployeeButton", "Tải lại" => "refreshEmployeesButton",
            "Sửa vai trò / trạng thái" => "editEmployeeButton", "Reset mật khẩu" => "resetEmployeeButton",
            "Xem chi tiết" => "viewEmployeeDetailsButton",
            "Trang trước" => "previousPageButton", "Trang sau" => "nextPageButton", "Tạo tài khoản" => "createEmployeeButton",
            "Lưu thay đổi" => "saveEmployeeButton", "Lưu hồ sơ" => "saveProfileButton", "Tải lại hồ sơ" => "reloadProfileButton", _ => "backButton"
        };
        button.AccessibleName = button.Name;
        button.Enabled = button.Name switch
        {
            "newEmployeeButton" or "createEmployeeButton" => api.Can("employees.create"),
            "editEmployeeButton" or "saveEmployeeButton" => api.Can("employees.edit") || api.Can("employees.disable"),
            "resetEmployeeButton" => api.Can("employees.reset"),
            _ => button.Enabled
        };
        button.Click += async (_, _) => await RunAsync(action);
        DesktopTheme.Button(button, label is "Đăng nhập" or "Lưu mật khẩu" or "Tạo tài khoản" or "Lưu thay đổi", label.StartsWith("Reset"));
        (parent ?? actionGroup ?? content).Controls.Add(button);
        if (button.Name == "loginButton")
        {
            button.AutoSize = false; button.Font = DesktopTheme.Strong;
            DesktopTheme.Fit(content);
        }
        return button;
    }
    private OperationResult? outcome;
    private Action? sessionNotice;
    private void TableSessionEnded(EmployeeApiException error)
    {
        if (IsDisposed || Disposing || resourcesDisposed) return;
        outcome = null; nextPage = null; switchingPage = false;
        var expiredPage = activePage; activePage = null;
        expiredPage?.EndSessionFromShell();
        SignOut();
        transition.Visible = false; content.Visible = status.Visible = true;
        status.Text = "Vui lòng đăng nhập lại để tiếp tục.";
        var boundary = api.Tables.Token;
        if (error.Code == "PERMISSIONS_CHANGED") sessionNotice = () =>
        {
            if (!boundary.IsCancellationRequested && api.IsSessionEnded) PermissionChangeDialog.Show(this);
        };
        BeginInvoke((Action)TrySessionNotice);
    }
    private void TrySessionNotice()
    {
        if (IsDisposed || Disposing || busy || OwnedForms.Any(x => x.Visible)) return;
        var notice = sessionNotice; sessionNotice = null; notice?.Invoke();
    }
    private Action? employeeTableUpdate, employeeTableLayout;
    private void CompleteEmployeeTable()
    {
        var layout = employeeTableLayout; employeeTableLayout = null; layout?.Invoke();
        var update = employeeTableUpdate; employeeTableUpdate = null;
        if (!IsDisposed) update?.Invoke();
    }
    private void Result(string title, string message)
    {
        status.Text = message;
        var result = new OperationResult(title, message);
        if (busy) outcome = result;
        else result.Show(this);
    }
    private async Task RunAsync(Func<Task> action)
    {
        if (busy || IsDisposed || Disposing) return;
        var runSession = api.Tables.Token;
        outcome = null;
        busy = true;
        content.Enabled = false;
        UpdateNavigation();
        status.Text = "Đang xử lý…";
        try { await action(); }
        catch (EmployeeApiException error)
        {
            if (IsDisposed || Disposing) return;
            if (error.SessionHandled) { outcome = null; return; }
            if (error.Status == HttpStatusCode.Unauthorized && session is not null)
            { outcome = null; if (error.Code == "PERMISSIONS_CHANGED") PermissionChangeDialog.Show(this); SignOut(); status.Text = "Vui lòng đăng nhập lại để tiếp tục."; }
            else Result(OperationResult.TitleFor(error), error.Message);
        }
        catch (HttpRequestException) { if (!IsDisposed && !Disposing) Result(OperationResult.Error, "Không kết nối được API. Kiểm tra API đang chạy và PRECINE_API_URL."); }
        catch (OperationCanceledException) { if (!IsDisposed && !Disposing && !api.IsSessionEnded && !runSession.IsCancellationRequested) Result(OperationResult.Error, "Yêu cầu hết thời gian chờ. Kiểm tra kết nối và tải lại trước khi thử thao tác ghi."); }
        catch (ObjectDisposedException) when (IsDisposed || Disposing) { }
        catch (System.Text.Json.JsonException) { if (!IsDisposed && !Disposing) Result(OperationResult.Error, "API trả dữ liệu không hợp lệ. Kiểm tra phiên bản API."); }
        catch (Exception) { if (!IsDisposed && !Disposing) Result(OperationResult.Error, "Không xử lý được thao tác. Đóng thông báo và thử lại."); }
        finally { busy = false; if (!IsDisposed) { CompleteEmployeeTable(); if (activePage is null && content.Controls.Count > 0) { content.Visible = true; transition.Visible = false; } content.Enabled = true; UpdateNavigation(); TrySessionNotice(); } }
        var result = outcome; outcome = null;
        if (result is not null)
        {
            busy = true; UpdateNavigation();
            try { result.Show(this); }
            finally { busy = false; if (!IsDisposed) { CompleteEmployeeTable(); UpdateNavigation(); TrySessionNotice(); } }
        }
    }
    private void ShowLogin()
    {
        using var update = new PaintBatch(this);
        ShowAuthLayout();
        Clear("Đăng nhập Precine");
        content.Controls.Add(DesktopTheme.Note("Chào mừng trở lại. Bắt đầu ca làm việc của bạn."));
        var username = Field("Tên đăng nhập", id: "loginUsername");
        var password = Field("Mật khẩu", true, "loginPassword");
        var reveal = new CheckBox { Name = "showLoginPassword", Text = "Hiện mật khẩu", AutoSize = true, Font = DesktopTheme.Caption };
        reveal.CheckedChanged += (_, _) => password.UseSystemPasswordChar = !reveal.Checked; content.Controls.Add(reveal);
        var login = Action("Đăng nhập", async () =>
        {
            if (string.IsNullOrWhiteSpace(username.Text) || password.Text.Length == 0) { Result(OperationResult.Invalid, "Nhập tên đăng nhập và mật khẩu."); return; }
            session = await api.SendAsync<EmployeeToken>(HttpMethod.Post, "api/v1/auth/employees/login", new { username = username.Text, password = password.Text });
            if (session is null) { Result(OperationResult.Error, "API không trả phiên đăng nhập."); return; }
            api.SetToken(session.AccessToken);
            password.Clear();
            try
            {
                if (session.MustChangePassword) ShowPasswordChange(true);
                else await ShowHomeAsync();
                if (outcome is null) Result(OperationResult.Success, "Đăng nhập thành công.");
            }
            catch { if (!IsDisposed && !Disposing) SignOut(); throw; }
        });
        AcceptButton = login;
        content.Controls.Add(DesktopTheme.Note("Cần hỗ trợ tài khoản? Liên hệ quản trị viên."));
        username.Focus();
    }
    private void SignOut()
    {
        sessionNotice = null;
        employeeTableUpdate = employeeTableLayout = null;
        session = null;
        currentId = 0;
        api.SetToken(null);
        ShowLogin();
        api.Tables.Employees.ResetView();
    }
    private async Task LogoutAsync()
    {
        await api.SendAsync<object>(HttpMethod.Post, "api/v1/auth/logout");
        SignOut();
        Result(OperationResult.Success, "Đã đăng xuất.");
    }
    private void ShowPasswordChange(bool required)
    {
        using var update = new PaintBatch(this);
        ShowAuthLayout(true);
        AcceptButton = null;
        Clear(required ? "Đổi mật khẩu trước khi sử dụng" : "Đổi mật khẩu");
        var oldPassword = Field("Mật khẩu hiện tại", true, "oldPassword");
        var newPassword = Field("Mật khẩu mới (8–128 ký tự)", true, "newPassword");
        var confirm = Field("Nhập lại mật khẩu mới", true, "confirmPassword");
        Action("Lưu mật khẩu", async () =>
        {
            if (newPassword.Text.Length < 8 || string.IsNullOrWhiteSpace(newPassword.Text) || newPassword.Text != confirm.Text || newPassword.Text == oldPassword.Text)
            { Result(OperationResult.Invalid, "Mật khẩu mới phải khác mật khẩu cũ, đủ 8–128 ký tự và khớp xác nhận."); return; }
            await api.SendAsync<object>(HttpMethod.Post, "api/v1/auth/employees/change-password", new { oldPassword = oldPassword.Text, newPassword = newPassword.Text });
            SignOut();
            Result(OperationResult.Success, "Đổi mật khẩu thành công. Đăng nhập lại với mật khẩu mới.");
        });
        if (!required) Action("Quay lại", ShowHomeAsync);
        Action("Đăng xuất", LogoutAsync);
        status.Text = required ? "Tài khoản mới hoặc được reset phải đổi mật khẩu trước khi sử dụng." : "";
    }
    private async Task ShowHomeAsync()
    {
        var homeSession = api.Tables.Token;
        var profile = await api.SendAsync<EmployeeProfile>(HttpMethod.Get, "api/v1/auth/employees/me");
        homeSession.ThrowIfCancellationRequested();
        if (profile is null) return;
        RenderHome(profile);
        await LoadDashboardAsync(profile);
    }
    private void RenderHome(EmployeeProfile profile)
    {
        using var update = new PaintBatch(this);
        currentId = profile.Id;
        ShowWorkspace();
        Clear("Tổng quan vận hành");
        AcceptButton = null;
        api.SetPermissions(profile.Permissions ?? []);
        DisposeChildren(shell.Navigation); DisposeChildren(shell.Profile);
        shell.Profile.Controls.Add(new Label { Name = "profileLabel", Text = $"{profile.Username}  •  Vai trò: {profile.Role}", AutoSize = true, MaximumSize = new Size(205, 0), ForeColor = Color.White, Font = DesktopTheme.Caption });
        NavigationAction("myProfileButton", "Tài khoản của tôi", "\uE77B", ShowOwnProfileAsync, true);
        NavigationAction("changePasswordButton", "Đổi mật khẩu", "\uE72E", () => { ShowPasswordChange(false); return Task.CompletedTask; }, true);
        NavigationAction("logoutButton", "Đăng xuất", "\uE8AC", LogoutAsync, true);
        if (profile.Has("dashboard.view"))
        { shell.Group("Không gian làm việc"); NavigationAction("profileButton", "Tổng quan", "\uE80F", ShowHomeAsync); }
        if (profile.Has("employees.view") || profile.Has("roles.manage") || profile.Has("rooms.view"))
        {
            shell.Group("Quản trị");
            if (profile.Has("employees.view")) NavigationAction("manageEmployeesButton", "Nhân viên", "\uE716", async () => { shell.Active("manageEmployeesButton", "Quản trị / Nhân viên"); await ShowEmployeesAsync(); });
            if (profile.Has("roles.manage"))
            {
                ManagementAction("manageRolesButton", "Quản lý vai trò", () => new RoleManagementForm(api));

            }
            if (profile.Has("permissions.manage")) ManagementAction("managePermissionsButton", "Phân quyền", () => new RoleManagementForm(api, true));
            if (profile.Has("rooms.view")) ManagementAction("manageRoomsButton", "Phòng chiếu", () => new CatalogManagementForm(api, true));
        }
        if (new[] { "movies.view", "showtimes.view", "pricing.view", "promotions.view", "food.view", "genres.view", "reports.view" }.Any(profile.Has))
        {
            shell.Group("Danh mục & kinh doanh");
            if (profile.Has("movies.view")) ManagementAction("manageMoviesButton", "Phim & thể loại", () => new CatalogManagementForm(api, false));
            if (profile.Has("genres.view")) ManagementAction("manageGenresButton", "Thể loại phim", () => new CatalogManagementForm(api, false, true));
            if (profile.Has("showtimes.view")) ManagementAction("manageShowtimesButton", "Lịch chiếu", () => new SchedulingManagementForm(api));
            if (profile.Has("pricing.view")) ManagementAction("managePricingButton", "Giá & phụ thu", () => new PricingManagementForm(api));
            if (profile.Has("promotions.view")) ManagementAction("managePromotionsButton", "Khuyến mãi", () => new PromotionManagementForm(api));
            if (profile.Has("food.view")) ManagementAction("manageFoodButton", "Đồ ăn & thức uống", () => new FoodManagementForm(api));
            if (profile.Has("reports.view")) ManagementAction("revenueReportsButton", "Báo cáo doanh thu", () => new RevenueReportForm(api));
        }
        if (profile.Has("counter.view"))
        {
            shell.Group("Bán hàng tại quầy");
            ManagementAction("counterSaleButton", "Bán vé tại quầy", () => new CounterSaleForm(api));
        }
        if (profile.Has("sales.view") || profile.Has("glass.view") || profile.Has("glass.returns.view")) shell.Group("Giao dịch & vận hành");
        if (profile.Has("sales.view")) ManagementAction("saleHistoryButton", "Lịch sử giao dịch", () => new SaleHistoryForm(api, profile.Has("sales.print")));
        if (profile.Has("glass.view")) ManagementAction("manageGlassesButton", "Kho kính / hoàn trả", () => new GlassManagementForm(api, profile.Has("glass.adjust"), profile.Has("glass.return"), profile.Has("glass.receive")));
        if (profile.Has("glass.returns.view")) ManagementAction("manageGlassReturnsButton", "Hoàn kính", () => new GlassManagementForm(api, profile.Has("glass.adjust"), profile.Has("glass.return"), profile.Has("glass.receive"), true));
        shell.Active("profileButton", "Không gian làm việc / Tổng quan");
        BuildDashboard(profile);
        status.Text = "Đăng nhập thành công.";
    }
    private void Group(string title)
    {
        var label = DesktopTheme.Note(title); label.Font = DesktopTheme.Section; label.Margin = new Padding(0, 16, 0, 8);
        content.Controls.Add(label);
        actionGroup = DesktopTheme.Toolbar(); content.Controls.Add(actionGroup); DesktopTheme.Fit(content);
    }
    private void ManagementAction(string id, string label, Func<ManagementForm> create)
    {
        var glyph = id switch { "manageMoviesButton" => "\uE8B2", "manageShowtimesButton" => "\uE787", "manageRoomsButton" => "\uE80A", "managePricingButton" => "\uE8D4", "managePromotionsButton" => "\uE8EC", "manageFoodButton" => "\uED56", "revenueReportsButton" => "\uE9D2", "saleHistoryButton" => "\uE8A7", "manageGlassesButton" => "\uEA16", _ => "\uE719" };
        NavigationAction(id, label, glyph, () =>
        {
            ShowManagedPage(create(), id, label);
            return Task.CompletedTask;
        });
    }
    private static void DisposeChildren(Control parent)
    { while (parent.Controls.Count > 0) parent.Controls[0].Dispose(); }
    private void ShowAuthLayout(bool password = false)
    {
        authHeight = password ? 530 : 420;
        shell.Visible = false; status.Visible = true;
        DisposeChildren(shell.Navigation); DisposeChildren(shell.Profile);
        if (loginLayout is not null) { loginLayout.Controls.Find("authSide", true).FirstOrDefault()?.PerformLayout(); return; }
        content.Parent?.Controls.Remove(content);
        loginLayout = new Panel { Dock = DockStyle.Fill, BackColor = DesktopTheme.Background };
        Controls.Add(loginLayout); loginLayout.BringToFront();
        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42)); split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58)); loginLayout.Controls.Add(split);
        var brand = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = DesktopTheme.Sidebar, Padding = new Padding(40, 32, 40, 24), ColumnCount = 1, RowCount = 4, Margin = Padding.Empty };
        brand.RowStyles.Add(new RowStyle(SizeType.Absolute, 54)); brand.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); brand.RowStyles.Add(new RowStyle(SizeType.Absolute, 120)); brand.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        brand.Controls.Add(new Label { Text = "PRECINE / WORKSPACE", ForeColor = Color.White, Font = DesktopTheme.Section, AutoSize = true }, 0, 0);
        brand.Controls.Add(new CinemaMark { Dock = DockStyle.Fill }, 0, 1);
        brand.Controls.Add(new Label { Text = "Một không gian.\nToàn bộ vận hành rạp.", ForeColor = Color.White, Font = DesktopTheme.Title, Dock = DockStyle.Fill }, 0, 2);
        brand.Controls.Add(new Label { Text = "PRECINE • CINEMA MANAGEMENT", ForeColor = Color.FromArgb(152, 175, 193), Font = DesktopTheme.Caption, Dock = DockStyle.Fill }, 0, 3);
        split.Controls.Add(brand, 0, 0);
        var right = new Panel { Name = "authSide", Dock = DockStyle.Fill, Margin = Padding.Empty }; split.Controls.Add(right, 1, 0);
        var card = new Panel { BackColor = DesktopTheme.Surface, Width = 470, Height = 540 }; right.Controls.Add(card);
        right.Layout += (_, _) =>
        {
            card.Size = new Size(Math.Min(470, Math.Max(300, right.ClientSize.Width - 40)), Math.Min(authHeight, Math.Max(360, right.ClientSize.Height - 48)));
            card.Location = new Point((right.ClientSize.Width - card.Width) / 2, (right.ClientSize.Height - card.Height) / 2);
        };
        content.BackColor = DesktopTheme.Surface; content.Padding = new Padding(30); content.Dock = DockStyle.Fill; card.Controls.Add(content);
        right.PerformLayout();
    }
    private void ShowWorkspace()
    {
        content.Parent?.Controls.Remove(content);
        if (loginLayout is not null) { loginLayout.Dispose(); loginLayout = null; }
        shell.Visible = true; status.Visible = true; content.Visible = true;
        content.BackColor = DesktopTheme.Background; content.Padding = new Padding(24); shell.Workspace.Controls.Add(content); content.BringToFront();
    }
    private void UpdateNavigation()
    {
        shell.Navigation.Enabled = shell.Profile.Enabled = !busy && !switchingPage && !(activePage?.IsBusy ?? false);
    }
    private void NavigationAction(string id, string text, string glyph, Func<Task> action, bool profile = false)
    {
        var button = new Button { Name = id, AccessibleName = text, Text = text };
        DesktopTheme.Button(button); shell.Add(button, glyph);
        if (profile) shell.Profile.Controls.Add(button);
        button.Click += (_, _) => SwitchPage(() =>
        {
            content.Visible = false;
            transition.Visible = true; transition.BringToFront();
            Clear("Đang tải trang…");
            content.Controls.Add(DesktopTheme.Note("Đang tải dữ liệu từ hệ thống…"));
            Action("Thử lại", action);
            _ = RunAsync(action);
        });
    }
    private void SwitchPage(Action next)
    {
        if (busy || switchingPage || (activePage?.IsBusy ?? false)) return;
        if (activePage is null) { next(); return; }
        // Close, never Dispose: Counter releases holds asynchronously; Glass may veto pending commands.
        var closing = activePage;
        nextPage = next; closing.Close();
        if (!switchingPage && !closing.IsDisposed && !closing.ClosingAsynchronously) nextPage = null;
    }
    private void ShowManagedPage(ManagementForm pageForm, string id, string label)
    {
        var pageSession = api.Tables.Token;
        var pageActorToken = api.AccessToken;
        activePage = pageForm; content.Visible = false; status.Visible = false;
        pageForm.TopLevel = false; pageForm.FormBorderStyle = FormBorderStyle.None; pageForm.MinimumSize = Size.Empty; pageForm.Dock = DockStyle.Fill;
        shell.Workspace.Controls.Add(pageForm); pageForm.BringToFront(); shell.Active(id, label);
        EventHandler busyChanged = (_, _) => UpdateNavigation();
        pageForm.BusyChanged += busyChanged;
        FormClosedEventHandler closed = null!;
        closed = (_, _) =>
        {
            pageForm.FormClosed -= closed;
            pageForm.BusyChanged -= busyChanged;
            if (!ReferenceEquals(activePage, pageForm)) return;
            // Cover the workspace before the closed child is removed; never expose the old home.
            switchingPage = true;
            transition.Visible = true; transition.BringToFront();
            var expired = pageForm.SessionExpired;
            BeginInvoke(() =>
            {
                if (IsDisposed || Disposing) return;
                if (!ReferenceEquals(activePage, pageForm)) return;
                if (pageSession.IsCancellationRequested && api.AccessToken != pageActorToken)
                {
                    activePage = null; nextPage = null; switchingPage = false; transition.Visible = false;
                    return;
                }
                activePage = null;
                var next = nextPage; nextPage = null;
                if (!pageForm.IsDisposed) pageForm.Dispose();
                switchingPage = false;
                status.Visible = true;
                Clear("Đang tải trang…");
                content.Controls.Add(DesktopTheme.Note("Đang tải dữ liệu từ hệ thống…"));
                Action("Thử lại", ShowHomeAsync);
                if (expired) { SignOut(); transition.Visible = false; content.Visible = true; status.Text = "Quyền của bạn đã thay đổi, vui lòng đăng nhập lại"; }
                else if (next is not null) next();
                else { _ = RunAsync(ShowHomeAsync); }
                UpdateNavigation();
            });
        };
        pageForm.FormClosed += closed;
        pageForm.Show(); transition.Visible = false; UpdateNavigation();
    }
    private void BuildDashboard(EmployeeProfile profile)
    {
        dashboardValues.Clear();
        if (!profile.Has("dashboard.view")) { content.Controls.Add(DesktopTheme.Note("Chọn chức năng được cấp quyền từ menu bên trái.")); return; }
        content.Controls.Add(DesktopTheme.Note($"{DateTime.UtcNow.AddHours(7):dd/MM/yyyy} • Rạp Precine • {profile.Role}"));
        var dashboard = new TableLayoutPanel { Name = "dashboardLayout", Width = 1100, Height = Math.Max(340, content.ClientSize.Height - 170), ColumnCount = 2, RowCount = 2, Margin = Padding.Empty };
        dashboard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 70)); dashboard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30)); dashboard.RowStyles.Add(new RowStyle(SizeType.Absolute, 132)); dashboard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        content.Controls.Add(dashboard);
        var cards = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, 0, 0, 16) };
        cards.SizeChanged += (_, _) =>
        {
            int columns = cards.ClientSize.Width >= 940 ? 4 : 2;
            dashboard.RowStyles[0].Height = columns == 4 ? 132 : 248;
            foreach (Control card in cards.Controls) { card.Width = Math.Max(160, (cards.ClientSize.Width - 12 * columns) / columns); card.Height = 116; }
        };
        dashboard.Controls.Add(cards, 0, 0); dashboard.SetColumnSpan(cards, 2);
        var definitions = profile.Has("counter.sell") ? new[] { ("account", "Tài khoản", profile.Username), ("role", "Vai trò", "Nhân viên quầy"), ("stock", "Kính sẵn sàng", "Chưa tải"), ("sales", "Giao dịch trong hệ thống", "Chưa tải") } : new[] { ("revenue", "Doanh thu hôm nay", "Chưa tải"), ("tickets", "Vé đã thanh toán", "Chưa tải"), ("movies", "Phim trong danh mục", "Chưa tải"), ("stock", "Kính sẵn sàng", "Chưa tải") };
        definitions = definitions.Where(d => d.Item1 switch { "stock" => profile.Has("glass.view"), "sales" => profile.Has("sales.view"), "revenue" or "tickets" => profile.Has("reports.view"), "movies" => profile.Has("movies.manage"), _ => true }).ToArray();
        if (definitions.Length == 0) definitions = [("account", "Tài khoản", profile.Username), ("role", "Vai trò", profile.RoleName ?? profile.Role)];
        for (int i = 0; i < definitions.Length; i++)
        {
            var (key, title, initial) = definitions[i];
            var card = DesktopTheme.MetricCard(title, "dashboard" + key, initial);
            cards.Controls.Add(card); dashboardValues[key] = card.Controls.OfType<Label>().Single(l => l.Name == "dashboard" + key);
        }
        var list = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = DesktopTheme.Surface, Padding = new Padding(16), ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 0, 14, 0) };
        list.RowStyles.Add(new RowStyle(SizeType.Absolute, 36)); list.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); dashboard.Controls.Add(list, 0, 1);
        list.Controls.Add(new Label { Text = profile.Has("counter.sell") ? "Giao dịch gần đây" : "Lịch chiếu • Trang gần nhất", Font = DesktopTheme.Section, Dock = DockStyle.Fill }, 0, 0);
        dashboardGrid = new BufferedGrid { Name = "dashboardGrid", Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };
        foreach (var name in profile.Has("counter.sell") ? new[] { "Giao dịch", "Thời điểm", "Kênh", "Tổng tiền" } : new[] { "movieTitle", "Phòng", "Bắt đầu", "Định dạng" }) dashboardGrid.Columns.Add(name, name == "movieTitle" ? "Phim" : name);
        DesktopTheme.Grid(dashboardGrid); list.Controls.Add(dashboardGrid, 0, 1);
        dashboardGrid.Columns[0].FillWeight = profile.Has("counter.sell") ? 90 : 180;
        dashboardGrid.Columns[1].FillWeight = profile.Has("counter.sell") ? 160 : 60;
        dashboardGrid.Columns[2].FillWeight = profile.Has("counter.sell") ? 70 : 160;
        dashboardGrid.Columns[profile.Has("counter.sell") ? 1 : 2].MinimumWidth = 160;
        dashboardGrid.Columns[3].FillWeight = 85;
        if (profile.Has("counter.sell")) dashboardGrid.Columns[3].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        var info = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = DesktopTheme.Surface, Padding = new Padding(16), FlowDirection = FlowDirection.TopDown, WrapContents = false };
        dashboard.Controls.Add(info, 1, 1);
        info.Controls.Add(new Label { Text = "Vận hành trong ngày", AutoSize = true, Font = DesktopTheme.Section, Margin = new Padding(0, 0, 0, 16) });
        var context = DesktopTheme.Note("Dùng menu bên trái để quản lý từng nghiệp vụ. Số liệu lấy từ API theo quyền tài khoản; doanh thu theo ngày thanh toán.");
        info.Controls.Add(context); info.SizeChanged += (_, _) => context.MaximumSize = new Size(Math.Max(160, info.ClientSize.Width - 32), 0);
        Action("Tải lại tổng quan", () => LoadDashboardAsync(profile), info).Name = "reloadDashboardButton";
        var target = shell.Navigation.Controls.OfType<Button>().FirstOrDefault(b => b.Name != "profileButton");
        var quick = new Button { Name = "dashboardQuickAction", Text = target is null ? "Chưa có chức năng khác" : target.Text + " →", Enabled = target is not null };
        DesktopTheme.Button(quick, true); info.Controls.Add(quick);
        quick.Click += (_, _) => target?.PerformClick();
        DesktopTheme.Fit(content);
        cards.PerformLayout(); content.AutoScrollPosition = Point.Empty;
    }
    private async Task LoadDashboardAsync(EmployeeProfile profile)
    {
        if (!profile.Has("dashboard.view")) return;
        var dashboardSession = api.Tables.Token;
        try
        {
            string Number(JsonNode? data, string field) => (data?[field]?.GetValue<long>() ?? throw new System.Text.Json.JsonException("Missing dashboard count")).ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN"));
            string Money(JsonNode? data, string field) => (data?[field]?.GetValue<decimal>() ?? throw new System.Text.Json.JsonException("Missing dashboard amount")).ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")) + " ₫";
            if (!profile.Has("counter.sell"))
            {
                if (profile.Has("reports.view"))
                {
                var date = DateTime.UtcNow.AddHours(7).ToString("yyyy-MM-dd");
                var report = await api.SendAsync<JsonNode>(HttpMethod.Get, $"api/v1/reports/revenue?period=Day&date={date}&channel=All&mode=Total");
                dashboardSession.ThrowIfCancellationRequested();
                dashboardValues["revenue"].Text = Money(report, "totalRevenue"); dashboardValues["tickets"].Text = Number(report, "ticketCount");
                }
                if (profile.Has("movies.manage"))
                {
                var movies = await api.SendAsync<JsonNode>(HttpMethod.Get, "api/v1/movies?page=1&pageSize=20"); dashboardSession.ThrowIfCancellationRequested(); dashboardValues["movies"].Text = Number(movies, "total");
                }
                if (profile.Has("showtimes.manage"))
                {
                var shows = await api.SendAsync<JsonNode>(HttpMethod.Get, "api/v1/showtimes?page=1&pageSize=20");
                dashboardSession.ThrowIfCancellationRequested();
                dashboardGrid!.Rows.Clear();
                foreach (var row in (shows?["items"] as JsonArray ?? []).Take(8))
                {
                    string time = DateTimeOffset.TryParse(row?["startsAtUtc"]?.ToString(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var utc) ? utc.UtcDateTime.AddHours(7).ToString("dd/MM HH:mm") : "—";
                    dashboardGrid.Rows.Add(row?["movieTitle"]?.ToString() ?? "—", row?["roomName"]?.ToString() ?? "—", time, row?["formatCode"]?.ToString() ?? "—");
                }
                }
            }
            else if (profile.Has("sales.view"))
            {
                var sales = await api.SendAsync<JsonNode>(HttpMethod.Get, "api/v1/booking/sales?page=1&pageSize=20"); dashboardSession.ThrowIfCancellationRequested(); dashboardValues["sales"].Text = Number(sales, "totalCount"); dashboardGrid!.Rows.Clear();
                foreach (var row in (sales?["items"] as JsonArray ?? []).Take(8))
                {
                    string time = DateTimeOffset.TryParse(row?["completedAtUtc"]?.ToString(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var utc) ? utc.UtcDateTime.AddHours(7).ToString("dd/MM HH:mm") : "—";
                    dashboardGrid.Rows.Add(row?["id"]?.ToString() ?? "—", time, row?["channel"]?.ToString() ?? "—", Money(row, "total"));
                }
            }
            if (profile.Has("glass.view")) { var stock = await api.SendAsync<JsonNode>(HttpMethod.Get, "api/v1/glasses/stock"); dashboardSession.ThrowIfCancellationRequested(); dashboardValues["stock"].Text = Number(stock, "readyCount"); }
            DesktopTheme.Grid(dashboardGrid!); status.Text = "Đã tải tổng quan từ hệ thống.";
        }
        catch (Exception error) when (error is EmployeeApiException or HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            if (IsDisposed || Disposing || dashboardSession.IsCancellationRequested) return;
            if (error is EmployeeApiException { Status: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden }) throw;
            if (!IsDisposed) Result(OperationResult.Error, "Chưa tải đủ tổng quan. Kiểm tra kết nối và dùng Tải lại tổng quan.");
        }
    }
    private Task ShowEmployeesAsync()
    {
        var snapshot = api.Tables.Employees.Data;
        RenderEmployees(snapshot ?? new EmployeePage(0, 1, 100, []));
        var marker = content.Controls.OfType<DataGridView>().Single(x => x.Name == "employeeGrid");
        status.Text = snapshot is null ? "Đang tải dữ liệu…" : "Đang cập nhật dữ liệu…";
        _ = RefreshEmployeesAsync(marker, true);
        return Task.CompletedTask;
    }
    private async Task RefreshEmployeesAsync(Control marker, bool background)
    {
        var token = api.Tables.Token;
        try
        {
            var data = await api.Tables.Employees.Refresh(LoadEmployeesAsync, token, () => !IsDisposed && !marker.IsDisposed);
            if (IsDisposed || marker.IsDisposed || token.IsCancellationRequested) return;
            void Apply() { if (!marker.IsDisposed && !token.IsCancellationRequested) RenderEmployees(data); }
            if (busy) employeeTableUpdate = Apply; else Apply();
        }
        catch (EmployeeApiException error) when (error.Status == HttpStatusCode.Unauthorized)
        {
            if (error.SessionHandled || IsDisposed || Disposing) return;
            outcome = null;
            if (error.Code == "PERMISSIONS_CHANGED") PermissionChangeDialog.Show(this);
            SignOut(); status.Text = "Vui lòng đăng nhập lại để tiếp tục.";
        }
        catch (Exception error) when (error is EmployeeApiException or HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            if (IsDisposed || marker.IsDisposed || token.IsCancellationRequested) return;
            status.Text = api.Tables.Employees.Data is null ? "Chưa tải được dữ liệu. Bấm Tải lại để thử lại." : "Chưa cập nhật được dữ liệu. Đang xem dữ liệu đã tải trước đó.";
            if (!background) Result(error is EmployeeApiException e ? OperationResult.TitleFor(e) : OperationResult.Error, status.Text);
        }
    }
    private async Task<EmployeePage> LoadEmployeesAsync(CancellationToken token)
    {
        var items = new List<EmployeeRow>();
        int? expectedTotal = null;
        for (int requestedPage = 1; ; requestedPage++)
        {
            var result = await api.SendAsync<EmployeePage>(HttpMethod.Get, $"api/v1/employees?page={requestedPage}&pageSize=100", operationToken: token);
            if (result is null || result.Total < 0 || result.Items is null || result.Items.Any(x => x is null || x.Id <= 0)) throw new System.Text.Json.JsonException("Invalid employee page");
            expectedTotal ??= result.Total;
            if (expectedTotal != result.Total) throw new System.Text.Json.JsonException("Inconsistent employee total");
            items.AddRange(result.Items);
            if (items.Count == result.Total) break;
            if (items.Count > result.Total) throw new System.Text.Json.JsonException("Invalid employee total");
            if (result.Items.Count == 0) throw new System.Text.Json.JsonException("Incomplete employee page");
        }
        return new EmployeePage(items.Count, 1, 100, items);
    }
    private void RenderEmployees(EmployeePage result)
    {
        int page = employeePaging.Page, pageSize = employeePaging.PageSize;
        var token = api.Tables.Token;
        var restore = content.Controls.OfType<DataGridView>().Any(x => x.Name == "employeeGrid") ? GridViewState.Capture(content) : api.Tables.Employees.ViewState;
        using var update = new PaintBatch(this);
        shell.Active("manageEmployeesButton", "Quản trị / Nhân viên");
        Clear("Quản trị tài khoản nhân viên");
        var navigation = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        content.Controls.Add(navigation);
        Action("Tài khoản của tôi", ShowOwnProfileAsync, navigation);
        Action("Tạo nhân viên", ShowCreateAsync, navigation);
        Action("Tải lại", () => RefreshEmployeesAsync(gridMarker(), false), navigation);
        Control gridMarker() => content.Controls.OfType<DataGridView>().Single(x => x.Name == "employeeGrid");
        var grid = new BufferedGrid
        {
            Name = "employeeGrid", AccessibleName = "employeeGrid",
            Width = 930, Height = 330, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, AutoGenerateColumns = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, RowHeadersVisible = false,
            DataSource = result.Items
        };
        foreach (var (property, title) in new[] { ("Id", "ID"), ("Username", "Tên đăng nhập"), ("FullName", "Họ và tên"), ("Email", "Email liên hệ"), ("PhoneNumber", "Số điện thoại"), ("Role", "Vai trò"), ("IsActive", "Đang hoạt động"), ("MustChangePassword", "Phải đổi mật khẩu"), ("Revision", "Phiên bản") })
            grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = property, HeaderText = title });
        DesktopTheme.Grid(grid);
        content.Controls.Add(grid);
        var search = new TextBox { Name = "employeeSearch", AccessibleName = "Tìm nhân viên trong trang", PlaceholderText = "Tìm tên đăng nhập / họ tên / vai trò trong trang…", Width = 640 };
        content.Controls.Add(search); content.Controls.SetChildIndex(search, 1);
        var count = DesktopTheme.Note(""); count.Name = "gridResultCount"; content.Controls.Add(count);
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        content.Controls.Add(actions);
        EmployeeRow? Selected() => grid.CurrentRow?.DataBoundItem as EmployeeRow;
        EmployeeRow? SelectedDetail() => grid.CurrentRow is { Selected: true, DataBoundItem: EmployeeRow employee } ? employee : null;
        Task ViewSelectedEmployee() => SelectedDetail() is { } employee ? ViewEmployeeDetailsAsync(employee) : Task.CompletedTask;
        var details = Action("Xem chi tiết", ViewSelectedEmployee, actions);
        details.AccessibleName = "Xem chi tiết nhân viên";
        details.Click += (_, _) => { if (!details.IsDisposed && !busy) details.Focus(); };
        void UpdateDetailsAction() => details.Enabled = SelectedDetail() is not null;
        grid.SelectionChanged += (_, _) => UpdateDetailsAction();
        grid.CurrentCellChanged += (_, _) => UpdateDetailsAction();
        UpdateDetailsAction();
        grid.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.RowIndex >= grid.Rows.Count || busy) return;
            grid.CurrentCell = grid.Rows[e.RowIndex].Cells[e.ColumnIndex]; grid.Rows[e.RowIndex].Selected = true;
            await RunAsync(ViewSelectedEmployee);
            if (!grid.IsDisposed && !busy) grid.Focus();
        };
        Action("Sửa vai trò / trạng thái", async () =>
        {
            if (Selected() is { } employee) await ShowEditAsync(employee);
            else Result(OperationResult.Invalid, "Chọn một nhân viên.");
        }, actions);
        Action("Reset mật khẩu", async () =>
        {
            if (Selected() is not { } employee) { Result(OperationResult.Invalid, "Chọn một nhân viên."); return; }
            await ResetEmployeeAsync(employee);
        }, actions);
        var pager = new GridPager(grid, "employee", api.Tables.Employees.Paging);
        content.Controls.Add(pager); pager.ConnectSearch(search); pager.ConnectResultCount(count);
        void Restore()
        {
            if (grid.IsDisposed || token.IsCancellationRequested) return;
            content.PerformLayout(); pager.RestorePosition(page, pageSize); restore?.Invoke(content);
        }
        if (busy) employeeTableLayout = Restore; else Restore();
        status.Text = "Chọn nhân viên để sửa hoặc reset. Thao tác sửa sẽ thu hồi các phiên đăng nhập của nhân viên đó.";
    }
    private ComboBox RoleField(List<RoleRow> roles, long selected)
    {
        content.Controls.Add(new Label { Text = "Vai trò", AutoSize = true });
        var role = new ComboBox { Name = "employeeRole", AccessibleName = "employeeRole", Width = 420, DropDownStyle = ComboBoxStyle.DropDownList };
        role.DisplayMember = nameof(RoleRow.Name);
        role.Items.AddRange(roles.Cast<object>().ToArray());
        role.SelectedItem = roles.FirstOrDefault(x => x.Id == selected) ?? roles.FirstOrDefault();
        content.Controls.Add(role);
        return role;
    }
    private async Task ShowCreateAsync()
    {
        var roles = await api.SendAsync<List<RoleRow>>(HttpMethod.Get, "api/v1/roles/options") ?? [];
        using var update = new PaintBatch(this);
        shell.Active("manageEmployeesButton", "Quản trị / Nhân viên / Tạo mới");
        Clear("Tạo tài khoản nhân viên");
        var username = Field("Tên đăng nhập (không chứa khoảng trắng)", id: "employeeUsername");
        var readProfile = ProfileFields(creating: true);
        var role = RoleField(roles, 3);
        content.Controls.Add(new Label { Text = "Mật khẩu mặc định: Cine@123456. Bắt buộc đổi khi đăng nhập lần đầu.", AutoSize = true });
        Group("Thao tác tài khoản");
        Action("Tạo tài khoản", async () =>
        {
            if (string.IsNullOrWhiteSpace(username.Text) || username.Text.Any(char.IsWhiteSpace)) { Result(OperationResult.Invalid, "Tên đăng nhập không được trống hoặc chứa khoảng trắng."); return; }
            if (role.SelectedItem is not RoleRow selected) { Result(OperationResult.Invalid, "Chọn vai trò."); return; }
            var profile = readProfile(); if (profile is null) return;
            await api.SendAsync<EmployeeRow>(HttpMethod.Post, "api/v1/employees", new { username = username.Text, roleId = selected.Id,
                profile.FullName, profile.Email, profile.PhoneNumber, profile.DateOfBirth, profile.Address });
            employeePaging.Page = 1;
            await ShowEmployeesAsync();
            Result(OperationResult.Success, "Đã tạo tài khoản. Mật khẩu ban đầu: Cine@123456.");
        });
        Action("Quay lại", ShowEmployeesAsync);
    }
    private async Task ShowEditAsync(EmployeeRow employee)
    {
        var roles = await api.SendAsync<List<RoleRow>>(HttpMethod.Get, "api/v1/roles/options") ?? [];
        using var update = new PaintBatch(this);
        shell.Active("manageEmployeesButton", "Quản trị / Nhân viên / Sửa tài khoản");
        Clear($"Sửa tài khoản: {employee.Username}");
        var readProfile = ProfileFields(employee.FullName, employee.Email, employee.PhoneNumber, employee.DateOfBirth, employee.Address);
        var role = RoleField(roles, employee.RoleId);
        var active = new CheckBox { Name = "employeeActive", AccessibleName = "employeeActive", Text = "Tài khoản đang hoạt động", Checked = employee.IsActive, AutoSize = true };
        role.Enabled = api.Can("employees.edit"); active.Enabled = api.Can("employees.disable");
        content.Controls.Add(active);
        if (employee.Id == currentId)
        { role.Enabled = false; active.Enabled = false; content.Controls.Add(new Label { Text = "Không được tự đổi vai trò hoặc vô hiệu hóa chính mình.", AutoSize = true }); }
        Group("Thao tác tài khoản");
        Action("Lưu thay đổi", async () =>
        {
            if (role.SelectedItem is not RoleRow selected) { Result(OperationResult.Invalid, "Chọn vai trò."); return; }
            var profile = api.Can("employees.edit") ? readProfile() : null; if (api.Can("employees.edit") && profile is null) return;
            await api.SendAsync<object>(HttpMethod.Patch, $"api/v1/employees/{employee.Id}", new { roleId = api.Can("employees.edit") ? (long?)selected.Id : null, isActive = api.Can("employees.disable") ? (bool?)active.Checked : null,
                profile, employee.ProfileRevision }, employee.Revision);
            if (employee.Id == currentId) { SignOut(); Result(OperationResult.Success, "Tài khoản đã thay đổi. Đăng nhập lại."); return; }
            await ShowEmployeesAsync();
            Result(OperationResult.Success, "Đã cập nhật tài khoản.");
        });
        Action("Quay lại / tải mới", ShowEmployeesAsync);
    }
}
