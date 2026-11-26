using System.Net;
using System.Text.Json.Nodes;

namespace Precine.Desktop;

internal sealed class CatalogManagementForm : ManagementForm
{
    private readonly bool rooms;
    private readonly bool genresOnly;
    protected override string? PermissionArea => genresOnly ? "genres" : rooms ? "rooms" : "movies";
    private int selectedFormat { get => Api.Tables.MovieFormat; set => Api.Tables.MovieFormat = value; }
    private int selectedPeriod { get => Api.Tables.MoviePeriod; set => Api.Tables.MoviePeriod = value; }
    private DataGridView? listGrid;
    private JsonNode? renderedList;
    private CancellationToken listSession;
    private const string MovieHint = "Sửa/xóa chịu ràng buộc lịch tương lai, vé và ghế giữ.";
    public CatalogManagementForm(EmployeeApi api, bool rooms) : this(api, rooms, false) { }
    public CatalogManagementForm(EmployeeApi api, bool rooms, bool genresOnly) : base(api, genresOnly ? "Precine • Quản lý thể loại" : rooms ? "Precine • Phòng chiếu" : "Precine • Quản lý phim")
    { this.rooms = rooms; this.genresOnly = genresOnly; PrepareLoading(LoadAsync); Shown += async (_, _) => await Run(LoadAsync); }
    private async Task LoadAsync()
    {
        if (genresOnly) { await Genres(); return; }
        if (rooms) { RenderList(await Request(HttpMethod.Get, "rooms")); return; }
        listSession = Api.Tables.Token;
        if (Api.Tables.Movies.Data is null && Api.Tables.Movies.ViewState is not null)
        {
            // After a write, do not let an empty placeholder reset the saved pager/selection.
            var token = listSession;
            var data = await Api.Tables.Movies.Refresh(ct => SessionTables.Pages(Api, "movies", ct), token, () => !IsDisposed);
            if (IsDisposed || token.IsCancellationRequested) return;
            RenderList(data);
            return;
        }
        RenderList(Api.Tables.Movies.Data);
        Status.Text = Api.Tables.Movies.Data is null ? "Đang tải dữ liệu…" : "Đang cập nhật dữ liệu…";
        _ = RefreshMoviesAsync(listGrid!, true);
    }
    private async Task RefreshMoviesAsync(Control marker, bool background)
    {
        var token = Api.Tables.Token;
        try
        {
            var data = await Api.Tables.Movies.Refresh(ct => SessionTables.Pages(Api, "movies", ct), token, () => !IsDisposed && !marker.IsDisposed);
            if (IsDisposed || marker.IsDisposed || token.IsCancellationRequested) return;
            ApplyTableUpdate(() =>
            {
                if (marker.IsDisposed || token.IsCancellationRequested) return;
                if (!JsonNode.DeepEquals(renderedList, data))
                {
                    if (listGrid is { IsDisposed: false, Tag: GridPager pager } && listGrid.Parent == Content)
                    {
                        var selected = (listGrid.CurrentRow?.Tag as JsonObject)?["id"]?.ToString();
                        pager.ReplaceRows(Rows(data));
                        if (selected is not null && !listGrid.Rows.Cast<DataGridViewRow>().Any(r => (r.Tag as JsonObject)?["id"]?.ToString() == selected)) { listGrid.ClearSelection(); listGrid.CurrentCell = null; }
                        renderedList = data;
                    }
                    else RenderList(data);
                }
                Status.Text = MovieHint;
            });
        }
        catch (EmployeeApiException e) when (e.Status == HttpStatusCode.Unauthorized) { ExpireTableSession(e); }
        catch (Exception e) when (e is EmployeeApiException or HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            if (IsDisposed || marker.IsDisposed || token.IsCancellationRequested) return;
            Status.Text = Api.Tables.Movies.Data is null ? "Chưa tải được dữ liệu. Bấm Tải lại để thử lại." : "Chưa cập nhật được dữ liệu. Đang xem dữ liệu đã tải trước đó.";
            if (!background) Result(e is EmployeeApiException error ? OperationResult.TitleFor(error) : OperationResult.Error, Status.Text);
        }
    }
    protected override void CaptureTableView()
    {
        if (!rooms && !genresOnly && !listSession.IsCancellationRequested && listGrid is { IsDisposed: false } && listGrid.Parent == Content)
            Api.Tables.Movies.ViewState = CaptureMovieView();
    }
    private Action<Control> CaptureMovieView()
    {
        var restore = GridViewState.Capture(Content);
        var selected = (listGrid?.CurrentRow?.Tag as JsonObject)?["id"]?.ToString();
        return target =>
        {
            restore(target);
            if (target.Controls.OfType<DataGridView>().FirstOrDefault() is { IsDisposed: false } grid && (selected is null || !grid.Rows.Cast<DataGridViewRow>().Any(r => (r.Tag as JsonObject)?["id"]?.ToString() == selected)))
            { grid.ClearSelection(); grid.CurrentCell = null; }
        };
    }
    private void RenderList(JsonNode? data)
    {
        var snapshot = Api.Tables.Movies;
        int page = snapshot.Paging.Page, pageSize = snapshot.Paging.PageSize;
        var restore = rooms ? null : listGrid is { IsDisposed: false } && listGrid.Parent == Content ? CaptureMovieView() : snapshot.ViewState;
        Clear(); Label(rooms ? "Phòng chiếu • sơ đồ cố định 100 ghế" : "Danh mục phim • ngày chiếu");
        var grid = rooms ? Grid(Rows(data), ("id", "ID"), ("name", "Tên phòng"), ("formats", "Định dạng"), ("seatCount", "Số ghế")) : PagedGrid(new JsonArray(), ("id", "ID"), ("title", "Phim"), ("ageRatingCode", "Tuổi"), ("durationMinutes", "Phút"), ("startDate", "Bắt đầu"), ("endDate", "Kết thúc"));
        if (!rooms)
        {
            listGrid = grid;
            MovieFilters(grid, Paging(grid, "catalog", snapshot.Paging, Rows(data)));
            JsonObject? SelectedMovie() => grid.CurrentRow is { Selected: true, Tag: JsonObject row } ? row : null;
            Task ViewSelectedMovie() => SelectedMovie() is { } row ? ViewMovieDetails(row) : Task.CompletedTask;
            var details = Button("viewMovieDetailsButton", "Xem chi tiết", ViewSelectedMovie);
            details.Click += (_, _) => { if (!details.IsDisposed && !busy) details.Focus(); };
            void UpdateDetailsAction() => details.Enabled = SelectedMovie() is not null;
            grid.SelectionChanged += (_, _) => UpdateDetailsAction();
            grid.CurrentCellChanged += (_, _) => UpdateDetailsAction();
            UpdateDetailsAction();
            grid.CellDoubleClick += async (_, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.RowIndex >= grid.Rows.Count || busy) return;
                grid.CurrentCell = grid.Rows[e.RowIndex].Cells[e.ColumnIndex];
                grid.Rows[e.RowIndex].Selected = true;
                await Run(ViewSelectedMovie);
                if (!grid.IsDisposed && !busy) grid.Focus();
            };
        }
        Button("newCatalogButton", rooms ? "Thêm phòng" : "Thêm phim", () => Edit(null));
        Button("editCatalogButton", rooms ? "Sửa phòng" : "Sửa phim", async () => { if (Selected(grid) is { } row) await Edit(row); else Result(OperationResult.Invalid, "Chọn một dòng."); });
        Button("deleteCatalogButton", rooms ? "Xóa phòng" : "Xóa phim", async () => { if (Selected(grid) is { } row) await Delete(rooms ? "rooms" : "movies", row, LoadAsync); else Result(OperationResult.Invalid, "Chọn một dòng."); });
        if (!rooms)
        {
            Button("basePricesButton", "Giá cơ bản và lịch sử", () => { if (Selected(grid) is { } row) { using var dialog = new PricingManagementForm(Api, Id(row), S(row, "title")); dialog.ShowDialog(this); if (dialog.SessionExpired) { CloseExpired(); } } else Result(OperationResult.Invalid, "Chọn một phim."); return Task.CompletedTask; });
        }
        Button("reloadCatalogButton", "Tải lại", rooms ? LoadAsync : () => RefreshMoviesAsync(grid, false));
        if (!rooms)
        {
            RestoreTableLayout(() => { if (!grid.IsDisposed && !listSession.IsCancellationRequested) { Content.PerformLayout(); ((GridPager)grid.Tag!).RestorePosition(page, pageSize); restore?.Invoke(Content); } });
            renderedList = data;
        }
        Status.Text = MovieHint;
    }
    private async Task ViewMovieDetails(JsonObject row)
    {
        using var dialog = new ReadOnlyDetailDialog("Chi tiết phim", S(row, "title"), "Sửa phim");
        dialog.Section("Thông tin phim");
        dialog.Field("movieDetailDirector", "Đạo diễn", S(row, "director"));
        dialog.Field("movieDetailCast", "Diễn viên", S(row, "cast"));
        dialog.Field("movieDetailGenres", "Thể loại", string.Join(", ", Rows(row["genres"]).OfType<JsonObject>().Select(x => S(x, "name"))));
        dialog.Field("movieDetailFormats", "Định dạng", string.Join(", ", Rows(row["formats"]).Select(x => x?.ToString())));
        dialog.Field("movieDetailAge", "Phân loại tuổi", S(row, "ageRatingCode"));
        dialog.Field("movieDetailDuration", "Thời lượng", row["durationMinutes"] is null ? null : $"{N(row, "durationMinutes")} phút");
        static string Date(string value) => DateOnly.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date) ? date.ToString("dd/MM/yyyy") : value;
        dialog.Field("movieDetailStart", "Bắt đầu chiếu", Date(S(row, "startDate")));
        dialog.Field("movieDetailEnd", "Kết thúc chiếu", Date(S(row, "endDate")));
        if (row["basePrice"] is not null) dialog.Field("movieDetailBasePrice", "Giá cơ bản hiện hành", ReadOnlyDetailDialog.Money(N(row, "basePrice")));
        dialog.Section("Nội dung");
        dialog.Field("movieDetailDescription", "Mô tả", S(row, "description"));
        dialog.Section("Poster");
        dialog.Image(S(row, "posterPath"), Api.BaseAddress);
        if (dialog.ShowDialog(this) == DialogResult.OK) await Edit(row);
        else if (!IsDisposed && !listSession.IsCancellationRequested && listGrid is { IsDisposed: false } marker)
            _ = RefreshMoviesAsync(marker, true);
    }
    private void MovieFilters(DataGridView grid, GridPager pager)
    {
        var search = Content.Controls.OfType<TextBox>().Single(b => b.Name.StartsWith("gridSearch"));
        var filters = new TableLayoutPanel { Name = "pageFilters", Width = grid.Width, Height = 78, ColumnCount = 3, RowCount = 2, Padding = new Padding(12, 8, 12, 8), BackColor = DesktopTheme.Surface, Margin = new Padding(0, 0, 0, 12) };
        filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20)); filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        filters.RowStyles.Add(new RowStyle(SizeType.Absolute, 23)); filters.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var format = new ComboBox { Name = "movieFormatFilter", AccessibleName = "Lọc định dạng", DropDownStyle = ComboBoxStyle.DropDownList };
        format.Items.AddRange(["Tất cả định dạng", "2D", "3D", "IMAX"]); format.SelectedIndex = selectedFormat;
        var period = new ComboBox { Name = "moviePeriodFilter", AccessibleName = "Lọc thời gian chiếu", DropDownStyle = ComboBoxStyle.DropDownList };
        period.Items.AddRange(["Tất cả thời gian", "Trong thời gian chiếu", "Sắp đến ngày chiếu", "Đã qua thời gian chiếu"]); period.SelectedIndex = selectedPeriod;
        var inputs = new Control[] { search, format, period };
        var labels = new[] { "Tìm kiếm", "Định dạng", "Thời gian chiếu" };
        for (int i = 0; i < inputs.Length; i++)
        {
            filters.Controls.Add(new Label { Text = labels[i], AutoSize = true, Font = DesktopTheme.Caption, ForeColor = DesktopTheme.Muted }, i, 0);
            DesktopTheme.Control(inputs[i]); inputs[i].Dock = DockStyle.Top; inputs[i].Margin = new Padding(0, 0, 12, 0); filters.Controls.Add(inputs[i], i, 1);
        }
        Content.Controls.Add(filters); Content.Controls.SetChildIndex(filters, Content.Controls.GetChildIndex(grid));
        void Apply(bool resetPage)
        {
            selectedFormat = format.SelectedIndex; selectedPeriod = period.SelectedIndex;
            pager.Filter(item =>
            {
                var row = item as JsonObject;
                bool matchesFormat = format.SelectedIndex == 0 || (row?["formats"] as JsonArray ?? []).Any(x => x?.ToString() == format.Text);
                bool dates = period.SelectedIndex == 0 || (DateTime.TryParse(S(row, "startDate"), out var start) && DateTime.TryParse(S(row, "endDate"), out var end) && (period.SelectedIndex == 1 ? start.Date <= LocalNow.Date && end.Date >= LocalNow.Date : period.SelectedIndex == 2 ? start.Date > LocalNow.Date : end.Date < LocalNow.Date));
                return matchesFormat && dates;
            }, resetPage);
        }
        format.SelectedIndexChanged += (_, _) => Apply(true); period.SelectedIndexChanged += (_, _) => Apply(true);
        Apply(false);
    }
    private async Task Edit(JsonObject? row)
    {
        var reference = await Request(HttpMethod.Get, "reference-data");
        var formats = (reference?["screeningFormats"] as JsonArray ?? []).Select(x => (x is JsonObject ? S(x, "code") : x?.ToString() ?? "", x is JsonObject ? S(x, "code") : x?.ToString() ?? "")).ToList();
        var genres = rooms ? new JsonArray() : Rows(await Request(HttpMethod.Get, "genres"));
        Clear(); Label(row is null ? "Tạo mới" : "Sửa thông tin");
        var name = TextField("catalogName", rooms ? "Tên phòng" : "Tên phim", S(row, rooms ? "name" : "title"));
        var supported = Checks("catalogFormats", "Định dạng hỗ trợ (ít nhất một)", formats, (row?["formats"] as JsonArray ?? []).Select(x => x!.ToString()));
        if (rooms)
        {
            Button("saveCatalogButton", "Lưu phòng", async () => { if (string.IsNullOrWhiteSpace(name.Text) || supported.CheckedItems.Count == 0) { Result(OperationResult.Invalid, "Nhập tên và chọn định dạng."); return; } await Request(row is null ? HttpMethod.Post : HttpMethod.Put, row is null ? "rooms" : $"rooms/{Id(row)}", new { name = name.Text.Trim(), formats = Chosen(supported) }, row is null ? null : Revision(row)); await LoadAsync(); Result(OperationResult.Success, "Đã lưu phòng."); });
            Button("backCatalogButton", "Quay lại", LoadAsync); return;
        }
        var director = TextField("movieDirector", "Đạo diễn", S(row, "director"));
        var cast = TextField("movieCast", "Diễn viên", S(row, "cast"));
        var description = TextField("movieDescription", "Nội dung", S(row, "description"), true);
        var duration = Number("movieDuration", "Thời lượng (phút)", N(row, "durationMinutes", 90), 1440);
        var ages = (reference?["ageRatings"] as JsonArray ?? []).Select(x => (S(x, "code"), S(x, "code"))).ToList();
        var age = Select("movieAge", "Phân loại tuổi", ages, S(row, "ageRatingCode"));
        var genre = Checks("movieGenres", "Thể loại", genres.Select(x => (Id(x).ToString(), S(x, "name"))), (row?["genres"] as JsonArray ?? []).Select(x => Id(x).ToString()));
        var start = DateField("movieStart", "Ngày bắt đầu chiếu", DateTime.TryParse(S(row, "startDate"), out var a) ? a : LocalNow.Date);
        var end = DateField("movieEnd", "Ngày kết thúc (tính hết ngày)", DateTime.TryParse(S(row, "endDate"), out var b) ? b : LocalNow.Date.AddDays(60));
        var poster = TextField("moviePoster", "Đường dẫn poster (được cấp sau upload)", S(row, "posterPath")); poster.ReadOnly = true;
        Button("uploadMoviePosterButton", "Chọn và upload poster", async () =>
        {
            using var picker = new OpenFileDialog { Filter = "Ảnh|*.jpg;*.jpeg;*.png;*.webp", CheckFileExists = true };
            if (picker.ShowDialog(this) != DialogResult.OK) { Status.Text = "Đã bỏ qua upload."; return; }
            if (new FileInfo(picker.FileName).Length > 5 * 1024 * 1024) { Result(OperationResult.Invalid, "Ảnh tối đa 5 MiB."); return; }
            using var body = new MultipartFormDataContent(); var file = new ByteArrayContent(await File.ReadAllBytesAsync(picker.FileName, LifetimeToken));
            LifetimeToken.ThrowIfCancellationRequested();
            file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(Path.GetExtension(picker.FileName).ToLowerInvariant() switch { ".png" => "image/png", ".webp" => "image/webp", _ => "image/jpeg" });
            body.Add(file, "file", Path.GetFileName(picker.FileName)); var result = await Request(HttpMethod.Post, "media/images", body); poster.Text = S(result, "path"); Result(OperationResult.Success, "Poster đã upload. Bấm lưu phim để áp dụng.");
        });
        var price = row is null ? Number("movieInitialPrice", "Giá cơ bản khởi tạo (VND)", 70000) : null;
        Button("saveCatalogButton", "Lưu phim", async () =>
        {
            if (string.IsNullOrWhiteSpace(name.Text) || duration.Value <= 0 || end.Value.Date < start.Value.Date || supported.CheckedItems.Count == 0 || age.SelectedValue is null) { Result(OperationResult.Invalid, "Kiểm tra tên, thời lượng, ngày chiếu, tuổi và định dạng."); return; }
            var body = new JsonObject { ["title"] = name.Text.Trim(), ["director"] = director.Text.Trim(), ["cast"] = cast.Text.Trim(), ["description"] = description.Text.Trim(), ["durationMinutes"] = (int)duration.Value, ["ageRatingCode"] = age.SelectedValue.ToString(), ["posterPath"] = poster.Text, ["startDate"] = start.Value.ToString("yyyy-MM-dd"), ["endDate"] = end.Value.ToString("yyyy-MM-dd"), ["formats"] = new JsonArray(Chosen(supported).Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()), ["genreIds"] = new JsonArray(Chosen(genre).Select(x => (JsonNode?)JsonValue.Create(long.Parse(x))).ToArray()) };
            if (price is not null) body["basePrice"] = price.Value;
            await Request(row is null ? HttpMethod.Post : HttpMethod.Put, row is null ? "movies" : $"movies/{Id(row)}", body, row is null ? null : Revision(row)); await LoadAsync(); Result(OperationResult.Success, "Đã lưu phim.");
        });
        Button("backCatalogButton", "Quay lại", LoadAsync); Status.Text = "Giá cơ bản phim đã tạo được thay đổi trong màn phiên bản giá.";
    }
    private async Task Genres()
    {
        var data = await Request(HttpMethod.Get, "genres/management"); Clear(); var grid = Grid(Rows(data), ("id", "ID"), ("name", "Thể loại")); var name = TextField("genreName", "Tên thể loại mới");
        Button("editGenreButton", "Sửa thể loại", () => { if (Selected(grid) is { } row) EditGenre(row); else Result(OperationResult.Invalid, "Chọn một thể loại."); return Task.CompletedTask; });
        Button("deleteGenreButton", "Xóa", async () =>
        {
            if (Selected(grid) is not { } row) { Result(OperationResult.Invalid, "Chọn một thể loại."); return; }
            if (GenreDeleteDialog(false) != DialogResult.OK) return;
            try { await Request(HttpMethod.Delete, $"genres/{Id(row)}"); }
            catch (EmployeeApiException ex) when (ex.Code == "GENRE_IN_USE") { GenreDeleteDialog(true); return; }
            await Genres(); Result(OperationResult.Success, "Đã xóa thể loại.");
        });
        Button("saveGenreButton", "Thêm thể loại", async () => { if (string.IsNullOrWhiteSpace(name.Text)) { Result(OperationResult.Invalid, "Nhập tên thể loại."); return; } await Request(HttpMethod.Post, "genres", new { name = name.Text.Trim() }); await Genres(); Result(OperationResult.Success, "Đã thêm thể loại."); }); if (!genresOnly && Api.Can("movies.view")) Button("backCatalogButton", "Quay lại danh sách phim", LoadAsync); Status.Text = "";
    }
    private void EditGenre(JsonObject row)
    {
        Clear();
        var name = TextField("genreName", "Tên thể loại", S(row, "name"));
        name.MaxLength = 100;
        var error = new Label { Name = "genreNameError", AutoSize = true, ForeColor = DesktopTheme.Error, Margin = new Padding(0, 4, 0, 0) };
        var field = (TableLayoutPanel)name.Parent!;
        field.RowCount = Math.Max(field.RowCount, 3);
        field.Controls.Add(error, 0, 2);
        Button("saveGenreButton", "Lưu", async () =>
        {
            error.Text = "";
            if (string.IsNullOrWhiteSpace(name.Text)) { error.Text = "Nhập tên thể loại."; Result(OperationResult.Invalid, error.Text); name.Focus(); return; }
            try { await Request(HttpMethod.Put, $"genres/{Id(row)}", new { name = name.Text.Trim() }); }
            catch (EmployeeApiException ex) when (ex.Code is "GENRE_EXISTS" or "GENRE_NAME_REQUIRED")
            {
                error.Text = ex.Code == "GENRE_EXISTS" ? "Tên thể loại đã tồn tại." : "Nhập tên thể loại.";
                Result(OperationResult.TitleFor(ex), error.Text); name.Focus(); return;
            }
            await Genres(); Result(OperationResult.Success, "Đã lưu thể loại.");
        });
        Button("cancelGenreButton", "Hủy", Genres);
        Status.Text = "";
    }
    private DialogResult GenreDeleteDialog(bool inUse)
    {
        using var dialog = new Form { Name = inUse ? "genreInUseDialog" : "deleteGenreDialog", Text = inUse ? "Không thể xóa thể loại" : "Xóa thể loại?",
            ClientSize = new Size(480, 170), Font = DesktopTheme.Body, BackColor = DesktopTheme.Surface, ForeColor = DesktopTheme.Text,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent };
        var message = new Label { Name = "genreDeleteMessage", Text = inUse ? "Không thể xóa thể loại đang được phim sử dụng." : "Bạn có chắc muốn xóa thể loại này?",
            Dock = DockStyle.Fill, Padding = new Padding(20), TextAlign = ContentAlignment.MiddleLeft };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 60, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(12) };
        var close = new Button { Name = "cancelGenreDeleteButton", Text = inUse ? "Đóng" : "Hủy", AutoSize = true, DialogResult = DialogResult.Cancel };
        DesktopTheme.Button(close); actions.Controls.Add(close); dialog.CancelButton = close;
        if (!inUse)
        {
            var delete = new Button { Name = "confirmGenreDeleteButton", Text = "Xóa", AutoSize = true, DialogResult = DialogResult.OK };
            DesktopTheme.Button(delete, destructive: true); actions.Controls.Add(delete);
        }
        dialog.AcceptButton = close;
        dialog.Controls.Add(message); dialog.Controls.Add(actions);
        return dialog.ShowDialog(this);
    }
    private void CloseExpired() { MarkExpired(); Close(); }
}

