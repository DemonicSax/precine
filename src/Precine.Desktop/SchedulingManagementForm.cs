using System.Diagnostics;
using System.Net;
using System.Text.Json.Nodes;

namespace Precine.Desktop;

internal sealed class SchedulingManagementForm : ManagementForm
{
    internal Action<string, double>? ListMeasure = null;
    private JsonNode? renderedList;
    private const string ListHint = "Suất có vé/ghế giữ không được sửa/xóa; khoảng đệm 20 phút và năng lực kính do server kiểm tra.";
    private DataGridView? listGrid;
    private CancellationToken listSession;
    protected override string? PermissionArea => "showtimes";
    public SchedulingManagementForm(EmployeeApi api) : base(api, "Precine • Lịch chiếu") { PrepareLoading(LoadAsync); Shown += async (_, _) => await Run(LoadAsync); }
    private Task LoadAsync()
    {
        listSession = Api.Tables.Token;
        RenderList(Api.Tables.Showtimes.Data);
        var marker = listGrid!;
        Status.Text = Api.Tables.Showtimes.Data is null ? "Đang tải dữ liệu…" : "Đang cập nhật dữ liệu…";
        _ = RefreshListAsync(marker, true);
        return Task.CompletedTask;
    }
    private async Task RefreshListAsync(Control marker, bool background)
    {
        var token = Api.Tables.Token;
        try
        {
            long readStart = Stopwatch.GetTimestamp();
            var data = await Api.Tables.Showtimes.Refresh(ct => SessionTables.Pages(Api, "showtimes", ct, "total", (phase, ms) => ListMeasure?.Invoke(phase, ms)), token, () => !IsDisposed && !marker.IsDisposed);
            ListMeasure?.Invoke("load-parse-aggregate", Stopwatch.GetElapsedTime(readStart).TotalMilliseconds);
            if (IsDisposed || marker.IsDisposed || token.IsCancellationRequested) return;
            ApplyTableUpdate(() =>
            {
                if (marker.IsDisposed || token.IsCancellationRequested) return;
                long applyStart = Stopwatch.GetTimestamp();
                long compareStart = Stopwatch.GetTimestamp();
                bool same = JsonNode.DeepEquals(renderedList, data);
                ListMeasure?.Invoke("compare", Stopwatch.GetElapsedTime(compareStart).TotalMilliseconds);
                if (same && listGrid is { IsDisposed: false } && listGrid.Parent == Content) Status.Text = ListHint;
                else if (listGrid is { IsDisposed: false, Tag: GridPager pager } && listGrid.Parent == Content)
                {
                    pager.ReplaceRows(Rows(data)); renderedList = data; Status.Text = ListHint;
                }
                else RenderList(data);
                ListMeasure?.Invoke("snapshot-apply", Stopwatch.GetElapsedTime(applyStart).TotalMilliseconds);
            });
        }
        catch (EmployeeApiException e) when (e.Status == HttpStatusCode.Unauthorized) { ExpireTableSession(e); }
        catch (Exception e) when (e is EmployeeApiException or HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            if (IsDisposed || marker.IsDisposed || token.IsCancellationRequested) return;
            Status.Text = Api.Tables.Showtimes.Data is null ? "Chưa tải được dữ liệu. Bấm Tải lại để thử lại." : "Chưa cập nhật được dữ liệu. Đang xem dữ liệu đã tải trước đó.";
            if (!background) Result(e is EmployeeApiException error ? OperationResult.TitleFor(error) : OperationResult.Error, Status.Text);
        }
    }
    private void RenderList(JsonNode? data)
    {
        long renderStart = Stopwatch.GetTimestamp();
        var snapshot = Api.Tables.Showtimes;
        int page = snapshot.Paging.Page, pageSize = snapshot.Paging.PageSize;
        var restore = listGrid is { IsDisposed: false } && listGrid.Parent == Content ? GridViewState.Capture(Content) : snapshot.ViewState;
        long clearStart = Stopwatch.GetTimestamp();
        Clear(); Label("Suất chiếu");
        ListMeasure?.Invoke("clear", Stopwatch.GetElapsedTime(clearStart).TotalMilliseconds);
        long gridStart = Stopwatch.GetTimestamp();
        var grid = PagedGrid(new JsonArray(), ("id", "ID"), ("movieTitle", "Phim"), ("roomName", "Phòng"), ("formatCode", "Định dạng"), ("startsAtUtc", "Bắt đầu"), ("endsAtUtc", "Kết thúc"), ("state", "Trạng thái"), ("isOpenForSale", "Mở bán"));
        ListMeasure?.Invoke("grid", Stopwatch.GetElapsedTime(gridStart).TotalMilliseconds);
        listGrid = grid;
        JsonObject? SelectedDetail() => grid.CurrentRow is { Selected: true, Tag: JsonObject row } ? row : null;
        Task ViewSelectedShowtime() => SelectedDetail() is { } row ? ViewDetails(row) : Task.CompletedTask;
        var details = Button("viewShowtimeDetailsButton", "Xem chi tiết", ViewSelectedShowtime);
        details.Click += (_, _) => { if (!details.IsDisposed && !busy) details.Focus(); };
        void UpdateDetailsAction() => details.Enabled = SelectedDetail() is not null;
        grid.SelectionChanged += (_, _) => UpdateDetailsAction();
        grid.CurrentCellChanged += (_, _) => UpdateDetailsAction();
        UpdateDetailsAction();
        grid.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.RowIndex >= grid.Rows.Count || busy) return;
            grid.CurrentCell = grid.Rows[e.RowIndex].Cells[e.ColumnIndex]; grid.Rows[e.RowIndex].Selected = true;
            await Run(ViewSelectedShowtime);
            if (!grid.IsDisposed && !busy) grid.Focus();
        };
        Button("newShowtimeButton", "Tạo suất", () => Edit(null));
        Button("editShowtimeButton", "Sửa suất", async () => { if (Selected(grid) is { } row) await Edit(row); else Result(OperationResult.Invalid, "Chọn một suất."); });
        Button("deleteShowtimeButton", "Xóa suất", async () => { if (Selected(grid) is { } row) await Delete("showtimes", row, LoadAsync); else Result(OperationResult.Invalid, "Chọn một suất."); });
        Button("quoteShowtimeButton", "Xem báo giá", () => { if (Selected(grid) is { } row) Quote(row); else Result(OperationResult.Invalid, "Chọn một suất."); return Task.CompletedTask; });
        long pagerStart = Stopwatch.GetTimestamp();
        var pager = Paging(grid, "showtime", snapshot.Paging, Rows(data), (phase, ms) => ListMeasure?.Invoke(phase, ms));
        ListMeasure?.Invoke("pager", Stopwatch.GetElapsedTime(pagerStart).TotalMilliseconds);
        Button("reloadShowtimeButton", "Tải lại", () => RefreshListAsync(grid, false));
        RestoreTableLayout(() => { if (!grid.IsDisposed && !listSession.IsCancellationRequested) { long layoutStart = Stopwatch.GetTimestamp(); Content.PerformLayout(); pager.RestorePosition(page, pageSize); restore?.Invoke(Content); ListMeasure?.Invoke("layout", Stopwatch.GetElapsedTime(layoutStart).TotalMilliseconds); } }); Status.Text = ListHint;
        renderedList = data;
        ListMeasure?.Invoke("render", Stopwatch.GetElapsedTime(renderStart).TotalMilliseconds);
    }
    private async Task ViewDetails(JsonObject row)
    {
        using var dialog = new ReadOnlyDetailDialog("Chi tiết suất chiếu", S(row, "movieTitle"), "Sửa suất");
        dialog.Section("Suất chiếu");
        dialog.Field("showtimeDetailMovie", "Phim", S(row, "movieTitle"));
        dialog.Field("showtimeDetailRoom", "Phòng", S(row, "roomName"));
        dialog.Field("showtimeDetailFormat", "Định dạng", S(row, "formatCode"));
        static string Time(string value) => DateTimeOffset.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var time)
            ? time.ToOffset(TimeSpan.FromHours(7)).ToString("dd/MM/yyyy HH:mm") : value;
        dialog.Field("showtimeDetailStart", "Bắt đầu", Time(S(row, "startsAtUtc")));
        dialog.Field("showtimeDetailEnd", "Kết thúc", Time(S(row, "endsAtUtc")));
        dialog.Field("showtimeDetailState", "Trạng thái", S(row, "state") switch { "Upcoming" => "Sắp chiếu", "Showing" => "Đang chiếu", "Ended" => "Đã kết thúc", var state => state });
        dialog.Field("showtimeDetailOpen", "Mở bán", S(row, "isOpenForSale").Equals("true", StringComparison.OrdinalIgnoreCase) ? "Mở bán" : "Đóng bán");
        if (dialog.ShowDialog(this) == DialogResult.OK) await Edit(row);
        else if (!IsDisposed && !listSession.IsCancellationRequested && listGrid is { IsDisposed: false } marker)
        {
            Status.Text = "Đang cập nhật dữ liệu…";
            _ = RefreshListAsync(marker, true);
        }
    }

    private async Task Edit(JsonObject? row)
    {
        var options = await Request(HttpMethod.Get, "showtimes/edit-options");
        var movies = Rows(options?["movies"]).OfType<JsonObject>().ToList();
        var rooms = Rows(options?["rooms"]).OfType<JsonObject>().ToList();
        Clear(); var movie = new ShowtimeMoviePicker(movies.Select(x => new ShowtimeMoviePicker.Movie(Id(x).ToString(), S(x, "title"))), row is null ? null : S(row, "movieId"));
        Field("Phim", movie);
        var room = Select("showtimeRoom", "Phòng tương thích", []);
        var format = Select("showtimeFormat", "Định dạng tương thích", []);
        void RefreshFormats()
        {
            var m = movies.SingleOrDefault(x => Id(x).ToString() == movie.SelectedId); var r = rooms.SingleOrDefault(x => Id(x).ToString() == SelectedValue(room));
            var mf = (m?["formats"] as JsonArray ?? []).Select(x => x!.ToString()); var rf = (r?["formats"] as JsonArray ?? []).Select(x => x!.ToString());
            SetChoices(format, mf.Intersect(rf).Select(x => new Choice(x, x)).ToList(), SelectedValue(format));
        }
        void RefreshRooms(string? preferred = null)
        {
            var selected = preferred ?? SelectedValue(room);
            var m = movies.SingleOrDefault(x => Id(x).ToString() == movie.SelectedId);
            var supported = (m?["formats"] as JsonArray ?? []).Select(x => x!.ToString()).ToHashSet();
            var compatible = rooms.Where(r => (r["formats"] as JsonArray ?? []).Any(x => x is not null && supported.Contains(x.ToString())))
                .Select(r => new Choice(Id(r).ToString(), S(r, "name"))).ToList();
            SetChoices(room, compatible, selected);
            RefreshFormats();
        }
        movie.SelectionChanged += (_, _) => RefreshRooms(); room.SelectedValueChanged += (_, _) => RefreshFormats();
        RefreshRooms(row is null ? null : S(row, "roomId")); if (row is not null) format.SelectedValue = S(row, "formatCode");
        var start = DateField("showtimeStart", "Giờ bắt đầu", row is null ? LocalNow.Date.AddDays(1).AddHours(10) : LocalTime(row, "startsAtUtc"), true);
        var preview = DesktopTheme.Note(""); preview.Name = "showtimeTimePreview"; preview.Margin = new Padding(0, 8, 0, 0);
        var startCard = (TableLayoutPanel)start.Parent!;
        startCard.RowCount = 3; startCard.RowStyles.Add(new RowStyle(SizeType.AutoSize)); startCard.Controls.Add(preview, 0, 2);
        void RefreshPreview()
        {
            var minutes = N(movies.SingleOrDefault(x => Id(x).ToString() == movie.SelectedId), "durationMinutes");
            if (minutes <= 0) { preview.Text = preview.AccessibleName = "Chọn phim có thời lượng để xem thời gian dự kiến."; return; }
            var end = start.Value.AddMinutes((double)minutes);
            preview.Text = preview.AccessibleName = $"Kết thúc dự kiến: {ScheduleTime(end, start.Value)} · Hết khoảng nghỉ: {ScheduleTime(end.AddMinutes(20), start.Value)}";
        }
        movie.SelectionChanged += (_, _) => RefreshPreview(); start.ValueChanged += (_, _) => RefreshPreview(); RefreshPreview();
        Button("saveShowtimeButton", "Lưu suất", async () =>
        {
            if (movie.SelectedId is null) { Result(OperationResult.Invalid, "Vui lòng chọn một phim trong danh sách."); return; }
            if (movie.SelectedId is not { } movieId || SelectedValue(room) is not { } roomId || SelectedValue(format) is not { } formatCode) { Result(OperationResult.Invalid, "Chọn phim, phòng và định dạng tương thích."); return; }
            await Request(row is null ? HttpMethod.Post : HttpMethod.Put, row is null ? "showtimes" : $"showtimes/{Id(row)}", new { movieId = long.Parse(movieId), roomId = long.Parse(roomId), formatCode, startsAtUtc = Utc(start.Value) }, row is null ? null : Revision(row)); await LoadAsync(); Result(OperationResult.Success, "Đã lưu suất.");
        }); Button("backShowtimeButton", "Quay lại", LoadAsync);
        await ShowRoomScheduleAsync(room, start, row);
    }

    private Action? saveRoomView;
    protected override void CaptureTableView()
    {
        saveRoomView?.Invoke();
        if (!listSession.IsCancellationRequested && listGrid is { IsDisposed: false } && listGrid.Parent == Content)
            Api.Tables.Showtimes.ViewState = GridViewState.Capture(Content);
    }
    private Task ShowRoomScheduleAsync(ComboBox room, DateTimePicker start, JsonObject? editing)
    {
        var title = Summary("roomScheduleTitle", "Lịch phòng");
        var host = new TableLayoutPanel { Name = "roomSchedulePanel", Width = 990, Height = 280, ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 0, 0, 12) };
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        host.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        host.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Content.Controls.Add(host);
        var editorContent = Content;
        LayoutEventHandler fitSchedule = (_, _) =>
        {
            if (host.IsDisposed) return;
            var used = editorContent.Padding.Vertical + editorContent.Controls.Cast<Control>().Where(x => x != host).Sum(x => x.Height + x.Margin.Vertical);
            int footerHeight = host.Controls.Find("roomScheduleFooter", false).FirstOrDefault()?.Height ?? 0;
            int height = Math.Max(180 + footerHeight, editorContent.ClientSize.Height - used - 12);
            if (host.Height != height) host.Height = height;
        };
        editorContent.Layout += fitSchedule;
        host.Disposed += (_, _) => editorContent.Layout -= fitSchedule;
        int version = 0;
        var session = Api.Tables.Token;
        TableSnapshot<JsonNode>? displayed = null;
        var state = new Label { Name = "roomScheduleStatus", AutoSize = true, Dock = DockStyle.Fill };
        var retry = new System.Windows.Forms.Button { Name = "reloadRoomScheduleButton", Text = "Tải lại", AutoSize = true };
        host.RowCount = 3;
        host.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var footer = new FlowLayoutPanel { Name = "roomScheduleFooter", AutoSize = true, Dock = DockStyle.Fill };
        footer.Controls.Add(state); footer.Controls.Add(retry); host.Controls.Add(footer, 0, 2);
        bool Alive() => !host.IsDisposed && !session.IsCancellationRequested && !SessionExpired;
        void SaveView()
        {
            if (Alive() && displayed is not null && host.Controls.OfType<DataGridView>().Any()) displayed.ViewState = GridViewState.Capture(host);
        }
        saveRoomView = SaveView;
        void ClearGrid()
        {
            foreach (var control in host.Controls.Cast<Control>().Where(x => x != footer).ToArray()) control.Dispose();
        }
        void Render(JsonNode data, TableSnapshot<JsonNode> snapshot, DateTime date)
        {
            int page = snapshot.Paging.Page;
            int pageSize = snapshot.Paging.PageSize;
            var restore = host.Controls.OfType<DataGridView>().Any() && displayed == snapshot ? GridViewState.Capture(host) : snapshot.ViewState;
            ClearGrid(); displayed = snapshot;
            var grid = new BufferedGrid { Name = "roomScheduleGrid", AccessibleName = "Lịch phòng trong ngày", Dock = DockStyle.Fill, ReadOnly = true,
                AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false, MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };
            foreach (var (field, caption) in new[] { ("movieTitle", "Phim"), ("formatCode", "Định dạng"), ("startLocal", "Bắt đầu"), ("endLocal", "Kết thúc"), ("restLocal", "Hết khoảng nghỉ 20 phút") }) grid.Columns.Add(field, caption);
            foreach (var entry in Rows(data).OfType<JsonObject>())
            {
                var end = LocalTime(entry, "endsAtUtc");
                var name = S(entry, "movieTitle") + (editing is not null && Id(entry) == Id(editing) ? " • Suất đang sửa" : "");
                var index = grid.Rows.Add(name, S(entry, "formatCode"), ScheduleTime(LocalTime(entry, "startsAtUtc"), date), ScheduleTime(end, date), ScheduleTime(end.AddMinutes(20), date));
                grid.Rows[index].Tag = entry;
            }
            DesktopTheme.Grid(grid); host.Controls.Add(grid, 0, 0);
            var pager = new GridPager(grid, "roomSchedule", snapshot.Paging) { Dock = DockStyle.Fill };
            host.Controls.Add(pager, 0, 1);
            RestoreTableLayout(() =>
            {
                if (!Alive() || grid.IsDisposed) return;
                host.PerformLayout(); pager.RestorePosition(page, pageSize); restore?.Invoke(host);
            });
            state.Text = Rows(data).Count == 0 ? "0 bản ghi. Chưa có suất chiếu trong ngày này." : $"{Rows(data).Count} bản ghi.";
        }
        async Task RefreshAsync(bool background = false)
        {
            if (!Alive()) return;
            int requested = ++version;
            SaveView();
            var roomId = SelectedValue(room);
            var date = start.Value.Date;
            var roomName = (room.SelectedItem as Choice)?.Label ?? "chưa chọn";
            title.Text = title.AccessibleName = $"Lịch {roomName} — ngày {date:dd/MM/yyyy}";
            if (roomId is null) { ClearGrid(); displayed = null; state.Text = "Chọn phòng để xem lịch."; return; }
            var snapshot = Api.Tables.Schedule(roomId, date);
            if (displayed != snapshot) { ClearGrid(); displayed = snapshot; if (snapshot.Data is { } cached) Render(cached, snapshot, date); }
            state.Text = snapshot.Data is null ? "Đang tải dữ liệu…" : "Đang cập nhật dữ liệu…";
            bool Current() => Alive() && requested == version;
            try
            {
                var data = await snapshot.Refresh(ct => SessionTables.Pages(Api, $"showtimes/room-schedule?roomId={roomId}&date={date:yyyy-MM-dd}", ct), session, Current);
                if (Current()) ApplyTableUpdate(() => { if (Current()) Render(data, snapshot, date); });
            }
            catch (EmployeeApiException e) when (e.Status == System.Net.HttpStatusCode.Unauthorized)
            {
                ExpireTableSession(e);
            }
            catch (Exception e) when (e is EmployeeApiException or HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
            {
                if (!Current()) return;
                state.Text = snapshot.Data is null ? "Chưa tải được dữ liệu. Bấm Tải lại để thử lại." : "Chưa cập nhật được dữ liệu. Đang xem dữ liệu đã tải trước đó.";
                if (!background) Result(e is EmployeeApiException apiError ? OperationResult.TitleFor(apiError) : OperationResult.Error, "Không tải được lịch phòng. " + e.Message);
            }
        }
        retry.Click += async (_, _) => await Run(() => RefreshAsync());
        bool CachedSelection() => SelectedValue(room) is { } id && Api.Tables.Schedule(id, start.Value.Date).Data is not null;
        var observedDate = start.Value.Date;
        room.SelectedValueChanged += async (_, _) => await RefreshAsync(CachedSelection());
        start.ValueChanged += async (_, _) => { if (start.Value.Date != observedDate) { observedDate = start.Value.Date; await RefreshAsync(CachedSelection()); } };
        _ = RefreshAsync(true);
        return Task.CompletedTask;
    }

    private static string ScheduleTime(DateTime value, DateTime day) => value.ToString(value.Date == day.Date ? "HH:mm" : "dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture);
    private void Quote(JsonObject row)
    {
        Clear(); Label($"Báo giá: {S(row, "movieTitle")} • {S(row, "roomName")}. Thao tác này chưa giữ ghế hoặc bán vé.");
        var tier = Select("quoteTier", "Hạng ghế", new[] { ("Regular", "Regular"), ("VIP", "VIP") });
        var customer = Select("quoteCustomer", "Đối tượng", new[] { ("Adult", "Người lớn"), ("Child", "Trẻ em"), ("Senior", "Người cao tuổi"), ("Student", "HSSV") });
        Button("calculateQuoteButton", "Tính trên server", async () => { var result = await Request(HttpMethod.Get, $"showtimes/{Id(row)}/quote?seatTier={SelectedValue(tier)}&customerType={SelectedValue(customer)}"); Status.Text = $"Giá vé: {N(result, "amount"):N0} VND • Giá cơ bản: {N(result, "basePrice"):N0} • Hệ số: {N(result, "factor")} • Bản giá: {S(result, "pricingVersionId")} / {S(result, "movieBasePriceVersionId")}"; }); Button("backShowtimeButton", "Quay lại", LoadAsync);
    }
}

