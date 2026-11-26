using System.Globalization;
using System.Text.Json;

namespace Precine.Desktop;

internal sealed class RevenueReportForm : ManagementForm
{
    protected override int FieldColumns => 4;
    private readonly ComboBox period, channel, mode;
    private readonly DateTimePicker date, from, to;
    private readonly NumericUpDown year, month;
    private readonly Label result;
    private readonly Label[] kpis;
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    public RevenueReportForm(EmployeeApi api) : base(api, "Precine • Báo cáo doanh thu")
    {
        Status.Height = 72;
        Label("Doanh thu theo ngày thanh toán");
        period = Select("reportPeriod", "Kỳ báo cáo", [("Day", "Ngày"), ("Month", "Tháng"), ("Year", "Năm"), ("Range", "Khoảng ngày")]);
        var today = DateTime.UtcNow.AddHours(7).Date;
        date = DateField("reportDate", "Ngày", today);
        year = Number("reportYear", "Năm", today.Year, 9999); year.Minimum = 1; year.ThousandsSeparator = false;
        month = Number("reportMonth", "Tháng", today.Month, 12); month.Minimum = 1;
        from = DateField("reportFrom", "Từ ngày (bao gồm)", today);
        to = DateField("reportTo", "Đến ngày (bao gồm)", today);
        channel = Select("reportChannel", "Kênh bán", [("All", "Tất cả"), ("Counter", "Quầy"), ("Online", "Online")]);
        mode = Select("reportMode", "Chế độ", [("Total", "Tổng doanh thu"), ("Tickets", "Doanh thu vé"), ("Food", "Doanh thu F&B")]);
        var view = Button("viewRevenueReportButton", "Xem báo cáo", LoadAsync); view.MinimumSize = new Size(160, 38);
        Button("reportMoviesButton", "Chi tiết theo phim", () => OpenBreakdownAsync("movies")).MinimumSize = new Size(180, 38);
        Button("reportFoodButton", "Chi tiết F&B", () => OpenBreakdownAsync("food-items")).MinimumSize = new Size(160, 38);
        Button("reportBestSellingButton", "Phim bán nhiều vé nhất", () => OpenBreakdownAsync("best-selling-movies")).MinimumSize = new Size(180, 38);
        result = Summary("revenueReportResult", ""); result.AccessibleName = "Kết quả doanh thu";
        result.Font = DesktopTheme.Body;
        var summary = new TableLayoutPanel { Name = "reportKpis", Width = 1100, Height = 122, ColumnCount = 3, RowCount = 1, Margin = new Padding(0, 0, 0, 12) };
        kpis = new Label[3];
        var titles = new[] { "Tổng doanh thu", "Doanh thu vé", "Doanh thu F&B" };
        for (int i = 0; i < 3; i++)
        {
            summary.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
            var card = DesktopTheme.MetricCard(titles[i], "reportKpi" + i, "Chưa tải"); card.Dock = DockStyle.Fill;
            kpis[i] = card.Controls.OfType<Label>().Single(l => l.Name == "reportKpi" + i); summary.Controls.Add(card, i, 0);
        }
        Content.Controls.Add(summary);
        Content.Controls.SetChildIndex(Content.Controls.Find("editorFields", false).Single(), 2);
        Content.Controls.SetChildIndex(summary, Content.Controls.Count - 2);
        period.SelectedIndexChanged += (_, _) => FilterChanged(); channel.SelectedIndexChanged += (_, _) => FilterChanged(); mode.SelectedIndexChanged += (_, _) => FilterChanged();
        foreach (var picker in new[] { date, from, to }) picker.ValueChanged += (_, _) => FilterChanged();
        year.ValueChanged += (_, _) => FilterChanged(); month.ValueChanged += (_, _) => FilterChanged();
        FilterChanged();
        Shown += async (_, _) => await Run(LoadAsync);
    }

    private void FilterChanged()
    {
        var selected = SelectedValue(period);
        date.Enabled = selected == "Day";
        year.Enabled = selected is "Month" or "Year"; month.Enabled = selected == "Month";
        from.Enabled = to.Enabled = selected == "Range";
        date.Parent!.Visible = selected == "Day";
        year.Parent!.Visible = selected is "Month" or "Year"; month.Parent!.Visible = selected == "Month";
        from.Parent!.Visible = to.Parent!.Visible = selected == "Range";
        foreach (var kpi in kpis) kpi.Text = "Chưa tải";
        result.Text = "Chưa tải kết quả cho bộ lọc này.";
        Status.Text = "Chọn kỳ, kênh bán và chế độ rồi nhấn Xem báo cáo.";
    }

    private async Task LoadAsync()
    {
        result.Text = "";
        foreach (var kpi in kpis) kpi.Text = "—";
        string selected = SelectedValue(period)!;
        if (selected == "Range" && from.Value.Date > to.Value.Date)
        { Result(OperationResult.Invalid, "Từ ngày phải nhỏ hơn hoặc bằng đến ngày."); return; }
        static string Day(DateTime value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var query = selected switch
        {
            "Day" => $"date={Day(date.Value)}",
            "Month" => $"year={year.Value.ToString(CultureInfo.InvariantCulture)}&month={month.Value.ToString(CultureInfo.InvariantCulture)}",
            "Year" => $"year={year.Value.ToString(CultureInfo.InvariantCulture)}",
            _ => $"from={Day(from.Value)}&to={Day(to.Value)}"
        };
        // Run disables all filters during the request, so a late response cannot replace a newer filter.
        var data = await Request(HttpMethod.Get, $"reports/revenue?period={selected}&{query}&channel={SelectedValue(channel)}&mode={SelectedValue(mode)}");
        if (data?["filter"] is not System.Text.Json.Nodes.JsonObject filter)
            throw new JsonException("Missing report filter.");
        decimal Amount(string field) => data[field]?.GetValue<decimal>() ?? throw new JsonException("Missing report amount.");
        long Count(string field) => data[field]?.GetValue<long>() ?? throw new JsonException("Missing report count.");
        var total = Amount("totalRevenue"); var tickets = Amount("ticketRevenue"); var food = Amount("foodRevenue");
        var selectedRevenue = Amount("selectedRevenue");
        long sales = Count("saleCount"), ticketCount = Count("ticketCount"), quantity = Count("foodQuantity");
        string Money(decimal value) => value.ToString("N2", Vietnamese) + " ₫";
        kpis[0].Text = Money(total); kpis[1].Text = Money(tickets); kpis[2].Text = Money(food);
        result.Text = $"Kỳ {filter["fromDate"]} → {filter["toDate"]} • {channel.Text}\n" +
            $"{mode.Text}: {Money(selectedRevenue)}\n" +
            $"Vé: {Money(tickets)} • F&B: {Money(food)} • Tổng: {Money(total)}\n" +
            $"Giao dịch: {sales:N0} • Vé: {ticketCount:N0} • Số lượng F&B: {quantity:N0}";
        Status.Text = sales == 0 ? "Không có giao dịch thanh toán thành công trong kỳ/kênh đã chọn." : "Đã tải báo cáo. Doanh thu tính theo ngày thanh toán, không theo ngày chiếu.";
    }

    private string? BreakdownQuery()
    {
        var selected = SelectedValue(period)!;
        if (selected == "Range" && from.Value.Date > to.Value.Date) { Result(OperationResult.Invalid, "Từ ngày phải nhỏ hơn hoặc bằng đến ngày."); return null; }
        static string Day(DateTime value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var dates = selected switch
        {
            "Day" => $"date={Day(date.Value)}",
            "Month" => $"year={year.Value.ToString(CultureInfo.InvariantCulture)}&month={month.Value.ToString(CultureInfo.InvariantCulture)}",
            "Year" => $"year={year.Value.ToString(CultureInfo.InvariantCulture)}",
            _ => $"from={Day(from.Value)}&to={Day(to.Value)}"
        };
        return $"period={selected}&{dates}&channel={SelectedValue(channel)}";
    }
    private Task OpenBreakdownAsync(string kind)
    {
        // Capture current controls, never the last summary snapshot. Run disables the
        // parent filters while the modal detail window owns this immutable query.
        if (BreakdownQuery() is not { } query) return Task.CompletedTask;
        using var dialog = new ReportBreakdownForm(Api, query, kind); dialog.ShowDialog(this);
        if (dialog.SessionExpired) { MarkExpired(); Close(); }
        return Task.CompletedTask;
    }
}
