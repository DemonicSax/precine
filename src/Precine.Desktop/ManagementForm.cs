using System.Net;
using System.Text.Json.Nodes;

namespace Precine.Desktop;

internal abstract class ManagementForm : Form
{
    protected readonly EmployeeApi Api;
    protected FlowLayoutPanel Content = new BufferedFlowPanel() { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(18) };
    protected readonly Label Status = new() { Name = "managementStatus", Dock = DockStyle.Bottom, Height = 70, ForeColor = Color.DarkRed, Padding = new Padding(18, 5, 18, 5) };
    private FlowLayoutPanel? toolbar, fields, paging;
    private TableLayoutPanel? lastField;
    private FlowLayoutPanel? headerActions;
    private FlowLayoutPanel? previousContent;
    private bool lifetimeEnded;
    private bool arranging;
    private bool actionsDisabled;
    protected bool busy;
    private readonly Dictionary<string, GridPagingState> gridPaging = new();
    internal bool IsBusy => busy;
    internal virtual bool ClosingAsynchronously => false;
    internal event EventHandler? BusyChanged;
    protected void DisableActions() { actionsDisabled = true; if (toolbar is not null) toolbar.Enabled = false; }
    protected virtual bool SearchableGrids => true;
    protected virtual bool StretchGrids => true;
    protected virtual bool StickyActions => false;
    protected virtual bool DisableContentWhileBusy => true;
    protected virtual int FieldColumns => 2;
    protected virtual string? PermissionArea => null;
    private readonly CancellationTokenSource closed = new();
    protected readonly CancellationToken LifetimeToken;
    public bool SessionExpired { get; private set; }
    protected void MarkExpired() => SessionExpired = true;
    protected void ExpireTableSession(EmployeeApiException error)
    {
        if (error.SessionHandled) { EndSessionFromShell(); return; }
        if (SessionExpired || IsDisposed || Disposing) return;
        SessionExpired = true; results.Clear(); Api.Tables.Clear();
        if (error.Code == "PERMISSIONS_CHANGED") PermissionChangeDialog.Show(this);
        Close();
    }
    internal void EndSessionFromShell()
    {
        SessionExpired = true; results.Clear(); tableUpdate = tableLayout = null;
        if (!IsDisposed && !Disposing) Close();
    }
    protected virtual void CaptureTableView() { }
    private Action? tableUpdate, tableLayout;
    protected void ApplyTableUpdate(Action update) { if (busy) tableUpdate = update; else update(); }
    protected void RestoreTableLayout(Action restore) { if (previousContent is not null) tableLayout = restore; else restore(); }
    private void CompleteTableView()
    {
        CommitContent();
        var layout = tableLayout; tableLayout = null; layout?.Invoke();
        var update = tableUpdate; tableUpdate = null;
        if (!IsDisposed && !SessionExpired) update?.Invoke();
    }
    protected ManagementForm(EmployeeApi api, string title)
    {
        LifetimeToken = closed.Token;
        Api = api; Text = title; Font = DesktopTheme.Body; ClientSize = new Size(1240, 800); MinimumSize = new Size(1000, 700);
        BackColor = DesktopTheme.Background; ForeColor = DesktopTheme.Text;
        Content.BackColor = DesktopTheme.Background; Content.Padding = new Padding(24);
        DesktopTheme.Status(Status);
        ConfigureContent();
        StartPosition = FormStartPosition.CenterParent; Controls.Add(Content); Controls.Add(Status);
        Clear();
        FormClosed += (_, _) => EndLifetime();
        Disposed += (_, _) => EndLifetime();
    }
    private void EndLifetime()
    {
        if (lifetimeEnded) return;
        lifetimeEnded = true;
        CaptureTableView();
        results.Clear();
        tableUpdate = tableLayout = null;
        closed.Cancel(); closed.Dispose();
    }
    private void ConfigureContent()
    {
        Content.ControlAdded += (_, e) => { DesktopTheme.Control(e.Control!); ArrangePage(); };
        Content.SizeChanged += (_, _) => ArrangePage();
        Content.Layout += (_, _) => ArrangePage();
    }
    protected void Clear()
    {
        CaptureTableView();
        // Keep the current surface painted while the replacement is built, including across awaits.
        if (busy)
        {
            if (previousContent is null) previousContent = Content;
            else Content.Dispose();
            Content = new BufferedFlowPanel { Dock = DockStyle.Fill, AutoScroll = true,
                FlowDirection = FlowDirection.TopDown, WrapContents = false,
                Padding = new Padding(24), BackColor = DesktopTheme.Background, Visible = false,
                Size = previousContent.Size, Enabled = false };
            ConfigureContent();
            Content.SuspendLayout();
            Controls.Add(Content);
        }
        if (toolbar?.Parent == this) toolbar?.Dispose();
        toolbar = fields = paging = headerActions = null; lastField = null;
        while (Content.Controls.Count > 0) Content.Controls[0].Dispose();
        var heading = DesktopTheme.Heading(Text.Replace("Precine • ", "")); heading.Name = "pageHeading";
        var header = new TableLayoutPanel { Name = "pageHeader", Width = 1100, Height = 62, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 0, 0, 12) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65)); header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
        heading.Dock = DockStyle.Fill; heading.AutoSize = false; heading.Margin = Padding.Empty;
        header.Controls.Add(heading, 0, 0);
        headerActions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = true, Padding = new Padding(0, 4, 0, 0) };
        header.Controls.Add(headerActions, 1, 0); Content.Controls.Add(header);
    }
    private void ArrangePage()
    {
        if (arranging || IsDisposed || previousContent is not null) return;
        arranging = true;
        try
        {
            DesktopTheme.Fit(Content);
            var grids = Content.Controls.OfType<DataGridView>().ToArray();
            if (!StretchGrids || grids.Length == 0) return;
            int used = Content.Padding.Vertical + Content.Controls.Cast<Control>().Where(c => c is not DataGridView).Sum(c => c.Height + c.Margin.Vertical);
            int height = Math.Clamp((Content.ClientSize.Height - used - 12) / grids.Length, 180, 650);
            foreach (var grid in grids) if (grid.Height != height) grid.Height = height;
        }
        finally { arranging = false; }
    }
    protected void Field(string label, Control control, string? description = null)
    {
        if (fields is null)
        {
            fields = DesktopTheme.Toolbar(); fields.BackColor = DesktopTheme.Background;
            fields.Name = "editorFields";
            if (previousContent is not null) fields.SuspendLayout();
            fields.MaximumSize = new Size(Content.ClientSize.Width, int.MaxValue);
            var group = fields;
            group.SizeChanged += (_, _) =>
            {
                // Use the page width, not the AutoSize group's preferred width.
                var available = Math.Max(240, Content.ClientSize.Width - Content.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 8);
                var width = Math.Max(FieldColumns >= 4 ? 200 : 240, (available - 12 * FieldColumns) / FieldColumns);
                foreach (Control card in group.Controls)
                {
                    if (card.MinimumSize.Width != width) card.MinimumSize = new Size(width, 0);
                    if (card.Width != width) card.Width = width;
                    foreach (var text in card.Controls.OfType<Label>())
                        if (text.MaximumSize.Width != width - 24) text.MaximumSize = new Size(width - 24, 0);
                    foreach (Control input in card.Controls.Cast<Control>().Where(x => x is not System.Windows.Forms.Label))
                    {
                        if (input.AutoSize) continue;
                        if (input.MaximumSize.Width != width - 24) input.MaximumSize = new Size(width - 24, int.MaxValue);
                        if (input.Width != width - 24) input.Width = width - 24;
                    }
                }
            };
            Content.Controls.Add(fields);
        }
        var card = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, RowCount = 2, Width = Math.Max(FieldColumns >= 4 ? 200 : 240, (fields.Width - 12 * FieldColumns) / FieldColumns), Padding = new Padding(12), Margin = new Padding(0, 0, 12, 12), BackColor = DesktopTheme.Surface };
        card.SuspendLayout();
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.MinimumSize = new Size(card.Width, 0);
        var caption = DesktopTheme.Note(description is null ? label : description + "\n" + label); caption.Margin = new Padding(0, 0, 0, 8); caption.MaximumSize = new Size(440, 0);
        card.Controls.Add(caption, 0, 0); DesktopTheme.Control(control); control.Dock = DockStyle.Top; control.Margin = Padding.Empty;
        control.Font = DesktopTheme.Body;
        control.MinimumSize = new Size(0, control.PreferredSize.Height);
        card.RowStyles[1] = new RowStyle(SizeType.Absolute, Math.Max(40, control.Height));
        control.MaximumSize = new Size(card.Width - 24, int.MaxValue); control.Width = card.Width - 24;
        card.Controls.Add(control, 0, 1); fields.Controls.Add(card); lastField = card;
        if (previousContent is null) { card.ResumeLayout(true); DesktopTheme.Fit(Content); }
    }
    private sealed class OperationState(bool background)
    {
        internal readonly bool Background = background;
        internal bool Finished;
        internal OperationResult? Result;
    }
    private readonly AsyncLocal<OperationState?> operation = new();
    private readonly Queue<OperationResult> results = new();
    private bool showingResults;
    protected void Result(string title, string message)
    {
        if (IsDisposed || Disposing || SessionExpired) return;
        Status.Text = message;
        var result = new OperationResult(title, message);
        // Async reads retain their own execution context, even after their caller has finished.
        if (operation.Value is { } state)
        {
            if (state.Background) return;
            if (!state.Finished) { state.Result = result; return; }
        }
        results.Enqueue(result);
        ShowResults();
    }
    private void ShowResults()
    {
        if (busy || showingResults || IsDisposed || Disposing || SessionExpired) return;
        showingResults = busy = true;
        BusyChanged?.Invoke(this, EventArgs.Empty);
        try
        {
            while (results.Count > 0 && !IsDisposed && !Disposing && !SessionExpired)
                results.Dequeue().Show(this);
        }
        finally { showingResults = busy = false; if (!IsDisposed) { CompleteTableView(); BusyChanged?.Invoke(this, EventArgs.Empty); } }
    }
    protected Task Run(Func<Task> action) => RunOperation(action, false);
    protected Task RunBackground(Func<Task> action) => RunOperation(action, true);
    private async Task RunOperation(Func<Task> action, bool background)
    {
        if (busy || IsDisposed) return;
        var previous = operation.Value;
        var state = new OperationState(background);
        operation.Value = state;
        busy = true; if (DisableContentWhileBusy) Content.Enabled = false; if (toolbar is not null) toolbar.Enabled = false; BusyChanged?.Invoke(this, EventArgs.Empty); Status.ForeColor = DesktopTheme.Muted; Status.Text = "Đang xử lý…";
        try { await action(); }
        catch (EmployeeApiException e) { if (!IsDisposed) { Status.ForeColor = DesktopTheme.Error; Status.Text = e.Message; if (e.Status == HttpStatusCode.Unauthorized) { state.Result = null; results.Clear(); if (e.Code == "PERMISSIONS_CHANGED") PermissionChangeDialog.Show(this); SessionExpired = true; Close(); } else Result(OperationResult.TitleFor(e), Status.Text); } }
        catch (HttpRequestException) { if (!IsDisposed) { Status.ForeColor = DesktopTheme.Error; Result(OperationResult.Error, "Không kết nối được API. Kiểm tra kết nối rồi tải lại."); } }
        catch (OperationCanceledException) { if (!IsDisposed) { Status.ForeColor = DesktopTheme.Warning; Result(OperationResult.Error, "Yêu cầu hết thời gian chờ; tải lại trước khi thử ghi lần nữa."); } }
        catch (ObjectDisposedException) when (IsDisposed || Disposing) { }
        catch (IOException) { if (!IsDisposed && !Disposing) Result(OperationResult.Error, "Không đọc được tệp ảnh. Kiểm tra quyền truy cập và chọn lại tệp."); }
        catch (System.Drawing.Printing.InvalidPrinterException) { if (!IsDisposed) Result(OperationResult.Error, "Chưa có máy in khả dụng. Kiểm tra cấu hình máy in trên Windows rồi thử lại."); }
        catch (System.Text.Json.JsonException) { if (!IsDisposed) Result(OperationResult.Error, "Dữ liệu API không đúng phiên bản."); }
        catch (Exception) { if (!IsDisposed && !Disposing) Result(OperationResult.Error, "Không xử lý được thao tác. Đóng thông báo và thử lại."); }
        finally { state.Finished = true; operation.Value = previous; busy = false; if (!IsDisposed) { if (Status.Text == "Đang xử lý…") Status.Text = ""; CompleteTableView(); Content.Enabled = !actionsDisabled; if (toolbar is not null) toolbar.Enabled = !actionsDisabled; BusyChanged?.Invoke(this, EventArgs.Empty); } }
        if (!background && !SessionExpired && state.Result is not null) results.Enqueue(state.Result);
        ShowResults();
    }
    private void CommitContent()
    {
        if (previousContent is null) return;
        var old = previousContent;
        previousContent = null;
        try
        {
            DesktopTheme.Fit(Content);
            foreach (var group in Content.Controls.OfType<FlowLayoutPanel>().Where(x => x.Name == "editorFields"))
            {
                foreach (Control card in group.Controls) card.ResumeLayout(true);
                group.ResumeLayout(true);
            }
            Content.ResumeLayout(true);
            ArrangePage();
            GridViewState.Restore(old, Content);
            Content.Visible = true;
            Content.BringToFront();
        }
        finally { old.Dispose(); }
    }
    protected async Task<JsonNode?> Request(HttpMethod method, string path, object? body = null, long? revision = null)
    {
        var token = LifetimeToken;
        token.ThrowIfCancellationRequested();
        var result = await Api.SendAsync<JsonNode>(method, "api/v1/" + path, body, revision, token);
        token.ThrowIfCancellationRequested(); return result;
    }
    protected async Task<JsonNode?> AllPages(string path, string totalField = "total")
    {
        JsonNode? first = null;
        var all = new JsonArray();
        for (int page = 1; ; page++)
        {
            var data = await Request(HttpMethod.Get, path + (path.Contains('?') ? "&" : "?") + $"page={page}&pageSize=100");
            first ??= data;
            var rows = Rows(data);
            foreach (var row in rows) all.Add(row?.DeepClone());
            if (all.Count >= N(data, totalField)) break;
            if (rows.Count == 0) throw new System.Text.Json.JsonException("Incomplete paged response");
        }
        if (first is not null) first["items"] = all;
        return first;
    }
    protected GridPager Paging(DataGridView grid, string prefix, GridPagingState? tableState = null, JsonArray? pageRows = null, Action<string, double>? measure = null)
    {
        if (!gridPaging.TryGetValue(prefix, out var state)) gridPaging[prefix] = state = new GridPagingState();
        state = tableState ?? state;
        var pager = new GridPager(grid, prefix, state, pageRows, measure);
        Content.Controls.Add(pager);
        if (Content.Controls.Find("gridSearch0", true).FirstOrDefault() is TextBox search) pager.ConnectSearch(search);
        if (Content.Controls.Find("gridResultCount", true).FirstOrDefault() is Label count) pager.ConnectResultCount(count);
        ArrangePage();
        return pager;
    }
    protected Button Button(string id, string text, Func<Task> action)
    {
        var button = new Button { Name = id, AccessibleName = text, Text = text, AutoSize = true, MinimumSize = new Size(140, 36) };
        var area = id.Contains("Genre", StringComparison.Ordinal) ? "genres" : PermissionArea;
        if (area is not null)
        {
            if (id.StartsWith("new", StringComparison.Ordinal)) button.Enabled = Api.Can(area + ".create");
            else if (id.StartsWith("edit", StringComparison.Ordinal)) button.Enabled = Api.Can(area + ".edit");
            else if (id.StartsWith("delete", StringComparison.Ordinal)) button.Enabled = Api.Can(area + ".delete");
            else if (id.StartsWith("save", StringComparison.Ordinal)) button.Enabled = Api.Can(area + ".create") || Api.Can(area + ".edit");
        }
        DesktopTheme.Button(button, id.StartsWith("new", StringComparison.OrdinalIgnoreCase) || id.StartsWith("save", StringComparison.OrdinalIgnoreCase) || id is "collectPaymentButton" or "assignSaleTypesButton" or "viewRevenueReportButton" or "glassPrepareReturnButton" or "glassConfirmButton", id.Contains("delete", StringComparison.OrdinalIgnoreCase));
        button.Click += async (_, _) => await Run(action);
        if ((id.StartsWith("new", StringComparison.OrdinalIgnoreCase) || id.StartsWith("save", StringComparison.OrdinalIgnoreCase)) && headerActions is not null)
            headerActions.Controls.Add(button);
        else if (id.Contains("Previous", StringComparison.OrdinalIgnoreCase) || id.Contains("Next", StringComparison.OrdinalIgnoreCase))
        {
            if (paging is null) { paging = DesktopTheme.Toolbar(); Content.Controls.Add(paging); }
            paging.Controls.Add(button);
        }
        else if ((id.StartsWith("minusSaleFood") || id.StartsWith("plusSaleFood") || id.StartsWith("minusSaleCount") || id.StartsWith("plusSaleCount")) && lastField is not null)
        {
            var stepper = lastField.Controls.OfType<FlowLayoutPanel>().FirstOrDefault();
            if (stepper is null) { stepper = DesktopTheme.Toolbar(); stepper.Margin = new Padding(0, 8, 0, 0); lastField.Controls.Add(stepper, 0, 2); }
            button.Text = id.StartsWith("minus") ? "−" : "+";
            button.MinimumSize = new Size(60, 36); button.Padding = new Padding(8, 0, 8, 0);
            stepper.Controls.Add(button);
        }
        else
        {
            if (toolbar is null)
            {
                toolbar = DesktopTheme.Toolbar(); toolbar.Enabled = !busy && !actionsDisabled;
                if (StickyActions) { toolbar.Dock = DockStyle.Bottom; toolbar.Padding = new Padding(24, 8, 16, 0); toolbar.BackColor = DesktopTheme.Surface; Controls.Add(toolbar); }
                else
                {
                    Content.Controls.Add(toolbar);
                    Control? search = Content.Controls.OfType<TextBox>().FirstOrDefault(b => b.Name.StartsWith("gridSearch"));
                    search ??= Content.Controls.Find("pageFilters", false).FirstOrDefault();
                    Content.Controls.SetChildIndex(toolbar, search is null ? Math.Min(2, Content.Controls.Count - 1) : Content.Controls.GetChildIndex(search) + 1);
                }
            }
            toolbar.Controls.Add(button);
        }
        ArrangePage(); return button;
    }
    protected void Label(string text)
    {
        fields = null; lastField = null;
        var label = DesktopTheme.Note(text);
        if (text.StartsWith("Trang ", StringComparison.Ordinal) && paging is not null) { label.Margin = new Padding(8, 8, 8, 0); paging.Controls.Add(label); }
        else { Content.Controls.Add(label); label.Margin = new Padding(0, 0, 0, 12); }
    }
    protected void PrepareLoading(Func<Task> reload)
    {
        Label("Dữ liệu được tải từ hệ thống • Có thể tải lại nếu kết nối gián đoạn.");
        Button("initialRetryButton", "Tải lại / thử lại", reload);
        Status.Text = "Đang chuẩn bị dữ liệu…";
    }
    protected Label Summary(string id, string text)
    {
        var label = new Label { Name = id, AccessibleName = text, AutoSize = true, Text = text, Font = DesktopTheme.Section, BackColor = DesktopTheme.Surface, Padding = new Padding(16) };
        Content.Controls.Add(label); label.ForeColor = DesktopTheme.Text; label.Margin = new Padding(0, 8, 0, 16);
        return label;
    }
    protected void ActiveAction(string id)
    {
        if (Content.Controls.Find(id, true).FirstOrDefault() is Button button)
        {
            button.BackColor = DesktopTheme.Primary; button.ForeColor = Color.White;
            button.AccessibleName = "Đang xem: " + button.Text;
        }
    }
    protected TextBox TextField(string id, string label, string value = "", bool multiline = false)
    {
        var box = new TextBox { Name = id, AccessibleName = label, Text = value, Width = 600, Multiline = multiline, Height = multiline ? 75 : 28, MaxLength = multiline ? 6000 : 1000 }; Field(label, box); return box;
    }
    protected NumericUpDown Number(string id, string label, decimal value, decimal max = 1000000000, int decimals = 0, string? description = null)
    {
        var number = new NumericUpDown { Name = id, AccessibleName = label, Width = 260, Maximum = max, DecimalPlaces = decimals, Value = Math.Clamp(value, 0, max), ThousandsSeparator = true }; Field(label, number, description); return number;
    }
    protected DateTimePicker DateField(string id, string label, DateTime value, bool time = false)
    {
        var picker = new DateTimePicker { Name = id, AccessibleName = label, Width = 300, Format = DateTimePickerFormat.Custom, CustomFormat = time ? "dd/MM/yyyy HH:mm" : "dd/MM/yyyy", Value = value }; Field(label, picker); return picker;
    }
    protected ComboBox Select(string id, string label, IEnumerable<(string Value, string Label)> values, string? selected = null)
    {
        var box = new ComboBox { Name = id, AccessibleName = label, Width = 600, DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = nameof(Choice.Label), ValueMember = nameof(Choice.Value) };
        Field(label, box);
        SetChoices(box, values.Select(x => new Choice(x.Value, x.Label)).ToList(), selected); return box;
    }
    protected static string? SelectedValue(ComboBox box) => (box.SelectedItem as Choice)?.Value;
    protected static void SetChoices(ComboBox box, List<Choice> choices, string? preferred = null)
    {
        box.BindingContext ??= new BindingContext();
        box.DataSource = choices;
        var index = preferred is null ? -1 : choices.FindIndex(x => x.Value == preferred);
        box.SelectedIndex = index >= 0 ? index : choices.Count > 0 ? 0 : -1;
    }
    protected CheckedListBox Checks(string id, string label, IEnumerable<(string Value, string Label)> values, IEnumerable<string> selected)
    {
        var box = new CheckedListBox { Name = id, AccessibleName = label, Width = 600, Height = 110, CheckOnClick = true, DisplayMember = nameof(Choice.Label) };
        var chosen = selected.ToHashSet(); foreach (var item in values) box.Items.Add(new Choice(item.Value, item.Label), chosen.Contains(item.Value)); Field(label, box); return box;
    }
    protected static string[] Chosen(CheckedListBox box) => box.CheckedItems.Cast<Choice>().Select(x => x.Value).ToArray();
    protected DataGridView Grid(JsonArray rows, params (string Field, string Title)[] columns)
        => CreateGrid(rows, false, columns);
    protected DataGridView PagedGrid(JsonArray rows, params (string Field, string Title)[] columns)
        => CreateGrid(rows, true, columns);
    private DataGridView CreateGrid(JsonArray rows, bool paged, (string Field, string Title)[] columns)
    {
        fields = null; lastField = null;
        var grid = new BufferedGrid { Name = "managementGrid", Width = 990, Height = 310, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };
        foreach (var (field, title) in columns) grid.Columns.Add(field, title);
        foreach (var row in rows.OfType<JsonObject>()) { var index = grid.Rows.Add(columns.Select(x => Display(row[x.Field])).ToArray()); grid.Rows[index].Tag = row; }
        DesktopTheme.Grid(grid);
        grid.CellFormatting += (_, e) =>
        {
            var field = grid.Columns[e.ColumnIndex].Name;
            if (e.Value is not string value) return;
            if (field.EndsWith("Utc", StringComparison.Ordinal) && DateTimeOffset.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var instant))
            { e.Value = instant.ToOffset(TimeSpan.FromHours(7)).ToString("dd/MM/yyyy HH:mm"); e.FormattingApplied = true; }
            else if (field is "startDate" or "endDate" or "startsOn" or "endsOn" && DateOnly.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date))
            { e.Value = date.ToString("dd/MM/yyyy"); e.FormattingApplied = true; }
            else if (grid.Columns[e.ColumnIndex].DefaultCellStyle.Alignment == DataGridViewContentAlignment.MiddleRight && decimal.TryParse(value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var number))
            { e.Value = number.ToString("#,##0.####", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")); e.FormattingApplied = true; }
        };
        var filter = new TextBox { Name = "gridSearch" + Content.Controls.OfType<DataGridView>().Count(), AccessibleName = "Tìm trong trang đang hiển thị", PlaceholderText = "Tìm trong trang đang hiển thị…", Width = 640 };
        if (SearchableGrids) Content.Controls.Add(filter); else filter.Dispose();
        Content.Controls.Add(grid);
        var count = DesktopTheme.Note(rows.Count == 0 ? "Không có dữ liệu • Tải lại hoặc điều chỉnh bộ lọc để tiếp tục." : $"{grid.Rows.Count} dòng trong trang • Chọn một dòng để thao tác");
        count.Name = "gridResultCount";
        if (SearchableGrids || rows.Count == 0) Content.Controls.Add(count); else count.Dispose();
        if (SearchableGrids && !paged) filter.TextChanged += (_, _) =>
        {
            // Local display filter only: request payloads, snapshots and paging stay unchanged.
            grid.CurrentCell = null;
            foreach (DataGridViewRow row in grid.Rows)
                row.Visible = row.Cells.Cast<DataGridViewCell>().Any(cell => (cell.FormattedValue?.ToString() ?? "").Contains(filter.Text.Trim(), StringComparison.CurrentCultureIgnoreCase));
            var visible = grid.Rows.Cast<DataGridViewRow>().Where(row => row.Visible).ToList();
            if (visible.Count > 0) grid.CurrentCell = visible[0].Cells[0];
            count.Text = visible.Count == 0 ? "Không tìm thấy trong trang này • Xóa từ khóa hoặc chuyển trang." : $"Hiển thị {visible.Count}/{grid.Rows.Count} dòng trong trang";
            count.AccessibleName = count.Text;
        };
        return grid;
    }
    protected static JsonObject? Selected(DataGridView grid) => grid.CurrentRow?.Tag as JsonObject;
    protected static string S(JsonNode? node, string field) => node?[field]?.ToString() ?? "";
    protected static decimal N(JsonNode? node, string field, decimal fallback = 0) => decimal.TryParse(S(node, field), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : fallback;
    protected static long Id(JsonNode? node) => (long)N(node, "id");
    protected static long Revision(JsonNode? node) => (long)N(node, "revision");
    protected static JsonArray Rows(JsonNode? node) => node as JsonArray ?? node?["items"] as JsonArray ?? new JsonArray();
    protected static DateTime LocalNow => DateTime.UtcNow.AddHours(7);
    protected static DateTime LocalTime(JsonNode? node, string field) => DateTimeOffset.TryParse(S(node, field), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var parsed) ? parsed.UtcDateTime.AddHours(7) : LocalNow;
    protected static string DisplayTime(JsonNode? node, string field) => string.IsNullOrEmpty(S(node, field)) ? "—" : LocalTime(node, field).ToString("dd/MM/yyyy HH:mm");
    protected static string Utc(DateTime local) => DateTime.SpecifyKind(local.AddHours(-7), DateTimeKind.Utc).ToString("O");
    protected async Task Delete(string path, JsonObject row, Func<Task> reload)
    {
        if (MessageBox.Show(this, "Xóa mục đang chọn? Hệ thống sẽ kiểm tra lịch/vé/ghế giữ trước khi xóa.", "Xác nhận", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) { Status.Text = "Đã bỏ qua."; return; }
        await Request(HttpMethod.Delete, path + "/" + Id(row), revision: Revision(row)); await reload(); Result(OperationResult.Success, "Đã xóa.");
    }
    private static string Display(JsonNode? value) => value is JsonArray array ? string.Join(", ", array.Select(x => x is JsonObject ? S(x, "name") : x?.ToString())) : value?.ToString() ?? "";
    protected sealed record Choice(string Value, string Label);
}

