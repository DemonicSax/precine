using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Precine.Desktop;

internal sealed class ReportBreakdownForm : ManagementForm
{
    private readonly string query, kind;
    private new Button Button(string id, string text, Func<Task> action)
    {
        var button = base.Button(id, text, action); button.MinimumSize = new Size(180, 38); return button;
    }
    public ReportBreakdownForm(EmployeeApi api, string query, string kind) : base(api, kind switch { "movies" => "Precine • Doanh thu theo phim", "food-items" => "Precine • Doanh thu F&B", _ => "Precine • Phim bán nhiều vé nhất" })
    {
        if (kind is not ("movies" or "food-items" or "best-selling-movies")) throw new ArgumentException("Unsupported report", nameof(kind));
        this.query = query; this.kind = kind; Status.Height = 72; PrepareLoading(LoadAsync);
        Shown += async (_, _) => await Run(LoadAsync);
    }
    private async Task LoadAsync()
    {
        // Clear before loading: a failed retry must never leave a stale page visible.
        Clear(); Label("Đang tải chi tiết theo ngày thanh toán…");
        Button("reportBreakdownRetryButton", "Tải lại / thử lại", LoadAsync).MinimumSize = new Size(220, 44);
        var data = kind == "best-selling-movies" ? await Request(HttpMethod.Get, $"reports/{kind}?{query}") : await AllPages($"reports/{kind}?{query}");
        if (data?["filter"] is not JsonObject filter || data["items"] is not JsonArray items) throw new JsonException("Missing report snapshot");
        Clear();
        string title = kind switch { "movies" => "Doanh thu vé theo phim", "food-items" => "Doanh thu F&B theo món", _ => "Phim bán nhiều vé nhất • hiển thị tất cả đồng hạng" };
        Label(title); Label($"{filter["fromDate"]} → {filter["toDate"]} • Kênh: {filter["channel"]}");
        var totals = Summary("reportBreakdownTotals", ""); totals.AccessibleName = "Tổng toàn kỳ báo cáo";
        string Money(string field) => (data[field]?.GetValue<decimal>() ?? throw new JsonException("Missing amount")).ToString("N2", CultureInfo.GetCultureInfo("vi-VN")) + " ₫";
        if (kind == "food-items")
        {
            totals.Text = $"Toàn kỳ: {data["quantity"]} món • F&B: {Money("foodRevenue")}";
            PagedGrid(items, ("itemId", "ID món"), ("itemName", "Tên món lúc bán"), ("quantity", "Số lượng"), ("foodRevenue", "Doanh thu F&B"));
        }
        else
        {
            totals.Text = kind == "movies" ? $"Toàn kỳ: {data["ticketCount"]} vé • Vé: {Money("ticketRevenue")}" : $"Số vé cao nhất: {data["maxTicketCount"]} • {items.Count} phim đồng hạng";
            if (kind == "movies") PagedGrid(items, ("movieId", "ID phim"), ("movieTitle", "Tên phim lúc bán"), ("ticketCount", "Số vé"), ("ticketRevenue", "Doanh thu vé"));
            else Grid(items, ("movieId", "ID phim"), ("movieTitle", "Tên phim lúc bán"), ("ticketCount", "Số vé"));
        }
        // Header height must follow the report's larger font, including DPI scaling.
        Content.Controls.OfType<DataGridView>().Single().ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        if (kind != "best-selling-movies")
        {
            Paging(Content.Controls.OfType<DataGridView>().Single(), "reportBreakdown");
            Label("Tổng trên là toàn kỳ, không chỉ trang này.");
        }
        Button("reportBreakdownRetryButton", "Tải lại / thử lại", LoadAsync).MinimumSize = new Size(220, 44);
        Status.Text = items.Count == 0 ? "Không có dữ liệu trong kỳ/kênh đã chọn." : "Đã tải chi tiết theo snapshot lúc bán, tính theo ngày thanh toán.";
    }
}
