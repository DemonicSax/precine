using System.Text.Json.Nodes;

namespace Precine.Desktop;

internal sealed class PricingManagementForm : ManagementForm
{
    protected override string? PermissionArea => "pricing";
    private readonly long? movieId;
    private string Path => movieId is { } id ? $"movies/{id}/base-prices" : "pricing/versions";
    private static readonly (string Field, string Label, decimal Maximum, int Decimals)[] Fields =
    [ ("regularSurcharge", "Phụ thu Regular", 1000000000, 0), ("vipSurcharge", "Phụ thu VIP", 1000000000, 0), ("twoDSurcharge", "Phụ thu 2D", 1000000000, 0), ("threeDSurcharge", "Phụ thu 3D", 1000000000, 0), ("imaxSurcharge", "Phụ thu IMAX", 1000000000, 0), ("weekdaySurcharge", "Phụ thu ngày thường", 1000000000, 0), ("weekendSurcharge", "Phụ thu cuối tuần", 1000000000, 0), ("adultFactor", "Hệ số người lớn", 100, 4), ("childFactor", "Hệ số trẻ em", 100, 4), ("seniorFactor", "Hệ số người cao tuổi", 100, 4), ("studentFactor", "Hệ số HSSV", 100, 4) ];
    public PricingManagementForm(EmployeeApi api, long? movieId = null, string? title = null) : base(api, movieId.HasValue ? "Precine • Giá cơ bản: " + title : "Precine • Phụ thu và hệ số")
    { this.movieId = movieId; PrepareLoading(LoadAsync); Shown += async (_, _) => await Run(LoadAsync); }
    private async Task LoadAsync()
    {
        var data = await Request(HttpMethod.Get, Path); RenderList(data);
    }
    private void RenderList(JsonNode? data)
    {
        Clear(); Label("Phiên bản đã hiệu lực hoặc từng khóa không được sửa/hủy. Thay đổi mới cách ít nhất 1 tháng lịch.");
        var columns = new List<(string, string)> { ("id", "ID"), ("effectiveAtUtc", "Hiệu lực"), ("lockedAtUtc", "Đã khóa"), ("revision", "Phiên bản") };
        if (movieId.HasValue) columns.Insert(1, ("price", "Giá VND")); else { columns.Insert(1, ("vipSurcharge", "VIP")); columns.Insert(2, ("childFactor", "Hệ số trẻ em")); }
        var grid = Grid(Rows(data), columns.ToArray());
        Button("priceDetailsButton", "Chi tiết phiên bản / lịch sử", () =>
        {
            if (Selected(grid) is not { } row) { Result(OperationResult.Invalid, "Chọn một phiên bản."); return Task.CompletedTask; }
            Clear(); Label($"Phiên bản {Id(row)} • Hiệu lực: {LocalTime(row, "effectiveAtUtc"):dd/MM/yyyy HH:mm}");
            Label($"Tạo lúc: {DisplayTime(row, "createdAtUtc")} • Người thay đổi: {S(row, "changedByEmployeeId")} • Khóa lúc: {DisplayTime(row, "lockedAtUtc")}");
            if (movieId.HasValue) Label($"Giá cơ bản: {N(row, "price"):N0} VND");
            else foreach (var field in Fields) Label($"{field.Label}: {N(row, field.Field).ToString(field.Decimals == 0 ? "N0" : "0.####")}");
            Button("backPriceButton", "Quay lại", LoadAsync); Status.Text = "Chỉ đọc. Các phiên bản lưu giữ giá và thông tin thay đổi."; return Task.CompletedTask;
        });
        bool Editable(JsonObject row) => string.IsNullOrEmpty(S(row, "lockedAtUtc")) && DateTimeOffset.TryParse(S(row, "effectiveAtUtc"), out var time) && time > DateTimeOffset.UtcNow;
        Button("newPriceButton", "Lên lịch thay đổi mới", () => Edit(null));
        Button("editPriceButton", "Sửa bản chờ", () =>
        {
            if (Selected(grid) is not { } row) Result(OperationResult.Invalid, "Chọn một phiên bản.");
            else if (!Editable(row)) Result(OperationResult.Denied, "Phiên bản đã hiệu lực hoặc đã khóa; không được sửa.");
            else return Edit(row);
            return Task.CompletedTask;
        });
        Button("deletePriceButton", "Hủy bản chờ", async () =>
        {
            if (Selected(grid) is not { } row) Result(OperationResult.Invalid, "Chọn một phiên bản.");
            else if (!Editable(row)) Result(OperationResult.Denied, "Phiên bản đã hiệu lực hoặc đã khóa; không được hủy.");
            else await Delete(Path, row, LoadAsync);
        });
        Button("reloadPriceButton", "Tải lại", LoadAsync); Status.Text = "Server xác nhận trạng thái khóa cuối cùng.";
    }
    private async Task Edit(JsonObject? row)
    {
        var existing = row ?? Rows(await Request(HttpMethod.Get, Path)).OfType<JsonObject>().OrderByDescending(x => LocalTime(x, "effectiveAtUtc")).FirstOrDefault();
        Clear(); Label(row is null ? "Lên lịch thay đổi giá" : "Sửa phiên bản chờ");
        var controls = new Dictionary<string, NumericUpDown>();
        if (movieId.HasValue) controls["price"] = Number("priceAmount", "Giá cơ bản VND", N(existing, "price", 70000));
        else foreach (var field in Fields) controls[field.Field] = Number(field.Field, field.Label, N(existing, field.Field, field.Decimals > 0 ? 1 : 0), field.Maximum, field.Decimals);
        var effective = DateField("priceEffective", "Thời điểm áp dụng", row is null ? LocalNow.AddMonths(1).AddMinutes(5) : LocalTime(row, "effectiveAtUtc"), true);
        Button("savePriceButton", "Lưu phiên bản", async () =>
        {
            if (effective.Value <= LocalNow) { Result(OperationResult.Invalid, "Thời điểm áp dụng phải nằm trong tương lai."); return; }
            var body = new JsonObject { ["effectiveAtUtc"] = Utc(effective.Value) }; foreach (var pair in controls) body[pair.Key] = pair.Value.Value;
            await Request(row is null ? HttpMethod.Post : HttpMethod.Put, row is null ? Path : Path + "/" + Id(row), body, row is null ? null : Revision(row)); await LoadAsync(); Result(OperationResult.Success, "Đã lưu phiên bản giá.");
        }); Button("backPriceButton", "Quay lại", LoadAsync);
    }
}

