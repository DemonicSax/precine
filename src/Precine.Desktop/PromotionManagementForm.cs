using System.Text.Json.Nodes;

namespace Precine.Desktop;

internal sealed class PromotionManagementForm : ManagementForm
{
    protected override string? PermissionArea => "promotions";
    public PromotionManagementForm(EmployeeApi api) : base(api, "Precine • Khuyến mãi")
    { PrepareLoading(LoadAsync); Shown += async (_, _) => await Run(LoadAsync); }

    private async Task LoadAsync()
    {
        var rows = Rows(await Request(HttpMethod.Get, "promotions"));
        RenderList(rows);
    }
    private void RenderList(JsonArray rows)
    {
        Clear(); Label("Khuyến mãi theo ngày chiếu • Chương trình mới bắt đầu từ ngày mai");
        var grid = Grid(rows, ("name", "Tên"), ("discountPercent", "Giảm %"), ("startsOn", "Bắt đầu"), ("endsOn", "Kết thúc"), ("isLocked", "Đã khóa"));
        JsonObject? SelectedDetail() => grid.CurrentRow is { Selected: true, Tag: JsonObject row } ? row : null;
        Task ViewSelectedPromotion() => SelectedDetail() is { } row ? ViewDetailsAsync(row) : Task.CompletedTask;
        var details = Button("viewPromotionDetailsButton", "Xem chi tiết", ViewSelectedPromotion);
        details.Click += (_, _) => { if (!details.IsDisposed && !busy) details.Focus(); };
        void UpdateDetailsAction() => details.Enabled = SelectedDetail() is not null;
        grid.SelectionChanged += (_, _) => UpdateDetailsAction();
        grid.CurrentCellChanged += (_, _) => UpdateDetailsAction();
        UpdateDetailsAction();
        grid.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.RowIndex >= grid.Rows.Count || busy) return;
            grid.CurrentCell = grid.Rows[e.RowIndex].Cells[e.ColumnIndex]; grid.Rows[e.RowIndex].Selected = true;
            await Run(ViewSelectedPromotion);
            if (!grid.IsDisposed && !busy) grid.Focus();
        };
        Button("newPromotionButton", "Thêm khuyến mãi", () => EditAsync(null));
        Button("editPromotionButton", "Sửa khuyến mãi", async () =>
        {
            if (Selected(grid) is not { } row) { Result(OperationResult.Invalid, "Chọn chương trình."); return; }
            if (S(row, "isLocked").Equals("true", StringComparison.OrdinalIgnoreCase)) { Result(OperationResult.Denied, "Chương trình đã khóa."); return; }
            await EditAsync(row);
        });
        Button("deletePromotionButton", "Xóa khuyến mãi", async () =>
        {
            if (Selected(grid) is { } row) await Delete("promotions", row, LoadAsync);
            else Result(OperationResult.Invalid, "Chọn chương trình.");
        });
        Button("reloadPromotionButton", "Tải lại", LoadAsync);
        Status.Text = "Server kiểm tra chồng lấn và suất đã có vé. Chương trình đã bắt đầu hoặc đã ảnh hưởng vé không được sửa/xóa.";
    }

    private async Task ViewDetailsAsync(JsonObject row)
    {
        bool locked = S(row, "isLocked").Equals("true", StringComparison.OrdinalIgnoreCase);
        using var dialog = new ReadOnlyDetailDialog("Chi tiết khuyến mãi", S(row, "name"), locked ? null : "Sửa khuyến mãi");
        dialog.Section("Chương trình");
        dialog.Field("promotionDetailName", "Tên chương trình", S(row, "name"));
        dialog.Field("promotionDetailPercent", "Giảm giá vé", N(row, "discountPercent").ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")) + "%");
        static string Date(string value) => DateOnly.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date) ? date.ToString("dd/MM/yyyy") : value;
        dialog.Field("promotionDetailStart", "Ngày bắt đầu", Date(S(row, "startsOn")));
        dialog.Field("promotionDetailEnd", "Ngày kết thúc", Date(S(row, "endsOn")));
        dialog.Field("promotionDetailLocked", "Trạng thái", locked ? "Đã khóa" : "Chưa khóa");
        dialog.Section("Phạm vi áp dụng");
        dialog.Field("promotionDetailMovies", "ID phim áp dụng", string.Join(", ", Rows(row["movieIds"]).Select(x => x?.ToString())));
        if (dialog.ShowDialog(this) == DialogResult.OK && !locked) await EditAsync(row);
    }

    private async Task EditAsync(JsonObject? row)
    {
        var movies = Rows(await Request(HttpMethod.Get, "promotions/movie-options")).OfType<JsonObject>().ToList();
        Clear(); Label(row is null ? "Tạo khuyến mãi" : "Sửa khuyến mãi");
        var name = TextField("promotionName", "Tên chương trình", S(row, "name"));
        var percent = Number("promotionPercent", "Giảm giá vé (%)", N(row, "discountPercent", 10), 100, 2);
        var start = DateField("promotionStart", "Ngày bắt đầu", DateTime.TryParse(S(row, "startsOn"), out var a) ? a : LocalNow.Date.AddDays(1));
        var end = DateField("promotionEnd", "Ngày kết thúc (tính hết ngày)", DateTime.TryParse(S(row, "endsOn"), out var b) ? b : LocalNow.Date.AddDays(7));
        var selected = (row?["movieIds"] as JsonArray ?? []).Select(x => x!.ToString());
        var choices = Checks("promotionMovies", "Phim áp dụng", movies.Select(x => (Id(x).ToString(), S(x, "title"))), selected);
        Button("savePromotionButton", "Lưu khuyến mãi", async () =>
        {
            if (string.IsNullOrWhiteSpace(name.Text) || percent.Value <= 0 || start.Value.Date <= LocalNow.Date || end.Value.Date < start.Value.Date || choices.CheckedItems.Count == 0)
            { Result(OperationResult.Invalid, "Nhập tên, chọn phim, giảm trên 0% và bắt đầu từ ngày mai; kết thúc không trước bắt đầu."); return; }
            await Request(row is null ? HttpMethod.Post : HttpMethod.Put, row is null ? "promotions" : $"promotions/{Id(row)}",
                new { name = name.Text.Trim(), discountPercent = percent.Value, startsOn = start.Value.ToString("yyyy-MM-dd"), endsOn = end.Value.ToString("yyyy-MM-dd"), movieIds = Chosen(choices).Select(long.Parse).ToArray() }, row is null ? null : Revision(row));
            await LoadAsync(); Result(OperationResult.Success, "Đã lưu khuyến mãi.");
        });
        Button("backPromotionButton", "Quay lại", LoadAsync);
    }
}

