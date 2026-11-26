using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Precine.Desktop;

internal sealed partial class GlassManagementForm : ManagementForm
{
    private readonly bool canAdjust;
    private readonly bool canReturn;
    private readonly bool canReceive;
    private readonly bool returnsOnly;
    private PendingCommand? pending;
    private long pendingActorId;
    private sealed record PendingCommand(string Path, string BodyJson, long StockRevision, string Summary)
    {
        public string? EnteredReason { get; init; }
    }
    private new Button Button(string id, string text, Func<Task> action)
    {
        var result = base.Button(id, text, action); result.MinimumSize = new Size(144, 38); return result;
    }

    public GlassManagementForm(EmployeeApi api, bool canAdjust, bool canReturn) : this(api, canAdjust, canReturn, canAdjust) { }
    public GlassManagementForm(EmployeeApi api, bool canAdjust, bool canReturn, bool canReceive) : this(api, canAdjust, canReturn, canReceive, false) { }
    public GlassManagementForm(EmployeeApi api, bool canAdjust, bool canReturn, bool canReceive, bool returnsOnly) : base(api, returnsOnly ? "Precine • Hoàn kính" : "Precine • Kho kính 3D")
    {
        this.canAdjust = canAdjust; this.canReturn = canReturn; this.canReceive = canReceive; this.returnsOnly = returnsOnly;
        Status.Height = 72; PrepareLoading(LoadAsync);
        Shown += async (_, _) => await Run(LoadAsync);
        FormClosing += (_, e) =>
        {
            if (pending is null || SessionExpired) return;
            e.Cancel = true; Result(OperationResult.Error, "Giao dịch chưa xác định kết quả. Dùng Thử lại giao dịch để nhận lại kết quả trước khi đóng.");
        };
    }

    private void Navigation()
    {
        if (Api.Can("glass.view"))
        {
            Button("glassStockButton", "Kho hiện tại", LoadAsync);
            Button("glassWarningsButton", "Cảnh báo kính", WarningsAsync);
            Button("glassTransactionsButton", "Giao dịch kho", TransactionsAsync);
        }
        Button("glassShowtimesButton", "Đợt theo suất 3D", ShowsAsync);
        if (Api.Can("glass.returns.view")) Button("glassReturnsButton", "Lịch sử hoàn trả", ReturnsAsync);
        if (canAdjust || canReceive)
        {
            Button("glassAdjustButton", canAdjust ? "Nhập / điều chỉnh kho" : "Nhập kính", () => AdjustmentAsync(null));
        }
        foreach (var button in Content.Controls.OfType<Button>()) button.MinimumSize = new Size(180, 44);
    }
    private void Summary(JsonNode? stock)
    {
        var caption = base.Summary("glassStockSummary", $"Kho kính hiện tại • Phiên bản {Revision(stock)}"); caption.Font = DesktopTheme.Caption;
        var cards = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Width = 1100, Height = 122, Margin = new Padding(0, 0, 0, 12) };
        cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var ready = DesktopTheme.MetricCard("Kính sẵn sàng", "glassReadyCount", N(stock, "readyCount").ToString("N0"), DesktopTheme.Success); ready.Dock = DockStyle.Fill;
        var lost = DesktopTheme.MetricCard("Kính hỏng / mất", "glassDamagedCount", N(stock, "damagedLostCount").ToString("N0"), DesktopTheme.Error); lost.Dock = DockStyle.Fill;
        cards.Controls.Add(ready, 0, 0); cards.Controls.Add(lost, 1, 0); Content.Controls.Add(cards);
    }
    private async Task LoadAsync()
    {
        if (returnsOnly) { await ShowsAsync(); return; }
        var stock = await Request(HttpMethod.Get, "glasses/stock"); Clear(); Summary(stock); Navigation(); ActiveAction("glassStockButton");
        Label("Kính chỉ dành cho suất 3D. Bắt đầu suất không tự trừ kho. Mỗi suất hoàn trả một lần; hao hụt liên kết đúng đợt được đối chiếu.");
        Status.Text = "Đã tải kho. Mọi điều chỉnh cần số lượng, lý do và xác nhận.";
    }
    private async Task WarningsAsync()
    {
        var data = await Request(HttpMethod.Get, "glasses/warnings"); Clear(); Summary(data?["stock"]); Navigation(); ActiveAction("glassWarningsButton");
        Label($"Nhu cầu đỉnh theo lịch: {N(data, "peakScheduledDemand")} • Theo vé đã bán: {N(data, "peakSoldDemand")}. Không tự hủy suất hoặc vé khi thiếu kính.");
        Grid(data?["affectedShowtimes"] as JsonArray ?? [], ("showtimeId", "Suất"), ("startsAtUtc", "Bắt đầu"), ("endsAtUtc", "Kết thúc"), ("scheduledDemand", "Theo lịch"), ("soldDemand", "Theo vé"), ("readyCount", "Sẵn sàng"));
        var intervals = data?["shortageIntervals"] as JsonArray ?? [];
        Grid(intervals, ("startsAtUtc", "Thiếu từ"), ("endsAtUtc", "Đến"), ("scheduledShortage", "Rủi ro lịch"), ("soldShortage", "Thiếu cho vé"));
        Status.Text = intervals.Count == 0 ? "Không có khoảng thiếu kính hiện tại." : "Có khoảng thiếu kính. Bổ sung/đối chiếu kho; hệ thống không tự hủy vé hoặc suất.";
    }
    private CancellationToken ledgerSession;
    private DataGridView? ledgerGrid;
    protected override void CaptureTableView()
    {
        if (!ledgerSession.IsCancellationRequested && ledgerGrid is { IsDisposed: false } && ledgerGrid.Parent == Content)
            Api.Tables.Transactions.ViewState = GridViewState.Capture(Content);
    }
    private Task TransactionsAsync()
    {
        if (!Api.Can("glass.view")) return Task.CompletedTask;
        ledgerSession = Api.Tables.Token;
        RenderTransactions(Api.Tables.Transactions.Data);
        var marker = Content.Controls.OfType<DataGridView>().Single();
        Status.Text = Api.Tables.Transactions.Data is null ? "Đang tải dữ liệu…" : "Đang cập nhật dữ liệu…";
        _ = RefreshTransactionsAsync(marker, true);
        return Task.CompletedTask;
    }
    private async Task RefreshTransactionsAsync(Control marker, bool background)
    {
        var token = Api.Tables.Token;
        try
        {
            var data = await Api.Tables.Transactions.Refresh(ct => SessionTables.Pages(Api, "glasses/transactions", ct), token, () => !IsDisposed && !marker.IsDisposed);
            if (IsDisposed || marker.IsDisposed || token.IsCancellationRequested) return;
            ApplyTableUpdate(() => { if (!marker.IsDisposed && !token.IsCancellationRequested) RenderTransactions(data); });
        }
        catch (EmployeeApiException e) when (e.Status == HttpStatusCode.Unauthorized) { ExpireTableSession(e); }
        catch (Exception e) when (e is EmployeeApiException or HttpRequestException or OperationCanceledException or JsonException)
        {
            if (IsDisposed || marker.IsDisposed || token.IsCancellationRequested) return;
            Status.Text = Api.Tables.Transactions.Data is null ? "Chưa tải được dữ liệu. Bấm Tải lại để thử lại." : "Chưa cập nhật được dữ liệu. Đang xem dữ liệu đã tải trước đó.";
            if (!background) Result(e is EmployeeApiException error ? OperationResult.TitleFor(error) : OperationResult.Error, Status.Text);
        }
    }
    private void RenderTransactions(JsonNode? data)
    {
        var snapshot = Api.Tables.Transactions;
        int page = snapshot.Paging.Page, pageSize = snapshot.Paging.PageSize;
        var restore = ledgerGrid is { IsDisposed: false } && ledgerGrid.Parent == Content ? GridViewState.Capture(Content) : Api.Tables.Transactions.ViewState;
        Clear(); Navigation(); ActiveAction("glassTransactionsButton");
        var grid = PagedGrid(Rows(data), ("id", "ID"), ("operation", "Thao tác"), ("quantity", "Số lượng"), ("reason", "Lý do"), ("showtimeId", "Suất liên kết"), ("readyAfter", "Sẵn sàng sau"), ("damagedLostAfter", "Hỏng/Mất sau"), ("actorEmployeeId", "Nhân viên"));
        ledgerGrid = grid;
        DetailsAction(grid, "glassLedgerDetailsButton", ViewTransactionDetails, "glass.view");
        var pager = Paging(grid, "glassLedger", snapshot.Paging);
        Button("reloadGlassLedgerButton", "Tải lại", () => RefreshTransactionsAsync(grid, false));
        RestoreTableLayout(() =>
        {
            if (grid.IsDisposed || ledgerSession.IsCancellationRequested) return;
            Content.PerformLayout(); pager.RestorePosition(page, pageSize); restore?.Invoke(Content);
        });
        Status.Text = $"{N(data, "total")} giao dịch. Lịch sử không sửa/xóa.";
    }
    private async Task ReturnsAsync()
    {
        var data = await AllPages("glasses/returns"); Clear(); Navigation(); ActiveAction("glassReturnsButton");
        var grid = PagedGrid(Rows(data), ("showtimeId", "Suất"), ("issuedCount", "Phát"), ("returnedCount", "Thu"), ("actualLossCount", "Hao hụt"), ("previouslyAccountedLoss", "Đã ghi nhận"), ("additionalLoss", "Trừ thêm"), ("completedAtUtc", "Hoàn"));
        DetailsAction(grid, "glassReturnDetailsButton", row => InspectReturnAsync((long)N(row, "showtimeId"), null));
        Paging(grid, "glassReturn");
        Status.Text = $"{N(data, "total")} kết quả hoàn trả.";
    }
    private async Task ShowsAsync()
    {
        var data = await AllPages("glasses/showtimes"); Clear(); Navigation(); ActiveAction("glassShowtimesButton");
        var grid = PagedGrid(Rows(data), ("id", "Suất"), ("movieTitle", "Phim"), ("roomName", "Phòng"), ("startsAtUtc", "Bắt đầu"), ("endsAtUtc", "Kết thúc"));
        if (Api.Can("glass.returns.view")) DetailsAction(grid, "glassShowDetailButton", row => InspectReturnAsync(Id(row), row));
        Paging(grid, "glassShow");
        Status.Text = $"{N(data, "total")} suất 3D. Hoàn sau giờ kết thúc; ghi hao hụt đúng đợt theo quyền được cấp.";
    }
    private async Task ReturnDetailAsync(long show)
    {
        var data = await Request(HttpMethod.Get, $"glasses/showtimes/{show}/return"); Clear(); Summary(data?["stock"]); Navigation();
        Label($"Suất {show} • {S(data, "formatCode")} • Kết thúc {LocalTime(data, "endsAtUtc"):dd/MM/yyyy HH:mm} • Vé đã bán: {N(data, "soldTicketCount")} • Hao hụt đã ghi nhận: {N(data, "linkedAccountedLoss")} • Phiên bản đợt: {N(data, "batchRevision")}");
        if (data?["existingReturn"] is JsonObject completed)
        {
            Label($"Đã hoàn: phát {N(completed, "issuedCount")}, thu {N(completed, "returnedCount")}, hao hụt {N(completed, "actualLossCount")}, trừ thêm {N(completed, "additionalLoss")}. Kết quả này không sửa lại."); Status.Text = "Đợt đã đóng."; return;
        }
        if (canAdjust) Button("glassReconcileButton", "Ghi nhận / đối chiếu hao hụt đợt", () => AdjustmentAsync(show));
        if (!canReturn) { Status.Text = "Tài khoản chưa được cấp quyền hoàn kính."; return; }
        if (DateTimeOffset.TryParse(S(data, "endsAtUtc"), out var ends) && DateTimeOffset.TryParse(S(data?["stock"], "serverNowUtc"), out var now) && now < ends)
        { Status.Text = "Suất chưa kết thúc. Tải lại sau giờ kết thúc để hoàn kính."; return; }
        var issued = Number("glassIssuedCount", "Số kính đã phát (không vượt vé bán)", 0, int.MaxValue);
        var returned = Number("glassReturnedCount", "Số kính thu về", 0, int.MaxValue);
        var equation = base.Summary("glassLossEquation", "Đối chiếu phát / thu / hao hụt"); equation.ForeColor = DesktopTheme.Warning;
        void PreviewLoss() => equation.Text = $"Hao hụt thực tế: {issued.Value - returned.Value}; đã ghi nhận đúng đợt: {N(data, "linkedAccountedLoss")}; cần trừ thêm: {issued.Value - returned.Value - N(data, "linkedAccountedLoss")}. Nếu âm, yêu cầu Manager đối chiếu.";
        issued.ValueChanged += (_, _) => PreviewLoss(); returned.ValueChanged += (_, _) => PreviewLoss(); PreviewLoss();
        Button("glassPrepareReturnButton", "Kiểm tra và xác nhận hoàn kính", () =>
        {
            if (returned.Value > issued.Value || issued.Value > N(data, "soldTicketCount")) { Result(OperationResult.Invalid, "Số thu phải ≤ số phát ≤ số vé đã bán."); return Task.CompletedTask; }
            if (issued.Value - returned.Value < N(data, "linkedAccountedLoss")) { Result(OperationResult.Conflict, "Hao hụt nhỏ hơn số đã ghi nhận. Chưa hoàn trả; yêu cầu Manager chuyển ngược và đối chiếu đúng đợt."); return Task.CompletedTask; }
            var body = new { issuedCount = (int)issued.Value, returnedCount = (int)returned.Value, batchRevision = (long)N(data, "batchRevision"), idempotencyKey = Guid.NewGuid().ToString("N") };
            Confirm(new($"glasses/showtimes/{show}/return", JsonSerializer.Serialize(body), Revision(data?["stock"]), $"Suất {show}: phát {issued.Value}, thu {returned.Value}, hao hụt {issued.Value - returned.Value}, đã ghi nhận {N(data, "linkedAccountedLoss")}, trừ thêm {issued.Value - returned.Value - N(data, "linkedAccountedLoss")}."));
            return Task.CompletedTask;
        });
        Status.Text = "Kiểm tra lượng phát/thu; API xác minh giờ kết thúc, vé và kho trước khi ghi.";
    }
    private async Task AdjustmentAsync(long? linkedShow)
    {
        var stock = await Request(HttpMethod.Get, "glasses/stock"); Clear(); Summary(stock); Navigation(); ActiveAction("glassAdjustButton");
        var operations = new List<(string Value, string Label)>();
        if (canReceive && !linkedShow.HasValue) operations.Add(("ReceiveReady", "Nhập thêm Sẵn sàng"));
        if (canAdjust) operations.AddRange([("ReadyToDamagedLost", "Sẵn sàng → Hỏng/Mất"), ("DamagedLostToReady", "Hỏng/Mất → Sẵn sàng (sửa ghi nhận)")]);
        var operation = Select("glassOperation", "Thao tác", operations, linkedShow.HasValue ? "ReadyToDamagedLost" : operations.FirstOrDefault().Value);
        var quantity = Number("glassQuantity", "Số lượng", 1, int.MaxValue);
        var reason = TextField("glassReason", "Lý do (bắt buộc, tối đa 500 ký tự)", multiline: true); reason.MaxLength = 500;
        var link = new CheckBox { Name = "glassLinkBatch", AutoSize = true, Text = "Hao hụt liên quan một đợt phát", Checked = linkedShow.HasValue }; Content.Controls.Add(link);
        var show = Number("glassLinkedShowtime", "ID suất 3D (chỉ dùng khi liên kết hao hụt)", linkedShow ?? 0, long.MaxValue); show.Enabled = link.Checked;
        link.CheckedChanged += (_, _) => show.Enabled = link.Checked;
        Label("Kiểm kê/lý do khác: bỏ liên kết. Khi sửa hao hụt đã ghi sai, chuyển ngược và liên kết đúng suất; không sửa giao dịch cũ.");
        Button("glassPrepareAdjustmentButton", "Kiểm tra và xác nhận điều chỉnh", async () =>
        {
            var op = SelectedValue(operation); var text = reason.Text.Trim();
            if (quantity.Value <= 0 || text.Length is < 1 or > 500 || op is null) { Result(OperationResult.Invalid, "Nhập số lượng dương và lý do 1–500 ký tự."); return; }
            long? showId = link.Checked ? (long)show.Value : null; long? batchRevision = null;
            if (showId.HasValue)
            {
                if (showId <= 0 || op == "ReceiveReady") { Result(OperationResult.Invalid, "Nhập kho không liên kết đợt; chuyển hao hụt phải chọn ID suất hợp lệ."); return; }
                var detail = await Request(HttpMethod.Get, $"glasses/showtimes/{showId}/return"); batchRevision = (long)N(detail, "batchRevision");
            }
            var body = new { operation = op, quantity = (int)quantity.Value, reason = text, showtimeId = showId, batchRevision, idempotencyKey = Guid.NewGuid().ToString("N") };
            Confirm(new("glasses/transactions", JsonSerializer.Serialize(body), Revision(stock), $"{operation.Text}: {quantity.Value} kính. Lý do: {text}. {(showId.HasValue ? $"Liên kết suất {showId}." : "Không liên kết đợt.")}") { EnteredReason = reason.Text });
        });
        Status.Text = "Điều chỉnh không hủy vé/suất; kho giảm sẽ trả cảnh báo.";
    }
    private void Confirm(PendingCommand command)
    {
        Clear(); Label("Xác nhận giao dịch kho kính"); base.Summary("glassConfirmationSummary", command.Summary);
        Label("Sau khi gửi, nếu mất kết nối, giữ nguyên giao dịch và thử lại để nhận kết quả đã lưu. Không tạo giao dịch mới khi chưa rõ kết quả.");
        Button("glassConfirmButton", "Xác nhận ghi giao dịch", async () =>
        {
            // Capture the server identity before sending: replay keys are actor scoped.
            var identity = await Request(HttpMethod.Get, "auth/employees/me"); pendingActorId = Id(identity);
            if (pendingActorId <= 0) throw new JsonException("Missing employee identity");
            pending = command; await SendPendingAsync();
        });
        Button("glassCancelConfirmButton", "Quay lại kho", LoadAsync);
        Status.Text = "Kiểm tra thông tin rồi xác nhận. Chưa gửi giao dịch.";
    }
    private void PendingView()
    {
        Clear(); Label("Chưa xác định giao dịch đã được ghi hay chưa"); base.Summary("glassPendingSummary", pending!.Summary).ForeColor = DesktopTheme.Warning;
        Button("glassRetryButton", "Thử lại giao dịch đã gửi", SendPendingAsync);
        Label("Nếu phiên hết hạn: đăng nhập lại bằng đúng tài khoản đã gửi. Giao dịch, mã và phiên bản gốc được giữ nguyên.");
        var username = TextField("glassPendingUsername", "Tên đăng nhập tài khoản đã gửi");
        var password = TextField("glassPendingPassword", "Mật khẩu"); password.UseSystemPasswordChar = true; password.MaxLength = 128;
        Button("glassPendingLoginButton", "Đăng nhập lại, giữ nguyên giao dịch", async () =>
        {
            try
            {
                using var candidate = new EmployeeApi(LifetimeToken);
                var token = await candidate.SendAsync<EmployeeToken>(HttpMethod.Post, "api/v1/auth/employees/login", new { username = username.Text.Trim(), password = password.Text });
                if (token is null || token.MustChangePassword) { Result(OperationResult.Denied, "Tài khoản cần đổi mật khẩu trước khi tiếp tục; giao dịch gốc vẫn được giữ."); return; }
                candidate.SetToken(token.AccessToken);
                var profile = await candidate.SendAsync<EmployeeProfile>(HttpMethod.Get, "api/v1/auth/employees/me");
                bool allowed = profile?.Has(pending!.Path == "glasses/transactions" ? "glass.adjust" : "glass.return") == true;
                if (profile is null || profile.Id != pendingActorId || profile.MustChangePassword || !allowed)
                { Result(OperationResult.Denied, "Phải đăng nhập đúng tài khoản đã gửi và có quyền cho giao dịch này. Chưa đổi phiên hay giao dịch gốc."); return; }
                Api.SetToken(token.AccessToken); Result(OperationResult.Success, "Đã đăng nhập lại đúng tài khoản. Chọn Thử lại giao dịch đã gửi để nhận kết quả gốc.");
            }
            catch (EmployeeApiException e) { Result(OperationResult.TitleFor(e), e.Message + " Giao dịch và phiên gốc vẫn được giữ; kiểm tra tài khoản rồi đăng nhập lại."); }
            finally { password.Clear(); }
        });
        Status.Text = "Giữ nguyên số lượng, lý do, đợt, mã giao dịch và phiên bản gốc. Chỉ thử lại giao dịch này trước khi làm tiếp hoặc đóng.";
    }
    private async Task RestoreRejectedInputAsync(PendingCommand command)
    {
        var body = JsonNode.Parse(command.BodyJson)!;
        if (command.Path == "glasses/transactions")
        {
            long? show = body["showtimeId"]?.GetValue<long>();
            await AdjustmentAsync(show);
            ((ComboBox)Content.Controls.Find("glassOperation", true).Single()).SelectedValue = S(body, "operation");
            ((NumericUpDown)Content.Controls.Find("glassQuantity", true).Single()).Value = N(body, "quantity");
            ((TextBox)Content.Controls.Find("glassReason", true).Single()).Text = command.EnteredReason ?? S(body, "reason");
        }
        else
        {
            long show = long.Parse(command.Path.Split('/')[2], System.Globalization.CultureInfo.InvariantCulture);
            await ReturnDetailAsync(show);
            if (Content.Controls.Find("glassIssuedCount", true).FirstOrDefault() is NumericUpDown issued) issued.Value = N(body, "issuedCount");
            if (Content.Controls.Find("glassReturnedCount", true).FirstOrDefault() is NumericUpDown returned) returned.Value = N(body, "returnedCount");
        }
    }
    private void RejectedDraft(PendingCommand command)
    {
        var body = JsonNode.Parse(command.BodyJson)!;
        bool stock = command.Path == "glasses/transactions";
        Clear(); Label("Bản nháp giao dịch đã bị từ chối; chưa ghi dữ liệu.");
        Label("Có thể sửa các giá trị bên dưới rồi khôi phục biểu mẫu. Thao tác khôi phục chỉ đọc dữ liệu, không gửi lại giao dịch.");
        NumericUpDown first, second = null!;
        TextBox? reason = null;
        if (stock)
        {
            Label(S(body, "operation") switch { "ReceiveReady" => "Nhập thêm Sẵn sàng", "ReadyToDamagedLost" => "Sẵn sàng → Hỏng/Mất", _ => "Hỏng/Mất → Sẵn sàng (sửa ghi nhận)" });
            if (body["showtimeId"] is not null) Label($"Liên kết suất {S(body, "showtimeId")}");
            first = Number("glassQuantity", "Số lượng", N(body, "quantity"), int.MaxValue);
            reason = TextField("glassReason", "Lý do", command.EnteredReason ?? S(body, "reason"), multiline: true); reason.MaxLength = 500;
        }
        else
        {
            Label($"Hoàn kính suất {command.Path.Split('/')[2]}");
            first = Number("glassIssuedCount", "Số kính đã phát", N(body, "issuedCount"), int.MaxValue);
            second = Number("glassReturnedCount", "Số kính thu về", N(body, "returnedCount"), int.MaxValue);
        }
        Button("glassRestoreDraftButton", "Khôi phục biểu mẫu với dữ liệu đã nhập", async () =>
        {
            if (stock) { body["quantity"] = (int)first.Value; body["reason"] = reason!.Text.Trim(); }
            else { body["issuedCount"] = (int)first.Value; body["returnedCount"] = (int)second.Value; }
            var draft = command with { BodyJson = body.ToJsonString(), EnteredReason = reason?.Text };
            try { await RestoreRejectedInputAsync(draft); }
            catch (Exception e) when (e is EmployeeApiException { Status: not HttpStatusCode.Unauthorized } or HttpRequestException or OperationCanceledException or JsonException or IOException or InvalidOperationException or FormatException)
            { RejectedDraft(draft); throw; }
        });
    }
    private async Task SendPendingAsync()
    {
        var command = pending!;
        try
        {
            var response = await Request(HttpMethod.Post, command.Path, JsonNode.Parse(command.BodyJson), command.StockRevision);
            // Only a completely parsed success response resolves an uncertain commit.
            if (response?["stock"] is not JsonObject resultStock || resultStock["readyCount"] is null || resultStock["damagedLostCount"] is null || resultStock["revision"] is null || response["affectedShowtimes"] is not JsonArray)
                throw new JsonException("Incomplete command response");
            if (resultStock["readyCount"]!.GetValue<int>() < 0 || resultStock["damagedLostCount"]!.GetValue<int>() < 0 || resultStock["revision"]!.GetValue<long>() <= 0
                || Id(response[command.Path == "glasses/transactions" ? "transaction" : "return"]) <= 0)
                throw new JsonException("Invalid command snapshot");
            pending = null; Clear(); Summary(response["stock"]); Navigation();
            if (response["return"] is JsonObject result) Label($"Hoàn trả thành công: phát {N(result, "issuedCount")}, thu {N(result, "returnedCount")}, đã ghi nhận {N(result, "previouslyAccountedLoss")}, trừ thêm {N(result, "additionalLoss")}.");
            var affected = response["affectedShowtimes"] as JsonArray ?? [];
            if (affected.Count > 0) Grid(affected, ("showtimeId", "Suất bị ảnh hưởng"), ("scheduledDemand", "Theo lịch"), ("soldDemand", "Theo vé"), ("readyCount", "Sẵn sàng"));
            Result(OperationResult.Success, affected.Count == 0 ? "Giao dịch hoàn thành. Kết quả retry dùng đúng snapshot đã ghi." : $"Giao dịch hoàn thành. Cảnh báo {affected.Count} suất thiếu/rủi ro kính; không tự hủy vé hoặc suất.");
        }
        catch (EmployeeApiException e) when ((int)e.Status is >= 400 and < 500 && e.Status is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests))
        {
            pending = null;
            try { await RestoreRejectedInputAsync(command); }
            catch (Exception recovery) when (recovery is EmployeeApiException { Status: not HttpStatusCode.Unauthorized } or HttpRequestException or OperationCanceledException or JsonException or IOException or InvalidOperationException or FormatException)
            {
                RejectedDraft(command);
                Result(OperationResult.TitleFor(e), e.Message + " Giao dịch chưa được ghi. Không tải được dữ liệu phục hồi; bản nháp được giữ để sửa hoặc khôi phục biểu mẫu.");
                return;
            }
            Result(OperationResult.TitleFor(e), e.Message + " Giao dịch chưa được ghi. Dữ liệu nhập được giữ để kiểm tra và sửa.");
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or IOException or EmployeeApiException or InvalidOperationException or FormatException)
        {
            PendingView();
            Result(e is EmployeeApiException apiError ? OperationResult.TitleFor(apiError) : OperationResult.Error, "Chưa xác định kết quả giao dịch. Giao dịch gốc được giữ; dùng Thử lại giao dịch trước khi làm tiếp.");
        }
    }
}
