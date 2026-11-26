using System.Net;
using System.Text.Json.Nodes;

namespace Precine.Desktop;

internal sealed class SaleHistoryForm : ManagementForm
{
    private readonly bool canPrint;
    private DataGridView? listGrid;
    private CancellationToken listSession;
    public SaleHistoryForm(EmployeeApi api, bool canPrint) : base(api, "Precine • Lịch sử giao dịch")
    { this.canPrint = canPrint; PrepareLoading(LoadAsync); Shown += async (_, _) => await Run(LoadAsync); }

    protected override void CaptureTableView()
    {
        if (!listSession.IsCancellationRequested && listGrid is { IsDisposed: false } && listGrid.Parent == Content)
            Api.Tables.Sales.ViewState = GridViewState.Capture(Content);
    }

    private Task LoadAsync()
    {
        listSession = Api.Tables.Token;
        RenderList(Api.Tables.Sales.Data);
        var marker = listGrid!;
        Status.Text = Api.Tables.Sales.Data is null ? "Đang tải dữ liệu…" : "Đang cập nhật dữ liệu…";
        _ = RefreshListAsync(marker, true);
        return Task.CompletedTask;
    }
    private async Task RefreshListAsync(Control marker, bool background)
    {
        var token = Api.Tables.Token;
        try
        {
            var data = await Api.Tables.Sales.Refresh(ct => SessionTables.Pages(Api, "booking/sales", ct, "totalCount"), token, () => !IsDisposed && !marker.IsDisposed);
            if (IsDisposed || marker.IsDisposed || token.IsCancellationRequested) return;
            ApplyTableUpdate(() => { if (!marker.IsDisposed && !token.IsCancellationRequested) RenderList(data); });
        }
        catch (EmployeeApiException e) when (e.Status == HttpStatusCode.Unauthorized) { ExpireTableSession(e); }
        catch (Exception e) when (e is EmployeeApiException or HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            if (IsDisposed || marker.IsDisposed || token.IsCancellationRequested) return;
            Status.Text = Api.Tables.Sales.Data is null ? "Chưa tải được dữ liệu. Bấm Tải lại để thử lại." : "Chưa cập nhật được dữ liệu. Đang xem dữ liệu đã tải trước đó.";
            if (!background) Result(e is EmployeeApiException error ? OperationResult.TitleFor(error) : OperationResult.Error, Status.Text);
        }
    }
    private void RenderList(JsonNode? response)
    {
        var snapshot = Api.Tables.Sales;
        int page = snapshot.Paging.Page, pageSize = snapshot.Paging.PageSize;
        var restore = listGrid is { IsDisposed: false } && listGrid.Parent == Content ? GridViewState.Capture(Content) : snapshot.ViewState;
        Clear(); Label("Lịch sử toàn bộ giao dịch quầy và online • Thời gian");
        var rows = Rows(response);
        foreach (var row in rows.OfType<JsonObject>()) row["completedLocal"] = LocalTime(row, "completedAtUtc").ToString("dd/MM/yyyy HH:mm");
        var grid = PagedGrid(rows, ("id", "Giao dịch"), ("completedLocal", "Thanh toán"), ("channel", "Kênh"), ("paymentMethod", "Phương thức"), ("ticketTotal", "Vé"), ("foodTotal", "F&B"), ("total", "Tổng"));
        listGrid = grid;
        async Task ViewSelectedSale()
        {
            if (grid.CurrentRow is not { Selected: true, Tag: JsonObject row }) return;
            await DetailsAsync(S(row, "id"));
        }
        var details = Button("saleHistoryDetailsButton", "Xem chi tiết", ViewSelectedSale);
        void UpdateDetailsAction() => details.Enabled = grid.CurrentRow is { Selected: true, Tag: JsonObject };
        grid.SelectionChanged += (_, _) => UpdateDetailsAction(); grid.CurrentCellChanged += (_, _) => UpdateDetailsAction(); UpdateDetailsAction();
        grid.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.RowIndex >= grid.Rows.Count || busy) return;
            grid.CurrentCell = grid.Rows[e.RowIndex].Cells[e.ColumnIndex]; grid.Rows[e.RowIndex].Selected = true;
            await Run(ViewSelectedSale);
        };
        var pager = Paging(grid, "saleHistory", snapshot.Paging);
        Button("reloadSaleHistoryButton", "Tải lại", () => RefreshListAsync(grid, false));
        RestoreTableLayout(() => { if (!grid.IsDisposed && !listSession.IsCancellationRequested) { Content.PerformLayout(); pager.RestorePosition(page, pageSize); restore?.Invoke(Content); } });
        Status.Text = rows.Count == 0 ? "Chưa có giao dịch." : canPrint ? "Bạn được in/in lại vé. In lại không thay đổi doanh thu." : "Lịch sử chỉ đọc. Tài khoản chưa được cấp quyền in vé.";
    }

    private async Task DetailsAsync(string id)
    {
        var sale = await Request(HttpMethod.Get, $"booking/sales/{id}"); if (sale is null) return;
        Clear(); Label($"Giao dịch {id} • {LocalTime(sale, "completedAtUtc"):dd/MM/yyyy HH:mm}");
        Summary("saleHistoryContext", $"Kênh: {DesktopTheme.SaleChannel(S(sale, "channel"))} • Thanh toán: {(S(sale, "paymentMethod") == "Online" ? "Trực tuyến" : DesktopTheme.PaymentMethod(S(sale, "paymentMethod")))}\nMã giao dịch: {S(sale, "transactionCode")}");
        var customer = sale["customer"];
        Summary("saleHistoryCustomer", string.IsNullOrWhiteSpace(S(customer, "fullName")) && string.IsNullOrWhiteSpace(S(customer, "email"))
            ? "Không có thông tin khách hàng trong hóa đơn."
            : $"Khách hàng: {S(customer, "fullName")}\nEmail: {S(customer, "email")}");
        var tickets = Rows(sale["tickets"]);
        foreach (var ticket in tickets.OfType<JsonObject>())
        {
            ticket["startsLocal"] = LocalTime(ticket, "startsAtUtc").ToString("dd/MM/yyyy HH:mm");
            ticket["endsLocal"] = LocalTime(ticket, "endsAtUtc").ToString("dd/MM/yyyy HH:mm");
            ticket["customerTypeDisplay"] = DesktopTheme.TicketType(S(ticket, "customerType"));
            ticket["seatTierDisplay"] = S(ticket, "seatTier") == "Regular" ? "Thường" : S(ticket, "seatTier");
            ticket["validity"] = S(ticket, "status") == "Finished" ? "Hết hạn" : "Còn hiệu lực";
        }
        Grid(tickets, ("ticketCode", "Mã vé"), ("movieTitle", "Phim"), ("roomName", "Phòng"), ("formatCode", "Định dạng"), ("customerTypeDisplay", "Loại vé"), ("seatCode", "Ghế"), ("seatTierDisplay", "Hạng ghế"), ("ageRatingCode", "Tuổi"), ("startsLocal", "Chiếu"), ("endsLocal", "Kết thúc"), ("amount", "Giá chốt"), ("validity", "Hiệu lực"));
        if (Rows(sale["foodItems"]).Count > 0)
        { Label("F&B đã mua"); Grid(Rows(sale["foodItems"]), ("name", "Món"), ("quantity", "Số lượng"), ("unitPrice", "Đơn giá"), ("amount", "Thành tiền")); }
        Summary("saleHistoryTotal", $"Tiền vé: {ReadOnlyDetailDialog.Money(N(sale, "ticketTotal"))} • F&B: {ReadOnlyDetailDialog.Money(N(sale, "foodTotal"))} • Tổng: {ReadOnlyDetailDialog.Money(N(sale, "total"))}");
        if (sale["promotion"] is { } promotion) Label($"Khuyến mãi: {S(promotion, "name")} • {N(promotion, "discountPercent")}% (chỉ vé)");
        if (canPrint)
        {
            Button("previewHistorySaleButton", "Xem trước / in lại", async () => { var payload = await Request(HttpMethod.Get, $"booking/sales/{id}/print"); if (payload is not null) SalePrinter.Preview(this, payload); });
            Button("printHistorySaleButton", "Chọn máy in", async () => { var payload = await Request(HttpMethod.Get, $"booking/sales/{id}/print"); if (payload is not null) SalePrinter.Print(this, payload); });
        }
        Button("backSaleHistoryButton", "Quay lại lịch sử", async () =>
        {
            await LoadAsync();
        }); Status.Text = "Thông tin vé và F&B lấy từ hóa đơn đã thanh toán.";
    }
}
