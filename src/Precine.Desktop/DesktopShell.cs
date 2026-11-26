namespace Precine.Desktop;

// The shell hosts existing forms; their API handlers and close guards stay in charge.
internal sealed class DesktopShell : UserControl
{
    internal readonly Panel Workspace = new BufferedPanel() { Dock = DockStyle.Fill, BackColor = DesktopTheme.Background };
    internal readonly FlowLayoutPanel Navigation = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(12, 0, 12, 0), BackColor = DesktopTheme.Sidebar };
    internal readonly FlowLayoutPanel Profile = new() { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(20, 12, 12, 8), FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = DesktopTheme.Sidebar };
    private readonly Label crumb = new() { Dock = DockStyle.Fill, Padding = new Padding(24, 17, 8, 0), ForeColor = DesktopTheme.Muted, Font = DesktopTheme.Caption };
    internal DesktopShell()
    {
        DoubleBuffered = true;
        Dock = DockStyle.Fill; BackColor = DesktopTheme.Background; Font = DesktopTheme.Body; AutoScaleMode = AutoScaleMode.None;
        Navigation.SizeChanged += (_, _) =>
        {
            foreach (var button in Navigation.Controls.OfType<Button>()) button.Width = Math.Max(180, Navigation.ClientSize.Width - Navigation.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth);
        };
        var sidebar = new Panel { Dock = DockStyle.Left, Width = 244, BackColor = DesktopTheme.Sidebar };
        var brand = new TableLayoutPanel { Dock = DockStyle.Top, Height = 82, Padding = new Padding(20, 16, 0, 0), RowCount = 2, ColumnCount = 1 };
        brand.Controls.Add(new Label { Text = "PRECINE", AutoSize = true, ForeColor = Color.White, Font = new Font("Segoe UI", 17, FontStyle.Bold) }, 0, 0);
        brand.Controls.Add(new Label { Text = "CINEMA WORKSPACE", AutoSize = true, ForeColor = Color.FromArgb(152, 175, 193), Font = new Font("Segoe UI", 7.5f) }, 0, 1);
        sidebar.Controls.Add(Navigation); sidebar.Controls.Add(Profile); sidebar.Controls.Add(brand);
        var header = new Panel { Dock = DockStyle.Top, Height = 54, BackColor = DesktopTheme.Surface };
        header.Controls.Add(crumb);
        var identity = new Label { Text = "PRECINE  /  VẬN HÀNH RẠP", AutoSize = false, Dock = DockStyle.Right, Width = 260, TextAlign = ContentAlignment.MiddleRight, Padding = new Padding(0, 0, 24, 0), Font = DesktopTheme.Caption, ForeColor = DesktopTheme.Primary };
        header.Controls.Add(identity);
        Controls.Add(Workspace); Controls.Add(header); Controls.Add(sidebar);
    }
    internal void Group(string title)
    {
        Navigation.Controls.Add(new Label { Text = title.ToUpperInvariant(), AutoSize = true, Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), ForeColor = Color.FromArgb(152, 175, 193), Margin = new Padding(8, 14, 0, 8), MaximumSize = new Size(210, 0) });
    }
    internal void Add(Button button, string glyph)
    {
        button.AutoSize = false; button.Size = new Size(Math.Max(180, Navigation.ClientSize.Width - Navigation.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth), 36); button.MinimumSize = new Size(180, 36);
        button.Margin = new Padding(0, 0, 0, 3); button.Padding = new Padding(40, 0, 6, 0); button.TextAlign = ContentAlignment.MiddleLeft;
        button.Font = DesktopTheme.Body; button.FlatAppearance.BorderSize = 0; button.BackColor = DesktopTheme.Sidebar;
        button.ForeColor = Color.FromArgb(204, 215, 224); button.FlatAppearance.MouseOverBackColor = Color.FromArgb(39, 61, 78);
        button.FlatAppearance.MouseDownBackColor = Color.FromArgb(27, 76, 83);
        var icon = new Label { Text = glyph, AccessibleName = "", Font = new Font("Segoe Fluent Icons", 12), Location = new Point(10, 5), Size = new Size(24, 25), TextAlign = ContentAlignment.MiddleCenter, ForeColor = button.ForeColor, BackColor = Color.Transparent };
        icon.Click += (_, _) => button.PerformClick(); button.Controls.Add(icon); Navigation.Controls.Add(button);
    }
    internal void Active(string id, string context)
    {
        crumb.Text = context; crumb.AccessibleName = context;
        foreach (var button in Navigation.Controls.OfType<Button>())
        {
            bool active = button.Name == id; button.BackColor = active ? Color.FromArgb(27, 76, 83) : DesktopTheme.Sidebar;
            button.ForeColor = active ? Color.White : Color.FromArgb(204, 215, 224);
            button.Font = active ? DesktopTheme.Strong : DesktopTheme.Body;
            foreach (Control icon in button.Controls) icon.ForeColor = active ? Color.FromArgb(95, 214, 202) : button.ForeColor;
        }
    }
}

internal sealed class CinemaMark : Control
{
    internal CinemaMark() { DoubleBuffered = true; }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e); e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        float scale = Math.Min(Width / 330f, Height / 290f);
        e.Graphics.TranslateTransform((Width - 330 * scale) / 2, (Height - 290 * scale) / 2); e.Graphics.ScaleTransform(scale, scale);
        using var border = new Pen(Color.FromArgb(68, 95, 112), 2); using var accent = new Pen(Color.FromArgb(56, 173, 168), 3);
        using var seat = new SolidBrush(Color.FromArgb(41, 63, 80)); using var selected = new SolidBrush(Color.FromArgb(44, 130, 132));
        e.Graphics.DrawRectangle(border, 27, 15, 276, 127); e.Graphics.DrawLine(accent, 50, 125, 280, 125);
        using var text = new SolidBrush(Color.FromArgb(161, 191, 201));
        using var font = new Font("Segoe UI", 21, FontStyle.Bold); e.Graphics.DrawString("P R E C I N E", font, text, 68, 57);
        for (int row = 0; row < 4; row++) for (int col = 0; col < 7; col++) e.Graphics.FillRectangle(row == 1 && col is 3 or 4 ? selected : seat, 28 + col * 40, 168 + row * 29, 26, 18);
    }
}
