namespace Precine.Desktop;

internal sealed class ReadOnlyDetailDialog : Form
{
    private readonly Panel scroll = new() { Name = "detailScroll", Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(24) };
    private readonly TableLayoutPanel content = new() { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Margin = Padding.Empty };
    private bool sizing;
    private readonly FlowLayoutPanel footer;
    internal static string Money(decimal amount) => amount.ToString("#,##0.##", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")) + " ₫";

    internal ReadOnlyDetailDialog(string title, string heading, string? editText = null)
    {
        Name = "readOnlyDetailDialog"; Text = "Precine • " + title; AccessibleName = title;
        Font = DesktopTheme.Body; BackColor = DesktopTheme.Background; ForeColor = DesktopTheme.Text;
        AutoScaleMode = AutoScaleMode.Font; StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(820, 720); MinimumSize = new Size(560, 420);
        ShowInTaskbar = false; MinimizeBox = false; MaximizeBox = false;
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 72));
        scroll.Controls.Add(content);
        footer = new FlowLayoutPanel { Name = "detailActions", Dock = DockStyle.Bottom, Height = 64, Padding = new Padding(16, 12, 16, 4), FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = DesktopTheme.Surface };
        var close = new Button { Name = "closeDetailButton", Text = "Đóng", AccessibleName = "Đóng chi tiết", DialogResult = DialogResult.Cancel };
        DesktopTheme.Button(close); footer.Controls.Add(close); CancelButton = close; AcceptButton = close;
        if (editText is not null)
        {
            var edit = new Button { Name = "editDetailButton", Text = editText, AccessibleName = editText, DialogResult = DialogResult.OK };
            DesktopTheme.Button(edit); footer.Controls.Add(edit);
        }
        Controls.Add(scroll); Controls.Add(footer);
        AddWide(new Label { Name = "detailHeading", Text = heading, AccessibleName = heading, AutoSize = true, UseMnemonic = false, Font = DesktopTheme.Metric, Margin = new Padding(0, 0, 0, 16) });
        scroll.SizeChanged += (_, _) => WrapValues();
        content.SizeChanged += (_, _) => WrapValues();
        Shown += (_, _) => { WrapValues(); close.Focus(); };
    }

    internal void Section(string text) => AddWide(new Label { Text = text, AutoSize = true, UseMnemonic = false, Font = DesktopTheme.Section, Margin = new Padding(0, 16, 0, 8) });

    internal void AddAction(string name, string text, DialogResult result, bool destructive = false)
    {
        var button = new Button { Name = name, Text = text, AccessibleName = text, DialogResult = result };
        DesktopTheme.Button(button, destructive: destructive); footer.Controls.Add(button);
    }

    internal void Field(string name, string caption, string? value)
    {
        value = string.IsNullOrWhiteSpace(value) ? "Chưa có thông tin" : value;
        int row = content.RowCount++;
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.Controls.Add(new Label { Text = caption, AutoSize = true, UseMnemonic = false, ForeColor = DesktopTheme.Muted, Margin = new Padding(0, 6, 16, 10) }, 0, row);
        content.Controls.Add(new Label { Name = name, Text = value, AccessibleName = caption + ": " + value, AutoSize = true, UseMnemonic = false, ForeColor = DesktopTheme.Text, Margin = new Padding(0, 6, 0, 10) }, 1, row);
        WrapValues();
    }

    internal void Image(string? path, Uri baseAddress, string subject = "poster", string accessibleName = "Poster phim")
    {
        var picture = new PictureBox { Name = "detailImage", AccessibleName = accessibleName, Height = 220, Dock = DockStyle.Top, SizeMode = PictureBoxSizeMode.Zoom, BackColor = DesktopTheme.Elevated, Margin = new Padding(0, 8, 0, 8) };
        var fallback = new Label { Name = "detailImageFallback", Text = string.IsNullOrWhiteSpace(path) ? $"Chưa có {subject}." : $"Không tải được {subject}. Xem đường dẫn bên dưới.", Dock = DockStyle.Fill, UseMnemonic = false, TextAlign = ContentAlignment.MiddleCenter, ForeColor = DesktopTheme.Muted };
        picture.Controls.Add(fallback); AddWide(picture);
        if (!string.IsNullOrWhiteSpace(path)) Field("detailImagePath", "Đường dẫn " + subject, path);
        picture.LoadCompleted += (_, result) =>
        {
            if (picture.IsDisposed) return;
            fallback.Visible = result.Error is not null || result.Cancelled;
            if (fallback.Visible) fallback.Text = $"Không tải được {subject}. Xem đường dẫn bên dưới.";
        };
        picture.Disposed += (_, _) =>
        {
            picture.CancelAsync();
            var loaded = picture.Image; picture.Image = null;
            if (loaded is not null && !ReferenceEquals(loaded, picture.InitialImage) && !ReferenceEquals(loaded, picture.ErrorImage)) loaded.Dispose();
        };
        if (path is not null && path.StartsWith("/media/", StringComparison.Ordinal) && !path.Contains("..", StringComparison.Ordinal))
        {
            fallback.Text = $"Đang tải {subject}…";
            picture.LoadAsync(new Uri(baseAddress, path).AbsoluteUri);
        }
    }

    private void AddWide(Control control)
    {
        int row = content.RowCount++;
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.Controls.Add(control, 0, row); content.SetColumnSpan(control, 2);
        WrapValues();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData is Keys.PageDown or Keys.PageUp or Keys.Home or Keys.End)
        {
            int position = -scroll.AutoScrollPosition.Y;
            int page = Math.Max(1, scroll.ClientSize.Height - Font.Height);
            int next = keyData switch { Keys.Home => 0, Keys.End => scroll.VerticalScroll.Maximum, Keys.PageUp => position - page, _ => position + page };
            scroll.AutoScrollPosition = new Point(0, Math.Max(0, next));
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void WrapValues()
    {
        if (sizing) return;
        sizing = true;
        try
        {
            int width = Math.Max(180, scroll.ClientSize.Width - scroll.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth);
            foreach (var label in content.Controls.OfType<Label>())
            {
                var available = content.GetColumnSpan(label) == 2 ? width : (int)(width * (content.GetColumn(label) == 0 ? .28 : .72));
                var maximum = new Size(Math.Max(80, available - label.Margin.Horizontal), 0);
                if (label.MaximumSize != maximum) label.MaximumSize = maximum;
            }
        }
        finally { sizing = false; }
    }
}
