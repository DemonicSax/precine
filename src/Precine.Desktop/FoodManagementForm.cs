using System.Text.Json.Nodes;

namespace Precine.Desktop;

internal sealed class FoodManagementForm : ManagementForm
{
    protected override string? PermissionArea => "food";
    public FoodManagementForm(EmployeeApi api) : base(api, "Precine • Đồ ăn và thức uống")
    { PrepareLoading(LoadAsync); Shown += async (_, _) => await Run(LoadAsync); }

    private async Task LoadAsync()
    {
        var data = await Request(HttpMethod.Get, "food/items");
        RenderList(data);
    }
    private void RenderList(JsonNode? data)
    {
        Clear(); Label("F&B • Giá hiệu lực ngay; hóa đơn cũ giữ nguyên giá và tên món");
        var grid = Grid(Rows(data), ("name", "Mặt hàng"), ("categoryName", "Loại"), ("description", "Mô tả"), ("price", "Giá VND"), ("isHidden", "Đang ẩn"));
        JsonObject? SelectedDetail() => grid.CurrentRow is { Selected: true, Tag: JsonObject row } ? row : null;
        Task ViewSelectedFood() => SelectedDetail() is { } row ? ViewDetailsAsync(row) : Task.CompletedTask;
        var details = Button("viewFoodDetailsButton", "Xem chi tiết", ViewSelectedFood);
        details.Click += (_, _) => { if (!details.IsDisposed && !busy) details.Focus(); };
        void UpdateDetailsAction() => details.Enabled = SelectedDetail() is not null;
        grid.SelectionChanged += (_, _) => UpdateDetailsAction();
        grid.CurrentCellChanged += (_, _) => UpdateDetailsAction();
        UpdateDetailsAction();
        grid.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.RowIndex >= grid.Rows.Count || busy) return;
            grid.CurrentCell = grid.Rows[e.RowIndex].Cells[e.ColumnIndex]; grid.Rows[e.RowIndex].Selected = true;
            await Run(ViewSelectedFood);
            if (!grid.IsDisposed && !busy) grid.Focus();
        };
        Button("newFoodButton", "Thêm mặt hàng", () => EditAsync(null));
        Button("editFoodButton", "Sửa mặt hàng", async () => { if (Selected(grid) is { } row) await EditAsync(row); else Result(OperationResult.Invalid, "Chọn mặt hàng."); });
        Button("deleteFoodButton", "Xóa (ẩn) mặt hàng", async () => { if (Selected(grid) is { } row) await Delete("food/items", row, LoadAsync); else Result(OperationResult.Invalid, "Chọn mặt hàng."); });
        Button("foodCategoriesButton", "Quản lý loại F&B", CategoriesAsync);
        Button("reloadFoodButton", "Tải lại", LoadAsync);
        Status.Text = "F&B bán kèm vé, không áp khuyến mãi hoặc hệ số đối tượng. Không quản lý tồn kho.";
    }

    private async Task ViewDetailsAsync(JsonObject row)
    {
        using var dialog = new ReadOnlyDetailDialog("Chi tiết F&B", S(row, "name"), "Sửa mặt hàng");
        dialog.Section("Mặt hàng");
        dialog.Field("foodDetailName", "Tên mặt hàng", S(row, "name"));
        dialog.Field("foodDetailCategory", "Loại F&B", S(row, "categoryName"));
        dialog.Field("foodDetailPrice", "Giá bán", ReadOnlyDetailDialog.Money(N(row, "price")));
        dialog.Field("foodDetailHidden", "Hiển thị", S(row, "isHidden").Equals("true", StringComparison.OrdinalIgnoreCase) ? "Đang ẩn khỏi danh mục bán" : "Hiển thị trong danh mục bán");
        dialog.Section("Nội dung");
        dialog.Field("foodDetailDescription", "Mô tả / combo", S(row, "description"));
        dialog.Section("Ảnh mặt hàng");
        dialog.Image(S(row, "imagePath"), Api.BaseAddress, "ảnh", "Ảnh mặt hàng");
        if (dialog.ShowDialog(this) == DialogResult.OK) await EditAsync(row);
    }

    private async Task EditAsync(JsonObject? row)
    {
        var categories = Rows(await Request(HttpMethod.Get, "food/categories"));
        Clear(); Label(row is null ? "Thêm mặt hàng" : "Sửa mặt hàng");
        var name = TextField("foodName", "Tên mặt hàng", S(row, "name"));
        var category = Select("foodCategory", "Loại F&B", categories.Select(x => (Id(x).ToString(), S(x, "name"))), S(row, "categoryId"));
        var description = TextField("foodDescription", "Mô tả / chi tiết combo", S(row, "description"), true);
        var price = Number("foodPrice", "Giá bán VND", N(row, "price", 35000));
        var image = TextField("foodImage", "Ảnh được cấp sau upload", S(row, "imagePath")); image.ReadOnly = true;
        Button("uploadFoodImageButton", "Chọn và upload ảnh", async () =>
        {
            using var picker = new OpenFileDialog { Filter = "Ảnh|*.jpg;*.jpeg;*.png;*.webp", CheckFileExists = true };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            if (new FileInfo(picker.FileName).Length > 5 * 1024 * 1024) { Result(OperationResult.Invalid, "Ảnh tối đa 5 MiB."); return; }
            using var body = new MultipartFormDataContent();
            var file = new ByteArrayContent(await File.ReadAllBytesAsync(picker.FileName, LifetimeToken));
            file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(Path.GetExtension(picker.FileName).ToLowerInvariant() switch { ".png" => "image/png", ".webp" => "image/webp", _ => "image/jpeg" });
            body.Add(file, "file", Path.GetFileName(picker.FileName));
            var result = await Request(HttpMethod.Post, "media/images", body); image.Text = S(result, "path"); Result(OperationResult.Success, "Đã upload; lưu mặt hàng để áp dụng.");
        });
        var hidden = new CheckBox { Name = "foodHidden", AccessibleName = "Ẩn khỏi danh mục bán", Text = "Ẩn khỏi danh mục bán", AutoSize = true, Checked = S(row, "isHidden").Equals("true", StringComparison.OrdinalIgnoreCase) }; Content.Controls.Add(hidden);
        Button("saveFoodButton", "Lưu mặt hàng", async () =>
        {
            if (string.IsNullOrWhiteSpace(name.Text) || !long.TryParse(SelectedValue(category), out var categoryId)) { Result(OperationResult.Invalid, "Nhập tên và chọn loại F&B."); return; }
            await Request(row is null ? HttpMethod.Post : HttpMethod.Put, row is null ? "food/items" : $"food/items/{Id(row)}",
                new { name = name.Text.Trim(), categoryId, description = description.Text.Trim(), imagePath = image.Text, price = price.Value, isHidden = hidden.Checked }, row is null ? null : Revision(row));
            await LoadAsync(); Result(OperationResult.Success, "Đã lưu mặt hàng.");
        });
        Button("backFoodButton", "Quay lại", LoadAsync);
    }

    private async Task CategoriesAsync()
    {
        var data = Rows(await Request(HttpMethod.Get, "food/categories")); Clear(); Label("Loại F&B");
        var grid = Grid(data, ("name", "Tên loại")); var name = TextField("foodCategoryName", "Tên loại");
        Button("newFoodCategoryButton", "Thêm loại", async () =>
        { await Request(HttpMethod.Post, "food/categories", new { name = name.Text.Trim() }); await CategoriesAsync(); Result(OperationResult.Success, "Đã thêm loại."); });
        Button("selectFoodCategoryButton", "Chọn loại để sửa", () => { if (Selected(grid) is { } row) name.Text = S(row, "name"); else Result(OperationResult.Invalid, "Chọn loại."); return Task.CompletedTask; });
        Button("saveFoodCategoryButton", "Lưu tên loại đã chọn", async () =>
        { if (Selected(grid) is not { } row) { Result(OperationResult.Invalid, "Chọn loại."); return; } await Request(HttpMethod.Put, $"food/categories/{Id(row)}", new { name = name.Text.Trim() }, Revision(row)); await CategoriesAsync(); Result(OperationResult.Success, "Đã sửa loại."); });
        Button("deleteFoodCategoryButton", "Xóa loại đã chọn", async () =>
        { if (Selected(grid) is { } row) await Delete("food/categories", row, CategoriesAsync); else Result(OperationResult.Invalid, "Chọn loại."); });
        Button("backFoodButton", "Quay lại mặt hàng", LoadAsync);
        Status.Text = "Không được xóa loại còn mặt hàng.";
    }
}

