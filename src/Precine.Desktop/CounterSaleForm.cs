using System.Diagnostics;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;

namespace Precine.Desktop;

internal sealed partial class CounterSaleForm : ManagementForm
{
    internal override bool ClosingAsynchronously => closing && !allowClose;
    protected override bool SearchableGrids => false;
    protected override bool StretchGrids => false;
    protected override bool StickyActions => true;
    protected override bool DisableContentWhileBusy => stage != "seats";
    private readonly Label countdown = new() { Name = "holdCountdown", Dock = DockStyle.Top, Height = 44, Padding = new Padding(18, 10, 18, 0), Text = "Chọn ghế đầu tiên để bắt đầu giữ ghế 5 phút." };
    private readonly Label connection = new() { Name = "seatConnection", Dock = DockStyle.Top, Height = 30, Padding = new Padding(18, 0, 18, 0), Text = "Đồng bộ ghế: chưa kết nối" };
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 1000 };
    private readonly Stopwatch serverElapsed = new();
    private DateTimeOffset serverNow;
    private JsonNode? map, hold, quote;
    private long showtimeId;
    private readonly Dictionary<string, int> counts = new();
    private readonly List<long> selected = new();
    private readonly Dictionary<long, string> assignments = new();
    private HubConnection? hub;
    private volatile bool refreshNeeded;
    private bool connecting, closing, allowClose;
    private string stage = "catalog";
    private string? paymentKey;
    private object? pendingPayment;
    private bool quoteNeedsReview;
    private Dictionary<long, NumericUpDown>? foodInputs;
    private Dictionary<long, string>? foodNames;
    private TableLayoutPanel? actionFooter;
    private FlowLayoutPanel? leftActions, rightActions;
    private JsonNode? receiptView;
    private readonly FlowLayoutPanel steps = new() { Name = "saleStepBar", Dock = DockStyle.Top, Height = 42, WrapContents = false, BackColor = DesktopTheme.Surface, Padding = new Padding(12, 4, 0, 0) };
    private readonly Label saleProgress = new() { Name = "saleProgress", AutoSize = true, Font = DesktopTheme.Section, ForeColor = DesktopTheme.Primary, MaximumSize = new Size(248, 0) };
    private readonly Label saleContext = new() { Name = "saleContext", AutoSize = true, ForeColor = DesktopTheme.Text, MaximumSize = new Size(248, 0) };
    private readonly Label saleSelection = new() { Name = "saleSelection", AutoSize = true, ForeColor = DesktopTheme.Muted, MaximumSize = new Size(248, 0) };
    private readonly Label saleTotal = new() { Name = "saleTotal", AutoSize = true, Font = DesktopTheme.Section, ForeColor = DesktopTheme.Text, MaximumSize = new Size(248, 0) };

    public CounterSaleForm(EmployeeApi api) : base(api, "Precine • Bán vé tại quầy")
    {
        var holdBar = new TableLayoutPanel { Dock = DockStyle.Top, Height = 42, ColumnCount = 2, BackColor = DesktopTheme.Elevated };
        holdBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65)); holdBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
        countdown.Dock = connection.Dock = DockStyle.Fill; countdown.Padding = connection.Padding = new Padding(12, 10, 0, 0);
        holdBar.Controls.Add(countdown, 0, 0); holdBar.Controls.Add(connection, 1, 0);
        Controls.Add(holdBar); Controls.Add(steps);
        ClientSize = new Size(1280, 900); MinimumSize = new Size(1180, 820);
        countdown.BackColor = DesktopTheme.Elevated; countdown.ForeColor = DesktopTheme.Warning;
        connection.BackColor = DesktopTheme.Surface; connection.ForeColor = DesktopTheme.Muted;
        var summary = new FlowLayoutPanel { Name = "saleSummaryPanel", AccessibleName = "Tóm tắt giao dịch", Dock = DockStyle.Right, Width = 290, Padding = new Padding(18), BackColor = DesktopTheme.Surface, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        summary.Controls.Add(new Label { Text = "ĐƠN HÀNG", AutoSize = true, Font = DesktopTheme.Caption, ForeColor = DesktopTheme.Muted, Margin = new Padding(0, 0, 0, 16) });
        foreach (var label in new[] { saleContext, saleSelection, saleTotal }) { label.Margin = new Padding(0, 0, 0, 24); summary.Controls.Add(label); }
        steps.Controls.Add(saleProgress);
        Controls.Add(summary);
        BusyChanged += (_,_) => { if (actionFooter is not null) actionFooter.Enabled = !busy && !closing; };
        Label("Chọn phim và suất chiếu để bắt đầu giao dịch.");
        Button("initialRetryButton", "Tải phim / thử lại", LoadMoviesAsync);
        UpdateSaleSummary();
        timer.Tick += async (_, _) =>
        {
            UpdateCountdown();
            if (closing || busy || showtimeId == 0) return;
            if (refreshNeeded || (hold is not null && Remaining <= TimeSpan.Zero))
            { refreshNeeded = false; await RunSaleBackground(RefreshMapAsync); }
            if (hub is not null && hub.State == HubConnectionState.Disconnected && !connecting) await ConnectAsync();
        };
        Shown += async (_, _) => { timer.Start(); await RunSale(LoadMoviesAsync); };
        FormClosing += async (_, args) =>
        {
            if (allowClose) return;
            args.Cancel = true;
            if (closing) return;
            closing = true; timer.Stop(); Content.Enabled = false; DisableActions();
            // Do not cancel the form lifetime before attempting best-effort early release.
            try
            {
                var deadline = DateTime.UtcNow.AddSeconds(21);
                while (busy && DateTime.UtcNow < deadline) await Task.Delay(25);
                await ReleaseAsync();
            }
            catch (Exception error) when (error is EmployeeApiException or HttpRequestException or OperationCanceledException) { }
            finally
            {
                try { if (hub is not null) await hub.DisposeAsync(); }
                catch (OperationCanceledException) { }
                allowClose = true; Close();
            }
        };
        FormClosed += (_, _) => timer.Dispose();
    }
    private new Button Button(string id, string text, Func<Task> action)
    {
        if (actionFooter is null)
        {
            actionFooter = new TableLayoutPanel { Name = "saleActions", Dock = DockStyle.Bottom, Height = 66, ColumnCount = 2, BackColor = DesktopTheme.Surface, Padding = new Padding(16,8,16,0), Enabled = !busy };
            actionFooter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50)); actionFooter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
            leftActions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            rightActions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, FlowDirection = FlowDirection.RightToLeft };
            actionFooter.Controls.Add(leftActions,0,0); actionFooter.Controls.Add(rightActions,1,0); Controls.Add(actionFooter); actionFooter.BringToFront();
        }
        bool primary = id is "loadSaleShowtimesButton" or "chooseSaleShowtimeButton" or "assignSaleTypesButton" or "quoteSaleButton" or "saveSaleFoodButton" or "collectPaymentButton" or "newCounterSaleButton";
        var button = new Button { Name = id, AccessibleName = text, Text = text };
        if (id is "chooseSaleShowtimeButton" or "assignSaleTypesButton" or "quoteSaleButton" or "saveSaleFoodButton" or "collectPaymentButton")
            button.Enabled = Api.Can("counter.sell");
        DesktopTheme.Button(button,primary); if (primary) button.MinimumSize = new Size(190,44);
        button.Click += async (_,_) => await RunSale(action);
        (primary ? rightActions! : leftActions!).Controls.Add(button);
        return button;
    }
    private Task RunSale(Func<Task> action) => closing ? Task.CompletedTask : Run(() => HandleSaleAsync(action));
    private Task RunSaleBackground(Func<Task> action) => closing ? Task.CompletedTask : RunBackground(() => HandleSaleAsync(action));
    private async Task HandleSaleAsync(Func<Task> action)
    {
            try { await action(); }
            catch (EmployeeApiException error) when (error.Code is "HOLD_EXPIRED" or "SESSION_NOT_FOUND" or "HOLD_NOT_FOUND")
            {
                hold = quote = null; selected.Clear(); assignments.Clear(); paymentKey = null; pendingPayment = null;
                await RefreshMapAsync();
                if (!IsDisposed) Result(OperationResult.Conflict, "Phiên giữ ghế đã hết hạn. Chọn lại ghế để bắt đầu phiên mới.");
            }
            catch (EmployeeApiException error) when (error.Code == "QUOTE_CHANGED")
            {
                quoteNeedsReview = true;
                paymentKey = null; pendingPayment = null;
                quote = await Request(HttpMethod.Get, $"booking/sessions/{S(hold, "id")}/quote"); SyncClock(quote);
                ShowPayment(); Result(OperationResult.Conflict, "Giá đã đổi. Kiểm tra báo giá mới rồi xác nhận lại. Thời gian giữ ghế giữ nguyên.");
            }
            catch (EmployeeApiException error) when (error.Code == "CUSTOMER_TYPE_NOT_ALLOWED")
            {
                paymentKey = null; pendingPayment = null;
                quote = null; await RefreshMapAsync(); ShowAssignments(); Result(OperationResult.Conflict, "Phân loại tuổi đã thay đổi. Gán lại loại vé hợp lệ trước khi thanh toán.");
            }
            catch (EmployeeApiException error) when (error.Code == "FOOD_HIDDEN")
            {
                paymentKey = null; pendingPayment = null; quote = null;
                await ShowFoodAsync(); Result(OperationResult.Conflict, "Có món F&B bị ẩn. Chủ động bỏ hoặc đổi món rồi lấy báo giá mới. Hạn giữ ghế không đổi.");
            }
            catch (EmployeeApiException error) when (error.Code is "SEAT_UNAVAILABLE" or "SEAT_CONFLICT" or "REVISION_CONFLICT")
            { await RefreshMapAsync(); Result(OperationResult.Conflict, "Ghế hoặc phiên đã thay đổi. Sơ đồ đã tải lại; kiểm tra trước khi chọn tiếp."); }
            catch (EmployeeApiException error) when (error.Code is "SHOWTIME_NOT_FOUND" or "SHOWTIME_NOT_OPEN")
            {
                hold = quote = null; selected.Clear(); assignments.Clear(); paymentKey = null; pendingPayment = null;
                await StopRealtimeAsync(); showtimeId = 0; await LoadMoviesAsync();
                Result(OperationResult.Conflict, "Suất không còn mở bán hoặc đã được xóa. Chọn lại phim / suất.");
            }
    }
    private async Task<JsonNode?> Send(HttpMethod method, string path, object? body = null, long? revision = null) => await Request(method, "booking/" + path, body, revision);
    private new void Clear()
    {
        seatButtons.Clear(); seatQuantities.Clear(); seatGrid = null; seatCountTotal = null;
        actionFooter?.Dispose(); actionFooter = null; leftActions = rightActions = null;
        base.Clear(); UpdateSaleSummary();
        var heading = Content.Controls.Find("pageHeading", true).OfType<Label>().FirstOrDefault();
        if (heading is not null) { heading.Text = StepTitle; heading.Font = DesktopTheme.Section; }
        if (Content.Controls.Find("pageHeader", false).FirstOrDefault() is { } header) header.Height = 36;
    }
    private string StepTitle => stage switch { "catalog" => "Chọn phim", "showtimes" => "Chọn suất", "seats" => "Chọn ghế", "assignments" => "Loại vé", "food" => "F&B", "payment" => "Thanh toán", _ => "Biên nhận" };
    private void CompactGrids()
    {
        foreach (var grid in Content.Controls.OfType<DataGridView>())
            grid.Height = Math.Clamp(64 + grid.Rows.Count * 42, 106, 240);
    }
    private void UpdateSaleSummary()
    {
        connection.Visible = showtimeId != 0 && stage is not "catalog" and not "showtimes";
        foreach (var label in new[] { saleProgress, saleContext, saleSelection, saleTotal }) label.UseMnemonic = false;
        var names = new[] { "Phim", "Suất", "Ghế", "Loại vé", "F&B", "Thanh toán" };
        var index = Array.IndexOf(new[] { "catalog", "showtimes", "seats", "assignments", "food", "payment" }, stage);
        saleProgress.MaximumSize = Size.Empty; saleProgress.Font = DesktopTheme.Strong;
        saleProgress.Text = string.Join("  ›  ", names.Select((name, i) => i == index ? "[ " + name + " ]" : i < index || stage == "receipt" ? "✓ " + name : name));
        saleContext.Text = map is null || stage is "catalog" or "showtimes" ? "" : $"{S(map, "movieTitle")}\n{S(map, "roomName")} · {S(map, "formatCode")}\n{LocalTime(map, "startsAtUtc"):HH:mm · dd/MM/yyyy}";
        var seats = Rows(map?["seats"]).OfType<JsonObject>().Where(seat => selected.Contains(Id(seat))).Select(seat => S(seat, "code") + (assignments.TryGetValue(Id(seat), out var type) ? " · " + DesktopTheme.TicketType(type) : ""));
        saleSelection.Text = stage == "receipt" ? $"Đã phát hành {Rows(receiptView?["tickets"]).Count} vé" : stage is "catalog" or "showtimes" ? "" : $"Vé yêu cầu: {TicketCount}\nGhế đã chọn: {selected.Count}\n" + string.Join(", ", seats);
        var foodLines = stage == "food" && foodInputs is not null && foodNames is not null
            ? foodInputs.Where(x=>x.Value.Value>0).Select(x=>$"{foodNames.GetValueOrDefault(x.Key)} × {x.Value.Value} (chưa lưu)")
            : Rows(hold?["cart"]).OfType<JsonObject>().Select(item => $"{S(item, "name")} × {N(item, "quantity")}");
        if (foodLines.Any()) saleSelection.Text += "\n\nF&B\n" + string.Join("\n", foodLines);
        var pricing = stage == "receipt" ? receiptView : quote;
        saleTotal.Text = pricing is null ? "" : $"{(stage == "receipt" ? "Đã thanh toán" : stage == "food" ? "Báo giá đã lưu" : "Tổng báo giá")}\n{DesktopTheme.Money(N(pricing, "total"))}\nVé: {DesktopTheme.Money(N(pricing, "ticketTotal", N(pricing, "total")))}\nF&B: {DesktopTheme.Money(N(pricing, "foodTotal"))}";
    }
    private void SyncClock(JsonNode? data)
    {
        if (DateTimeOffset.TryParse(S(data, "serverNowUtc"), out var value)) { serverNow = value; serverElapsed.Restart(); }
        UpdateCountdown();
    }
    private TimeSpan Remaining => DateTimeOffset.TryParse(S(hold, "expiresAtUtc"), out var end) ? end - serverNow - serverElapsed.Elapsed : TimeSpan.Zero;
    private void UpdateCountdown()
    {
        if (IsDisposed || closing) return;
        UpdateSaleSummary();
        countdown.Text = hold is null ? "Chưa giữ ghế • tối đa 20 vé, cùng một suất." : Remaining > TimeSpan.Zero
            ? $"Giữ ghế còn {(int)Math.Ceiling(Remaining.TotalSeconds) / 60:00}:{(int)Math.Ceiling(Remaining.TotalSeconds) % 60:00} • Không gia hạn khi đổi bước."
            : "Đã đến hạn giữ ghế • đang kiểm tra trạng thái…";
        countdown.ForeColor = hold is null ? DesktopTheme.Muted : Remaining <= TimeSpan.Zero ? DesktopTheme.Error : Remaining.TotalSeconds <= 60 ? DesktopTheme.Warning : DesktopTheme.Text;
        var pay = Controls.Find("collectPaymentButton", true).FirstOrDefault();
        if (pay is not null) pay.Enabled = hold is not null && quote is not null && (pendingPayment is not null || Remaining > TimeSpan.Zero);
    }
    private async Task LoadMoviesAsync()
    {
        stage = "catalog"; Clear(); Label("1. Chọn phim → ngày → định dạng → suất chiếu");
        var movies = new List<JsonObject>(); var page = 1;
        while (true)
        {
            var data = await Request(HttpMethod.Get, $"catalog/movies?page={page++}&pageSize=100"); movies.AddRange(Rows(data).OfType<JsonObject>());
            if (Rows(data).Count == 0 || movies.Count >= N(data, "total")) break;
        }
        var movie = Select("saleMovie", "Phim", movies.Select(x => (Id(x).ToString(), $"{S(x, "title")} • {S(x, "ageRatingCode")}")));
        var search = new TextBox { Name = "saleMovieSearch", AccessibleName = "Tìm phim theo tên", PlaceholderText = "Tìm phim theo tên…", Width = 420 };
        Content.Controls.Add(search);
        movie.Parent!.Visible = false;
        var moviesGrid = Gallery("saleMovieGallery", DesktopTheme.SaleCardWidth, DesktopTheme.SaleMovieCardHeight);
        foreach (var item in movies)
        {
            var card = new Panel { Width = DesktopTheme.SaleCardWidth, Height = DesktopTheme.SaleMovieCardHeight, BackColor = DesktopTheme.Surface, Margin = new Padding(0, 0, 12, 12), Tag = S(item, "title") };
            var poster = Poster(S(item, "posterPath")); poster.SetBounds(12, 12, 80, 140); card.Controls.Add(poster);
            var title = CardLabel(S(item, "title"), 104, 12, 134, 95, true); card.Controls.Add(title);
            card.Controls.Add(CardLabel($"{S(item, "ageRatingCode")} · {N(item, "durationMinutes")} phút", 104, 108, 134, 44));
            var choose = CardButton("Chọn phim", 12, 220, 226);
            choose.Click += async (_, _) => { movie.SelectedValue = Id(item).ToString(); await RunSale(() => ShowShowtimesAsync(Id(item))); };
            card.Controls.Add(choose); moviesGrid.Controls.Add(card);
        }
        search.TextChanged += (_, _) => { foreach (Control card in moviesGrid.Controls) card.Visible = ((string)card.Tag!).Contains(search.Text, StringComparison.CurrentCultureIgnoreCase); SizeGallery(moviesGrid, DesktopTheme.SaleCardWidth, DesktopTheme.SaleMovieCardHeight); };
        SizeGallery(moviesGrid, DesktopTheme.SaleCardWidth, DesktopTheme.SaleMovieCardHeight);
        Button("loadSaleShowtimesButton", "Chọn ngày và suất", async () =>
        {
            if (!long.TryParse(SelectedValue(movie), out var id)) { Result(OperationResult.Invalid, "Không có phim để chọn."); return; }
            await ShowShowtimesAsync(id);
        });
        Status.Text = "Bán vé tại quầy dành cho Staff. F&B bán kèm vé; lịch sử và in lại trong màn Lịch sử giao dịch.";
    }
    private async Task ShowShowtimesAsync(long movieId)
    {
        var shows = Rows(await Request(HttpMethod.Get, $"catalog/movies/{movieId}/showtimes")).OfType<JsonObject>().ToList();
        stage = "showtimes"; Clear(); Label("2. Chọn ngày / định dạng / suất mở bán");
        string Day(JsonObject s) => LocalTime(s, "startsAtUtc").ToString("yyyy-MM-dd");
        var day = Select("saleDay", "Ngày", shows.Select(Day).Distinct().Order().Select(x => (x, x)));
        var format = Select("saleFormat", "Định dạng", []);
        var show = Select("saleShowtime", "Suất", []);
        day.Parent!.Visible = false; format.Parent!.Visible = false; show.Parent!.Visible = false;
        var days = Gallery("saleDayChoices", 120, 44);
        var formats = Gallery("saleFormatChoices", 120, 44);
        var showCards = Gallery("saleShowtimeChoices", 220, 88);
        void FillShows()
        {
            SetChoices(show, shows.Where(x => Day(x) == SelectedValue(day) && S(x, "formatCode") == SelectedValue(format))
                .Select(x => new Choice(Id(x).ToString(), $"{LocalTime(x, "startsAtUtc"):HH:mm} • {S(x, "roomName")} • {S(x, "formatCode")}")).ToList());
        }
        void DrawShows()
        {
            foreach (Control child in showCards.Controls.Cast<Control>().ToArray()) child.Dispose();
            foreach (var item in shows.Where(x => Day(x) == SelectedValue(day) && S(x, "formatCode") == SelectedValue(format)))
            {
                var choose = CardButton($"{LocalTime(item, "startsAtUtc"):HH:mm} · {S(item, "roomName")}\n{S(item, "formatCode")}", 0, 0, 220);
                choose.Height = 76;
                var past = LocalTime(item, "startsAtUtc") <= LocalNow || S(item, "isOpenForSale").Equals("false",StringComparison.OrdinalIgnoreCase);
                choose.Enabled = !past;
                if (past) choose.Text += " · Không mở bán";
                choose.Tag = Id(item).ToString();
                choose.Click += (_, _) => { show.SelectedValue = Id(item).ToString(); HighlightChoice(showCards, SelectedValue(show)); };
                showCards.Controls.Add(choose);
            }
            SizeGallery(showCards, 220, 88);
            HighlightChoice(showCards, SelectedValue(show));
        }
        void FillFormats() { SetChoices(format, shows.Where(x => Day(x) == SelectedValue(day)).Select(x => S(x, "formatCode")).Distinct().Select(x => new Choice(x, x)).ToList()); FillShows(); }
        void DrawFormats()
        {
            foreach (Control child in formats.Controls.Cast<Control>().ToArray()) child.Dispose();
            foreach (var code in shows.Where(x => Day(x) == SelectedValue(day)).Select(x => S(x, "formatCode")).Distinct())
            { var chip = CardButton(code, 0, 0, 108); chip.Tag = code; chip.Click += (_, _) => format.SelectedValue = code; formats.Controls.Add(chip); }
            SizeGallery(formats, 120, 44);
            HighlightChoice(formats, SelectedValue(format));
        }
        day.SelectedValueChanged += (_, _) => { FillFormats(); DrawFormats(); DrawShows(); HighlightChoice(days, SelectedValue(day)); };
        format.SelectedValueChanged += (_, _) => { FillShows(); DrawShows(); HighlightChoice(formats, SelectedValue(format)); };
        FillFormats(); DrawFormats(); DrawShows();
        foreach (var value in shows.Select(Day).Distinct().Order())
        { var chip = CardButton(DateTime.Parse(value).ToString("dd/MM"), 0, 0, 108); chip.Tag = value; chip.Click += (_, _) => day.SelectedValue = value; days.Controls.Add(chip); }
        SizeGallery(days, 120, 44);
        HighlightChoice(days, SelectedValue(day));
        Button("chooseSaleShowtimeButton", "Chọn ghế", async () =>
        {
            if (!long.TryParse(SelectedValue(show), out var id)) { Result(OperationResult.Invalid, "Không có suất mở bán phù hợp."); return; }
            await ReleaseAsync(); if (showtimeId != id) counts.Clear(); showtimeId = id; map = await Send(HttpMethod.Get, $"showtimes/{id}/seats"); SyncClock(map);
            if (!string.Equals(S(map, "isOpenForSale"), "true", StringComparison.OrdinalIgnoreCase)) { Result(OperationResult.Conflict, "Suất đã đóng bán. Chọn lại suất."); return; }
            if (counts.Count == 0) counts["Adult"] = 1;
            await StartRealtimeAsync(); ShowSeats();
        });
        Button("saleCatalogBackButton", "Quay lại phim", LoadMoviesAsync);
    }
    private bool AllowsChild => string.Equals(S(map, "allowsChild"), "true", StringComparison.OrdinalIgnoreCase);
    private int TicketCount => counts.Values.Sum();
    private async Task ChangeCountAsync(string code, int value)
    {
        var next = counts.ToDictionary(x => x.Key, x => x.Value); next[code] = value;
        var total = next.Values.Sum();
        if (total > 20) { Result(OperationResult.Invalid, "Tối đa 20 vé."); return; }
        if (total < selected.Count) { Result(OperationResult.Invalid, "Cần bỏ bớt ghế trước khi giảm số vé."); return; }
        if (total < 1) { Result(OperationResult.Invalid, "Cần chọn ít nhất 1 vé."); return; }
        if (hold is not null)
        {
            if (string.Equals(S(hold, "requiresAssignmentChange"), "true", StringComparison.OrdinalIgnoreCase))
            { ShowAssignments(); Result(OperationResult.Conflict, "Phân loại tuổi đã thay đổi. Gán lại loại vé hợp lệ trước khi đổi số lượng."); return; }
            var types = AllocateTypes(selected, next);
            hold = await Send(HttpMethod.Put, $"sessions/{S(hold, "id")}", new { showtimeId, seatIds = selected.ToArray(), customerTypes = types }, Revision(hold));
            ApplyHold(); quote = hold?["quote"]?.DeepClone(); SyncClock(hold); paymentKey = null;
        }
        counts.Clear(); foreach (var item in next) counts[item.Key] = item.Value;
        ShowSeats();
    }
    private string[] AllocateTypes(IReadOnlyList<long> seats, Dictionary<string, int> limits)
    {
        var remaining = limits.ToDictionary(x => x.Key, x => x.Value);
        var types = new string[seats.Count];
        for (int i = 0; i < seats.Count; i++)
            if (assignments.TryGetValue(seats[i], out var type) && remaining.GetValueOrDefault(type) > 0)
            { types[i] = type; remaining[type]--; }
        for (int i = 0; i < seats.Count; i++)
            if (types[i] is null)
            { var type = remaining.First(x => x.Value > 0).Key; types[i] = type; remaining[type]--; }
        Debug.Assert(types.GroupBy(x => x).All(x => x.Count() <= limits.GetValueOrDefault(x.Key)));
        return types;
    }
    private async Task RestartAsync() { await ReleaseAsync(); await StopRealtimeAsync(); showtimeId = 0; counts.Clear(); await LoadMoviesAsync(); }
    private void ShowSeats()
    {
        var structure = Rows(map?["seats"]).OfType<JsonObject>()
            .Select(seat => (Id(seat), S(seat, "code"), S(seat, "rowLetter"), N(seat, "seatNumber"), S(seat, "tier"))).ToArray();
        if (stage == "seats" && seatGrid is { IsDisposed: false } && seatViewShowtime == showtimeId
            && seatViewAllowsChild == AllowsChild && seatStructure.SequenceEqual(structure))
        { UpdateSeatView(); return; }
        stage = "seats"; Clear();
        seatStructure = structure; seatViewShowtime = showtimeId; seatViewAllowsChild = AllowsChild;
        if (Content.Controls.Find("pageHeading", true).FirstOrDefault() is Label heading)
            heading.Text = $"3. Ghế {selected.Count}/{TicketCount} • {S(map, "movieTitle")} • {S(map, "roomName")}";
        SeatCounts();
        var legend = new FlowLayoutPanel { Width = 780, Height = 34, WrapContents = false };
        foreach (var (text, color) in new[] { ("Trống", DesktopTheme.Elevated), ("Đang chọn", DesktopTheme.Selection), ("Đang giữ / Đã bán", Color.LightGray), ("VIP", DesktopTheme.Selection), ("Thường", DesktopTheme.Surface) })
        { var chip = CardLabel(text, 0, 0, text.Length > 14 ? 180 : 105, 30); chip.BackColor = color; legend.Controls.Add(chip); }
        Content.Controls.Add(legend); legend.Margin = new Padding(0, 0, 0, 4);
        var screen = new Label { Text = "MÀN HÌNH", TextAlign = ContentAlignment.MiddleCenter, Width = 900, Height = 32, BackColor = DesktopTheme.Sidebar, ForeColor = Color.White }; Content.Controls.Add(screen);
        screen.ForeColor = Color.White;
        var grid = new TableLayoutPanel { Name = "saleSeatMap", AccessibleName = "Sơ đồ 100 ghế", ColumnCount = 12, RowCount = 10, Width = 780, Height = 350, MinimumSize = new Size(620, 300), Margin = new Padding(0, 8, 0, 16) };
        seatGrid = grid;
        grid.SuspendLayout();
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 24));
        for (var i = 0; i < 10; i++) { grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 10)); grid.RowStyles.Add(new RowStyle(SizeType.Percent, 10)); }
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 24));
        for (int row = 0; row < 10; row++)
        { var name = ((char)('A' + row)).ToString(); grid.Controls.Add(CardLabel(name,0,0,24,30),0,row); grid.Controls.Add(CardLabel(name,0,0,24,30),11,row); }
        foreach (var seat in Rows(map?["seats"]).OfType<JsonObject>())
        {
            var id = Id(seat); var state = S(seat, "state"); var mine = selected.Contains(id);
            var button = new Button { Name = "saleSeat" + S(seat, "code"), AccessibleName = $"{S(seat, "code")} {S(seat, "tier")} {state}", Text = N(seat, "seatNumber").ToString(), Dock = DockStyle.Fill, Font = DesktopTheme.Seat, Margin = new Padding(3), Enabled = state is "Available" or "Mine", FlatStyle = FlatStyle.Flat, BackColor = mine ? DesktopTheme.Primary : state is "Held" or "Sold" ? Color.LightGray : DesktopTheme.Elevated, ForeColor = mine ? Color.White : state is "Held" or "Sold" ? DesktopTheme.Muted : DesktopTheme.Text };
            button.FlatAppearance.BorderSize = 2;
            button.FlatAppearance.BorderColor = S(seat, "tier") == "VIP" ? Color.FromArgb(130, 114, 160) : Color.FromArgb(146, 169, 180);
            button.Click += async (_, _) => await RunSale(() => ToggleSeatAsync(id));
            seatButtons[id] = button;
            var row = S(seat, "rowLetter").FirstOrDefault() - 'A'; var column = (int)N(seat, "seatNumber") - 1;
            if (row is >= 0 and < 10 && column is >= 0 and < 10) grid.Controls.Add(button, column + 1, row);
        }
        grid.ResumeLayout(true);
        Content.Controls.Add(grid); grid.Margin = new Padding(0, 0, 0, 4);
        Button("assignSaleTypesButton", "Gán loại vé và xem giá", () =>
        {
            if (selected.Count != TicketCount) { Result(OperationResult.Invalid, "Số ghế phải bằng tổng số vé đã chọn."); return Task.CompletedTask; }
            ShowAssignments(); return Task.CompletedTask;
        }).Enabled = selected.Count == TicketCount && hold is not null;
        Button("refreshSaleSeatsButton", "Tải lại trạng thái ghế", RefreshMapAsync);
        Button("saleRestartButton", "Chọn phim / suất khác", RestartAsync);
        UpdateSeatView();
    }
    private void UpdateSeatView()
    {
        if (Content.Controls.Find("pageHeading", true).FirstOrDefault() is Label heading)
            heading.Text = $"3. Ghế {selected.Count}/{TicketCount} • {S(map, "movieTitle")} • {S(map, "roomName")}";
        foreach (var seat in Rows(map?["seats"]).OfType<JsonObject>())
        {
            var id = Id(seat); var button = seatButtons[id]; var state = S(seat, "state"); var mine = selected.Contains(id);
            var name = $"{S(seat, "code")} {S(seat, "tier")} {state}";
            var background = mine ? DesktopTheme.Primary : state is "Held" or "Sold" ? Color.LightGray : DesktopTheme.Elevated;
            var foreground = mine ? Color.White : state is "Held" or "Sold" ? DesktopTheme.Muted : DesktopTheme.Text;
            bool enabled = state is "Available" or "Mine";
            if (button.AccessibleName != name) button.AccessibleName = name;
            if (button.Enabled != enabled) button.Enabled = enabled;
            if (button.BackColor != background) button.BackColor = background;
            if (button.ForeColor != foreground) button.ForeColor = foreground;
        }
        syncingSeatQuantities = true;
        try
        {
            foreach (var (code, input) in seatQuantities)
            {
                var value = counts.GetValueOrDefault(code);
                if (input.Value != value) input.Value = value;
            }
        }
        finally { syncingSeatQuantities = false; }
        if (seatCountTotal is not null) seatCountTotal.Text = $"Tổng: {TicketCount} / 20";
        var next = Controls.Find("assignSaleTypesButton", true).FirstOrDefault();
        if (next is not null) next.Enabled = selected.Count == TicketCount && hold is not null;
        UpdateSaleSummary();
        Status.Text = selected.Count == 0 ? "Chọn ghế đầu tiên bắt đầu giữ 5 phút." : "Đồng hồ giữ ghế dùng hạn giữ ghế, không reset khi chuyển bước.";
    }
    private async Task ToggleSeatAsync(long id)
    {
        var next = selected.ToList(); if (next.Contains(id)) next.Remove(id); else
        {
            if (next.Count >= TicketCount || next.Count >= 20) { Result(OperationResult.Invalid, "Đã đủ số vé. Bỏ một ghế trước khi chọn ghế khác."); return; }
            next.Add(id);
        }
        if (next.Count == 0) { await ReleaseAsync(); await RefreshMapAsync(); return; }
        var types = AllocateTypes(next, counts);
        hold = await Send(hold is null ? HttpMethod.Post : HttpMethod.Put, hold is null ? "sessions" : $"sessions/{S(hold, "id")}", new { showtimeId, seatIds = next, customerTypes = types }, hold is null ? null : Revision(hold));
        quote = hold?["quote"]?.DeepClone(); SyncClock(hold); ApplyHold(next); paymentKey = null;
        await RefreshMapAsync();
    }
    private void ApplyHold(IReadOnlyList<long>? preferredOrder = null)
    {
        var order = preferredOrder?.ToArray() ?? selected.ToArray();
        selected.Clear(); assignments.Clear();
        var seats = Rows(hold?["seats"]).OfType<JsonObject>().ToList();
        foreach (var seat in seats) { var id = (long)N(seat, "seatId"); assignments[id] = S(seat, "customerType"); }
        selected.AddRange(order.Where(assignments.ContainsKey));
        selected.AddRange(seats.Select(x => (long)N(x, "seatId")).Where(id => !selected.Contains(id)));
    }
    private async Task RefreshMapAsync()
    {
        if (showtimeId == 0) return;
        map = await Send(HttpMethod.Get, $"showtimes/{showtimeId}/seats"); SyncClock(map);
        var oldHold = hold;
        var current = map?["session"]?.DeepClone();
        // A payment response can be lost after commit. Preserve the exact retry request
        // until idempotency replay resolves the result; a seat event is not a receipt.
        if (current is null && pendingPayment is not null && stage == "payment") return;
        hold = current; ApplyHold();
        if (hold is null && oldHold is not null) { quote = null; paymentKey = null; stage = "seats"; }
        if (stage == "seats") ShowSeats();
        else if (hold is null && stage is "assignments" or "payment" or "food") ShowSeats();
        if (hold is null && oldHold is not null) Status.Text = "Phiên giữ ghế không còn hiệu lực. Chọn lại ghế để bắt đầu phiên mới.";
        if (hold is not null && string.Equals(S(hold, "requiresAssignmentChange"), "true", StringComparison.OrdinalIgnoreCase)) { quote = null; if (stage == "payment") ShowAssignments(); }
    }
    private void ShowAssignments()
    {
        stage = "assignments"; Clear(); Label("4. Gán loại vé từng ghế");
        bool changedAge = string.Equals(S(hold, "requiresAssignmentChange"), "true", StringComparison.OrdinalIgnoreCase);
        var types = new[] { "Adult", "Child", "Senior", "Student" }
            .Where(x => (x != "Child" || AllowsChild) && (changedAge || counts.GetValueOrDefault(x) > 0)).ToArray();
        bool applyingSwap = false;
        var summary = CardLabel("", 0, 0, 780, 44, true); summary.Name = "saleAssignmentSummary";
        Content.Controls.Add(summary);
        var boxes = new Dictionary<long, ComboBox>();
        var seats = Rows(hold?["seats"]).OfType<JsonObject>().ToList();
        var table = new TableLayoutPanel { Name = "saleAssignments", ColumnCount = 3, RowCount = seats.Count + 1, Height = (seats.Count + 1) * 44, Width = 780, BackColor = DesktopTheme.Surface, Margin = new Padding(0, 0, 0, 12) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var heading in new[] { "Ghế", "Hạng", "Loại vé" }) table.Controls.Add(CardLabel(heading, 0, 0, 140, 32, true));
        Content.Controls.Add(table);
        foreach (var seat in seats)
        {
            var id = (long)N(seat, "seatId");
            var box = new ComboBox { Name = "saleType" + S(seat, "code"), AccessibleName = $"Ghế {S(seat, "code")} • {S(seat, "tier")}", DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = nameof(Choice.Label), ValueMember = nameof(Choice.Value), Dock = DockStyle.Fill };
            var current = S(seat, "customerType");
            SetChoices(box, types.Append(current).Distinct().Select(x => new Choice(x, DesktopTheme.TicketType(x))).ToList(), current);
            boxes[id] = box;
            table.Controls.Add(CardLabel(S(seat, "code"), 0, 0, 70, 32, true));
            table.Controls.Add(CardLabel(S(seat, "tier") == "VIP" ? "VIP" : "Thường", 0, 0, 90, 32));
            table.Controls.Add(box);
            if (S(seat, "customerType") == "Child" && !AllowsChild) boxes[id].SelectedIndex = -1;
        }
        bool UpdateAssignments()
        {
            var assigned = boxes.Values.Select(SelectedValue).ToArray();
            var codes = counts.Keys.Concat(assigned.OfType<string>()).Distinct().ToArray();
            var differences = codes.Select(code => (Code: code, Delta: assigned.Count(x => x == code) - counts.GetValueOrDefault(code))).Where(x => x.Delta != 0).ToArray();
            summary.Text = "Đã gán: " + string.Join(" · ", codes.Where(code => counts.GetValueOrDefault(code) > 0 || assigned.Contains(code))
                .Select(code => $"{DesktopTheme.TicketType(code)} {assigned.Count(x => x == code)}/{counts.GetValueOrDefault(code)}"));
            bool valid = changedAge || differences.Length == 0;
            summary.ForeColor = valid ? DesktopTheme.Text : DesktopTheme.Error;
            Status.Text = valid ? "Chọn loại vé cho từng ghế, rồi bấm Xem tổng tiền để xem giá."
                : "Loại vé chưa khớp: " + string.Join(" · ", differences.Select(x => $"{DesktopTheme.TicketType(x.Code)} {(x.Delta < 0 ? "thiếu" : "thừa")} {Math.Abs(x.Delta)}"));
            return valid;
        }
        foreach (var pair in boxes)
        {
            var box = pair.Value; var previous = SelectedValue(box);
            box.SelectedValueChanged += (_, _) =>
            {
                if (applyingSwap) return;
                var chosen = SelectedValue(box);
                applyingSwap = true;
                try
                {
                    if (!changedAge && chosen != previous)
                    {
                        var other = boxes.FirstOrDefault(x => x.Key != pair.Key && SelectedValue(x.Value) == chosen).Value;
                        if (previous is null) box.SelectedIndex = -1;
                        else if (other is null) box.SelectedValue = previous;
                        else other.SelectedValue = previous;
                    }
                    foreach (var item in boxes) assignments[item.Key] = SelectedValue(item.Value) ?? "";
                }
                finally { applyingSwap = false; }
                UpdateAssignments(); UpdateSaleSummary();
            };
            box.SelectedValueChanged += (_, _) => previous = SelectedValue(box);
        }
        for (int row = 0; row < table.RowCount; row++) table.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        Button("quoteSaleButton", "Xem tổng tiền", async () =>
        {
            if (hold is null || selected.Count != TicketCount) { Result(OperationResult.Invalid, "Phiên không đủ ghế. Chọn lại ghế."); return; }
            if (boxes.Values.Any(box => SelectedValue(box) is null || (SelectedValue(box) == "Child" && !AllowsChild))) { Result(OperationResult.Invalid, "Chọn rõ loại vé hợp lệ cho từng ghế. Hệ thống không tự nâng loại vé Trẻ em."); return; }
            var chosen = selected.Select(id => SelectedValue(boxes[id])!).ToArray();
            if (!UpdateAssignments()) { Result(OperationResult.Invalid, Status.Text); return; }
            hold = await Send(HttpMethod.Put, $"sessions/{S(hold, "id")}", new { showtimeId, seatIds = selected.ToArray(), customerTypes = chosen }, Revision(hold));
            if (changedAge) { counts.Clear(); foreach (var group in chosen.GroupBy(x => x)) counts[group.Key] = group.Count(); }
            ApplyHold(); quote = await Send(HttpMethod.Get, $"sessions/{S(hold, "id")}/quote"); SyncClock(quote); paymentKey = null; ShowPayment();
        });
        Button("saleSeatsBackButton", "Quay lại ghế", () => { ShowSeats(); return Task.CompletedTask; });
        UpdateAssignments();
    }
    private async Task ShowFoodAsync()
    {
        if (pendingPayment is not null) { Result(OperationResult.Error, "Kết quả thanh toán chưa rõ. Thử lại cùng giao dịch trước khi đổi giỏ."); return; }
        hold = await Send(HttpMethod.Get, "session");
        if (hold is null) { await RefreshMapAsync(); ShowSeats(); return; }
        SyncClock(hold); ApplyHold();
        var catalog = Rows(await Request(HttpMethod.Get, "catalog/food")).OfType<JsonObject>().ToList();
        var cart = Rows(hold["cart"]).OfType<JsonObject>().ToDictionary(x => (long)N(x, "itemId"));
        var items = catalog.ToDictionary(Id);
        foreach (var entry in cart.Where(x => !items.ContainsKey(x.Key)))
        { var copy = entry.Value.DeepClone().AsObject(); copy["id"] = entry.Key; copy["isHidden"] = true; items[entry.Key] = copy; }
        stage = "food"; Clear(); Label("5. F&B tùy chọn • Tổng tối đa 99 món • Không áp khuyến mãi vé");
        var quantities = FoodCards(items, cart);
        if (items.Count == 0) Label("Chưa có mặt hàng F&B; có thể tiếp tục chỉ với vé.");
        async Task SaveFood()
        {
            if (quantities.Values.Sum(x => x.Value) > 99) { Result(OperationResult.Invalid, "Tổng F&B tối đa 99 món."); return; }
            hold = await Send(HttpMethod.Put, $"sessions/{S(hold, "id")}/cart", new { items = quantities.Where(x => x.Value.Value > 0).Select(x => new { itemId = x.Key, quantity = (int)x.Value.Value }).ToArray() }, Revision(hold));
            SyncClock(hold); quote = await Send(HttpMethod.Get, $"sessions/{S(hold, "id")}/quote"); SyncClock(quote);
            paymentKey = null; ShowPayment(); Result(OperationResult.Success, "Đã lưu F&B và cập nhật báo giá.");
        }
        Button("saveSaleFoodButton", "Lưu F&B và xem báo giá", SaveFood);
        Button("skipSaleFoodButton", "Bỏ qua F&B", async () => { foreach (var quantity in quantities.Values) quantity.Value = 0; await SaveFood(); });
        Button("saleFoodBackButton", "Quay lại loại vé", () => { ShowAssignments(); return Task.CompletedTask; });
        Status.Text = "Đặt số lượng về 0 để chủ động bỏ món. Không gia hạn giữ ghế khi thay đổi F&B.";
    }
    private void ShowPayment()
    {
        stage = "payment"; Clear(); Label("6. Xác nhận báo giá / thanh toán tại quầy");
        if (quote is null) { ShowAssignments(); return; }
        Grid(Rows(quote["items"]), ("code", "Ghế"), ("customerType", "Loại"), ("amount", "Giá vé"));
        if (quote["promotion"] is { } promotion) Label($"Khuyến mãi: {S(promotion, "name")} • {N(promotion, "discountPercent")}% (chỉ vé)");
        if (Rows(quote["foodItems"]).Count > 0) Grid(Rows(quote["foodItems"]), ("name", "F&B"), ("quantity", "Số lượng"), ("unitPrice", "Đơn giá"), ("amount", "Thành tiền"));
        Summary("salePaymentTotal", $"Tiền vé: {DesktopTheme.Money(N(quote, "ticketTotal", N(quote, "total")))} • F&B: {DesktopTheme.Money(N(quote, "foodTotal"))} • Tổng tiền: {DesktopTheme.Money(N(quote, "total"))}");
        Button("selectSaleFoodButton", "Chọn / đổi F&B", ShowFoodAsync);
        var method = Select("salePaymentMethod", "Phương thức", [("Cash", "Tiền mặt"), ("QR", "QR")]);
        method.Parent!.Visible = false;
        method.Enabled = pendingPayment is null;
        var choices = new FlowLayoutPanel { Width = 700, Height = 45, Enabled = pendingPayment is null };
        foreach (var (code, label) in new[] { ("Cash", "Tiền mặt"), ("QR", "QR") })
        {
            var radio = new RadioButton { Text = label, UseMnemonic = false, AutoSize = true, Checked = SelectedValue(method) == code };
            radio.CheckedChanged += (_,_) => { if (radio.Checked && pendingPayment is null) method.SelectedValue = code; };
            method.SelectedValueChanged += (_,_) => radio.Checked = SelectedValue(method) == code;
            choices.Controls.Add(radio);
        }
        Content.Controls.Add(choices);
        var tendered = Number("saleCashTendered", "Khách đưa (tiền mặt)",0);
        tendered.Enabled = pendingPayment is null;
        var change = Summary("saleChange", "Tiền thừa: " + DesktopTheme.Money(0));
        var qr = Summary("saleQrDemo", "Thông tin QR · Không dùng để chuyển tiền thật");
        qr.BorderStyle = BorderStyle.FixedSingle;
        void PaymentDisplay()
        {
            bool cash = SelectedValue(method) == "Cash";
            tendered.Parent!.Visible = cash; change.Visible = cash; qr.Visible = !cash;
            change.Text = tendered.Value < N(quote,"total") ? "Khách đưa chưa đủ" : "Tiền thừa: " + DesktopTheme.Money(tendered.Value - N(quote,"total"));
        }
        tendered.ValueChanged += (_,_) => PaymentDisplay(); method.SelectedValueChanged += (_,_) => PaymentDisplay(); PaymentDisplay();
        var denominations = new FlowLayoutPanel { Width = 700, Height = 46, Enabled = pendingPayment is null };
        foreach (decimal value in new[] { 100000m, 200000m, 500000m })
        { var denomination = CardButton(DesktopTheme.Money(value),0,0,120); denomination.Name = "saleTender" + value; denomination.Click += (_,_) => tendered.Value = value; denominations.Controls.Add(denomination); }
        Content.Controls.Add(denominations);
        method.SelectedValueChanged += (_,_) => denominations.Visible = SelectedValue(method) == "Cash";
        denominations.Visible = SelectedValue(method) == "Cash";
        if (quoteNeedsReview) Label("Giá đã đổi · Bấm xác nhận báo giá mới, sau đó bấm Thu tiền.");
        Button("collectPaymentButton", quoteNeedsReview ? "Xác nhận báo giá mới" : "Thu " + DesktopTheme.Money(N(quote, "total")), async () =>
        {
            if (quoteNeedsReview)
            {
                quoteNeedsReview = false;
                var button = Controls.Find("collectPaymentButton", true).OfType<Button>().First();
                button.Text = "Thu " + DesktopTheme.Money(N(quote,"total"));
                Status.Text = "Đã xác nhận báo giá mới. Bấm Thu để hoàn tất."; return;
            }
            if (quote is null || hold is null || (pendingPayment is null && Remaining <= TimeSpan.Zero)) { Result(OperationResult.Invalid, "Báo giá hoặc phiên giữ ghế không còn hợp lệ."); return; }
            paymentKey ??= Guid.NewGuid().ToString("N");
            pendingPayment ??= new { quoteToken = S(quote, "quoteToken"), paymentMethod = SelectedValue(method), idempotencyKey = paymentKey, demoResult = "Success" };
            method.Enabled = choices.Enabled = tendered.Enabled = denominations.Enabled = false;
            var sale = await Send(HttpMethod.Post, $"sessions/{S(hold, "id")}/payments", pendingPayment);
            hold = quote = null; selected.Clear(); assignments.Clear(); paymentKey = null; pendingPayment = null; UpdateCountdown(); ShowReceipt(sale);
        });
        Button("saleAssignmentsBackButton", "Quay lại loại vé", () =>
        {
            if (pendingPayment is not null) { Result(OperationResult.Error, "Kết quả thanh toán chưa rõ. Bấm Đã thu tiền để thử lại cùng giao dịch trước khi đổi thông tin."); return Task.CompletedTask; }
            paymentKey = null; ShowAssignments(); return Task.CompletedTask;
        });
        CompactGrids(); UpdateCountdown(); Status.Text = "Hệ thống chỉ ghi nhận xác nhận đã thu tiền của nhân viên, không tự xác minh tiền mặt hoặc giao dịch ngân hàng. Khi báo giá thay đổi phải kiểm tra và xác nhận lại.";
    }
    private void ShowReceipt(JsonNode? sale)
    {
        stage = "receipt"; receiptView = sale; Clear(); Label("Bán vé thành công");
        Label($"Giao dịch: {S(sale, "id")} • {DesktopTheme.SaleChannel(S(sale, "channel"))} • {DesktopTheme.PaymentMethod(S(sale, "paymentMethod"))} • {DesktopTheme.Money(N(sale, "total"))}");
        var tickets = new JsonArray();
        foreach (var ticket in Rows(sale?["tickets"]).OfType<JsonObject>())
        {
            var display = ticket.DeepClone().AsObject();
            display["startsAtLocal"] = LocalTime(ticket, "startsAtUtc").ToString("HH:mm · dd/MM/yyyy");
            display["endsAtLocal"] = LocalTime(ticket, "endsAtUtc").ToString("HH:mm · dd/MM/yyyy");
            display["amountDisplay"] = $"{DesktopTheme.Money(N(ticket, "amount"))}";
            display["customerTypeDisplay"] = S(ticket, "customerType") switch { "Adult" => "Người lớn", "Child" => "Trẻ em", "Senior" => "Người cao tuổi", "Student" => "HSSV", _ => S(ticket, "customerType") };
            tickets.Add(display);
        }
        Grid(tickets, ("ticketCode", "Mã vé"), ("movieTitle", "Phim"), ("roomName", "Phòng"), ("formatCode", "Định dạng"), ("seatCode", "Ghế"), ("customerTypeDisplay", "Loại vé"), ("startsAtLocal", "Bắt đầu"), ("endsAtLocal", "Kết thúc"), ("amountDisplay", "Giá chốt"));
        if (Rows(sale?["foodItems"]).Count > 0) Grid(Rows(sale?["foodItems"]), ("name", "F&B"), ("quantity", "Số lượng"), ("unitPrice", "Đơn giá"), ("amount", "Thành tiền"));
        Label($"Tiền vé: {DesktopTheme.Money(N(sale, "ticketTotal", N(sale, "total")))} • F&B: {DesktopTheme.Money(N(sale, "foodTotal"))}");
        if (sale?["promotion"] is { } promotion) Label($"Khuyến mãi: {S(promotion, "name")} • {N(promotion, "discountPercent")}% (chỉ vé)");
        Label("Giao dịch đã được xác nhận thành công. Có thể xem và in lại trong lịch sử giao dịch.");
        Button("previewCounterSaleButton", "Xem trước / in vé", async () => { var payload = await Send(HttpMethod.Get, $"sales/{S(sale, "id")}/print"); if (payload is not null) SalePrinter.Preview(this, payload); });
        Button("printCounterSaleButton", "Chọn máy in", async () => { var payload = await Send(HttpMethod.Get, $"sales/{S(sale, "id")}/print"); if (payload is not null) SalePrinter.Print(this, payload); });
        Button("newCounterSaleButton", "Giao dịch mới", RestartAsync); CompactGrids(); Result(OperationResult.Success, "Đã thu tiền và tạo vé thành công.");
    }
    private async Task ReleaseAsync()
    {
        if (hold is not null) await Send(HttpMethod.Delete, $"sessions/{S(hold, "id")}");
        hold = quote = null; selected.Clear(); assignments.Clear(); paymentKey = null; pendingPayment = null; UpdateCountdown();
    }
    private async Task StartRealtimeAsync()
    {
        await StopRealtimeAsync();
        hub = new HubConnectionBuilder().WithUrl(new Uri(Api.BaseAddress, "hubs/seats"), options => options.AccessTokenProvider = () => Task.FromResult(Api.AccessToken)).WithAutomaticReconnect([TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)]).Build();
        hub.On<JsonNode>("SeatsChanged", payload => { if ((long)N(payload, "showtimeId") == showtimeId) QueueRefresh(); });
        hub.Reconnecting += _ => { UpdateConnection("Đang kết nối lại; trạng thái ghế sẽ tải lại."); QueueRefresh(); return Task.CompletedTask; };
        hub.Reconnected += async _ =>
        {
            var reconnected = hub;
            if (reconnected is null || closing) return;
            try { await reconnected.InvokeAsync("JoinShowtime", showtimeId, LifetimeToken); UpdateConnection("Đã kết nối"); }
            catch (Exception error) when (error is HubException or HttpRequestException or OperationCanceledException or InvalidOperationException)
            { UpdateConnection("Không tham gia được suất; đang kiểm tra lại phiên / lịch chiếu."); }
            QueueRefresh();
        };
        hub.Closed += _ => { UpdateConnection("Mất kết nối; tự thử lại"); QueueRefresh(); return Task.CompletedTask; };
        await ConnectAsync();
    }
    private void QueueRefresh() { if (!IsDisposed && !closing) refreshNeeded = true; }
    private void UpdateConnection(string message)
    {
        if (IsDisposed || closing) return;
        if (InvokeRequired) { try { BeginInvoke(() => UpdateConnection(message)); } catch (InvalidOperationException) when (IsDisposed || closing) { } return; }
        connection.Text = "Đồng bộ ghế: " + message;
    }
    private async Task ConnectAsync()
    {
        if (hub is null || connecting || closing) return;
        connecting = true;
        try { await hub.StartAsync(LifetimeToken); await hub.InvokeAsync("JoinShowtime", showtimeId, LifetimeToken); UpdateConnection("Đã kết nối"); QueueRefresh(); }
        catch (Exception error) when (error is HubException or HttpRequestException or OperationCanceledException or InvalidOperationException)
        { UpdateConnection("Không kết nối / tham gia được suất; đang kiểm tra lại phiên và lịch chiếu."); QueueRefresh(); }
        finally { connecting = false; }
    }
    private async Task StopRealtimeAsync() { if (hub is not null) { await hub.DisposeAsync(); hub = null; } }
}


