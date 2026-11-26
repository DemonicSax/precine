namespace Precine.Desktop;

internal sealed partial class CounterSaleForm
{
    private readonly Dictionary<long, Button> seatButtons = new();
    private readonly Dictionary<string, NumericUpDown> seatQuantities = new();
    private (long Id, string Code, string Row, decimal Number, string Tier)[] seatStructure = [];
    private TableLayoutPanel? seatGrid;
    private Label? seatCountTotal;
    private long seatViewShowtime;
    private bool seatViewAllowsChild, syncingSeatQuantities;
    private void SeatCounts()
    {
        var row = new FlowLayoutPanel { Name = "saleCounts", Width = 780, Height = 48, WrapContents = false, Margin = new Padding(0, 0, 0, 8) };
        foreach (var code in new[] { "Adult", "Child", "Senior", "Student" })
        {
            if (code == "Child" && !AllowsChild) continue;
            var label = DesktopTheme.TicketType(code);
            var group = new Panel { Width = 164, Height = 48, Margin = new Padding(0, 0, 8, 0) };
            group.Controls.Add(CardLabel(label, 0, 0, 164, 20));
            var value = new NumericUpDown { Name = "saleCount" + code, AccessibleName = label, Maximum = 20,
                Value = counts.GetValueOrDefault(code), Location = new Point(34, 21), Size = new Size(88, 26), Font = DesktopTheme.Body };
            seatQuantities[code] = value;
            value.ValueChanged += async (_, _) =>
            {
                if (syncingSeatQuantities) return;
                int next = (int)value.Value;
                syncingSeatQuantities = true;
                try { value.Value = counts.GetValueOrDefault(code); }
                finally { syncingSeatQuantities = false; }
                await RunSale(() => ChangeCountAsync(code, next));
            };
            var minus = CardButton("−", 0, 20, 30); minus.Height = 28;
            minus.Name = "minusSaleCount" + code; minus.AccessibleName = "− " + label;
            minus.Click += async (_, _) => await RunSale(() => ChangeCountAsync(code, Math.Max(0, counts.GetValueOrDefault(code) - 1)));
            var plus = CardButton("+", 126, 20, 30); plus.Height = 28;
            plus.Name = "plusSaleCount" + code; plus.AccessibleName = "+ " + label;
            plus.Click += async (_, _) => await RunSale(() => ChangeCountAsync(code, counts.GetValueOrDefault(code) + 1));
            group.Controls.Add(value); group.Controls.Add(minus); group.Controls.Add(plus); row.Controls.Add(group);
        }
        seatCountTotal = CardLabel($"Tổng: {TicketCount} / 20", 0, 0, 90, 44, true);
        row.Controls.Add(seatCountTotal);
        Content.Controls.Add(row); row.Margin = new Padding(0, 0, 0, 4);
    }
    private new DataGridView Grid(System.Text.Json.Nodes.JsonArray rows, params (string Field, string Title)[] columns)
    {
        var grid = base.Grid(rows,columns);
        grid.CellFormatting += (_,e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            var field = grid.Columns[e.ColumnIndex].Name;
            if (field == "customerType") { e.Value = DesktopTheme.TicketType(e.Value?.ToString() ?? ""); e.FormattingApplied = true; }
            else if (field is "amount" or "unitPrice" or "total" && decimal.TryParse(grid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value?.ToString(), System.Globalization.NumberStyles.Any,System.Globalization.CultureInfo.InvariantCulture,out var amount))
            { e.Value = DesktopTheme.Money(amount); e.FormattingApplied = true; }
        };
        return grid;
    }
    private Dictionary<long, NumericUpDown> FoodCards(Dictionary<long, System.Text.Json.Nodes.JsonObject> items, Dictionary<long, System.Text.Json.Nodes.JsonObject> cart)
    {
        var quantities = new Dictionary<long, NumericUpDown>();
        foodInputs = quantities; foodNames = items.ToDictionary(x=>x.Key,x=>S(x.Value,"name"));
        var filters = Gallery("saleFoodCategories", 140, 44);
        var gallery = Gallery("saleFoodGallery", DesktopTheme.SaleCardWidth, DesktopTheme.SaleFoodCardHeight);
        var total = CardLabel("",0,0,700,32); total.Name = "saleFoodCount"; Content.Controls.Add(total);
        void UpdateTotal() { total.Text = $"Tổng món: {quantities.Values.Sum(x => x.Value)} / 99"; UpdateSaleSummary(); }
        foreach (var pair in items)
        {
            var row = pair.Value; var id = pair.Key;
            bool hidden = S(row,"isHidden").Equals("true",StringComparison.OrdinalIgnoreCase);
            var card = new Panel { Width = DesktopTheme.SaleCardWidth, Height = DesktopTheme.SaleFoodCardHeight, BackColor = DesktopTheme.Surface, Margin = new Padding(0,0,12,12), Tag = S(row,"categoryName") };
            var image = Poster(S(row,"imagePath")); image.SetBounds(12,12,80,90); card.Controls.Add(image);
            card.Controls.Add(CardLabel(S(row,"name"),104,12,134,50,true));
            card.Controls.Add(CardLabel(hidden ? "Đã ẩn · chỉ giảm số lượng" : S(row,"categoryName"),104,64,134,42));
            card.Controls.Add(CardLabel(S(row,"description"),12,114,226,45));
            card.Controls.Add(CardLabel(DesktopTheme.Money(N(row,"price",N(row,"unitPrice"))),12,164,226,26,true));
            var quantity = new NumericUpDown { Name = "saleFood" + id, AccessibleName = "Số lượng " + S(row,"name"), Maximum = 99, Value = Math.Clamp(cart.TryGetValue(id,out var selectedItem) ? N(selectedItem,"quantity") : 0,0,99), Location = new Point(76,212), Size = new Size(98,32) };
            quantities[id] = quantity;
            decimal previous = quantity.Value;
            quantity.ValueChanged += (_,_) =>
            {
                if ((hidden && quantity.Value > previous) || quantities.Values.Sum(x => x.Value) > 99)
                { quantity.Value = previous; Result(OperationResult.Invalid, hidden ? "Món đã ẩn; chỉ giảm về 0." : "Tổng F&B tối đa 99 món."); return; }
                previous = quantity.Value; UpdateTotal();
            };
            var minus = CardButton("−",12,208,54); minus.Name = "minusSaleFood" + id; minus.AccessibleName = "− " + S(row,"name");
            minus.Click += (_,_) => quantity.Value = Math.Max(0,quantity.Value - 1);
            var plus = CardButton("+",184,208,54); plus.Name = "plusSaleFood" + id; plus.AccessibleName = "+ " + S(row,"name"); plus.Enabled = !hidden;
            plus.Click += (_,_) => { if (quantities.Values.Sum(x => x.Value) < 99) quantity.Value++; else Result(OperationResult.Invalid, "Tổng F&B tối đa 99 món."); };
            card.Controls.Add(quantity); card.Controls.Add(minus); card.Controls.Add(plus); gallery.Controls.Add(card);
        }
        foreach (var category in new[] { "Tất cả" }.Concat(items.Values.Select(x => S(x,"categoryName")).Distinct()))
        {
            var chip = CardButton(category,0,0,128);
            chip.Click += (_,_) => { foreach (Control card in gallery.Controls) card.Visible = category == "Tất cả" || (string)card.Tag! == category; SizeGallery(gallery,DesktopTheme.SaleCardWidth,DesktopTheme.SaleFoodCardHeight); };
            filters.Controls.Add(chip);
        }
        SizeGallery(filters,140,44); SizeGallery(gallery,DesktopTheme.SaleCardWidth,DesktopTheme.SaleFoodCardHeight); UpdateTotal();
        return quantities;
    }
    private FlowLayoutPanel Gallery(string name, int cardWidth, int cardHeight)
    {
        var panel = new BufferedFlowPanel { Name = name, AutoSize = false, WrapContents = true, Width = 780, Height = cardHeight, Margin = new Padding(0, 0, 0, 12) };
        panel.VisibleChanged += (_, _) => SizeGallery(panel, cardWidth, cardHeight);
        panel.SizeChanged += (_, _) => SizeGallery(panel, cardWidth, cardHeight);
        Content.Controls.Add(panel);
        return panel;
    }
    private static void SizeGallery(FlowLayoutPanel panel, int cardWidth, int cardHeight)
    {
        int columns = Math.Max(1, panel.ClientSize.Width / (cardWidth + 12));
        int rows = (panel.Controls.Cast<Control>().Count(x => x.Visible) + columns - 1) / columns;
        int height = Math.Max(cardHeight, rows * (cardHeight + 12));
        if (panel.Height != height) panel.Height = height;
    }
    private static Label CardLabel(string text, int x, int y, int width, int height, bool strong = false) => new()
    { Text = text, UseMnemonic = false, Location = new Point(x,y), Size = new Size(width,height), Font = strong ? DesktopTheme.Strong : DesktopTheme.Body, ForeColor = DesktopTheme.Text };
    private static Button CardButton(string text, int x, int y, int width)
    {
        var button = new Button { Text = text, UseMnemonic = false, Location = new Point(x,y), Size = new Size(width,38), FlatStyle = FlatStyle.Flat, BackColor = DesktopTheme.Surface, ForeColor = DesktopTheme.Text, Margin = new Padding(0,0,12,12) };
        button.FlatAppearance.BorderColor = DesktopTheme.Border;
        return button;
    }
    private static void HighlightChoice(FlowLayoutPanel group, string? selected)
    {
        foreach (var button in group.Controls.OfType<Button>())
        {
            bool active = Equals(button.Tag, selected);
            button.BackColor = active ? DesktopTheme.Primary : DesktopTheme.Surface;
            button.ForeColor = active ? Color.White : DesktopTheme.Text;
            button.FlatAppearance.BorderColor = active ? DesktopTheme.Primary : DesktopTheme.Border;
            button.FlatAppearance.MouseOverBackColor = active ? DesktopTheme.Primary : DesktopTheme.Selection;
        }
    }
    private PictureBox Poster(string path)
    {
        var image = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, BackColor = DesktopTheme.Elevated, AccessibleName = "Ảnh minh họa" };
        var fallback = new Label { Text = "Chưa có ảnh", UseMnemonic = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, BackColor = DesktopTheme.Elevated, ForeColor = DesktopTheme.Muted, Font = DesktopTheme.Caption };
        image.Controls.Add(fallback);
        image.Disposed += (_, _) =>
        {
            image.CancelAsync();
            var loaded = image.Image;
            image.Image = null;
            // InitialImage/ErrorImage belong to WinForms and are shared across PictureBoxes.
            if (loaded is not null && !ReferenceEquals(loaded, image.InitialImage) && !ReferenceEquals(loaded, image.ErrorImage)) loaded.Dispose();
        };
        if (path.StartsWith("/media/",StringComparison.Ordinal) && !path.Contains(".."))
        {
            image.WaitOnLoad = false;
            image.LoadCompleted += (_, result) => { if (!image.IsDisposed) fallback.Visible = result.Error is not null || result.Cancelled; };
            image.LoadAsync(new Uri(Api.BaseAddress,path).AbsoluteUri);
        }
        return image;
    }
}
