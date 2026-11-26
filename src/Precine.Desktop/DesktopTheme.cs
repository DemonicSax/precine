namespace Precine.Desktop;

// Native controls keep their keyboard/UIA behavior; only presentation is shared.
internal static class DesktopTheme
{
    internal const int SaleCardWidth = 250;
    internal const int SaleFoodCardHeight = 270;
    internal const int SaleMovieCardHeight = 280;
    internal static string Money(decimal amount) => amount.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")) + " ₫";
    internal static string TicketType(string code) => code switch { "Adult" => "Người lớn", "Child" => "Trẻ em", "Senior" => "Người cao tuổi", "Student" => "HSSV", _ => code };
    internal static string PaymentMethod(string code) => code switch { "Cash" => "Tiền mặt", "QR" => "QR", _ => code };
    internal static string SaleChannel(string code) => code switch { "Counter" => "Tại quầy", "Online" => "Trực tuyến", _ => code };
    internal static readonly Color Background = Color.FromArgb(243, 245, 248);
    internal static readonly Color Surface = Color.White;
    internal static readonly Color Elevated = Color.FromArgb(247, 249, 251);
    internal static readonly Color Border = Color.FromArgb(225, 230, 237);
    internal static readonly Color Primary = Color.FromArgb(8, 127, 130);
    internal static readonly Color Selection = Color.FromArgb(232, 244, 243);
    internal static readonly Color Sidebar = Color.FromArgb(23, 39, 55);
    internal static readonly Color Text = Color.FromArgb(32, 45, 61);
    internal static readonly Color Muted = Color.FromArgb(100, 116, 135);
    internal static readonly Color Error = Color.FromArgb(184, 56, 64);
    internal static readonly Color Success = Color.FromArgb(20, 117, 75);
    internal static readonly Color Warning = Color.FromArgb(155, 96, 18);
    internal static readonly Font Body = new("Segoe UI", 9.5f);
    internal static readonly Font Strong = new("Segoe UI", 9.5f, FontStyle.Bold);
    internal static readonly Font Metric = new("Segoe UI", 16, FontStyle.Bold);
    internal static readonly Font Title = new("Segoe UI", 20, FontStyle.Bold);
    internal static readonly Font Section = new("Segoe UI", 12, FontStyle.Bold);
    internal static readonly Font Caption = new("Segoe UI", 9);
    internal static readonly Font Seat = new("Segoe UI", 8.5f);

    internal static Label Heading(string text) => new()
    {
        Text = text, UseMnemonic = false, AutoSize = true, Font = Title, ForeColor = Text,
        Margin = new Padding(0, 0, 0, 8)
    };

    internal static Label Note(string text) => new()
    {
        Text = text, UseMnemonic = false, AutoSize = true, ForeColor = Muted,
        Margin = new Padding(0, 0, 0, 16)
    };
    internal static TableLayoutPanel MetricCard(string title, string id, string value, Color? color = null)
    {
        var card = new TableLayoutPanel { BackColor = Surface, Padding = new Padding(14), Width = 260, Height = 116, ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 0, 12, 12) };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 30)); card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        card.Controls.Add(new Label { Text = title, ForeColor = Muted, Font = Caption, Dock = DockStyle.Fill }, 0, 0);
        var number = new Label { Name = id, Text = value, ForeColor = color ?? Text, Font = Metric, Dock = DockStyle.Fill };
        void FitNumber()
        {
            number.Font = TextRenderer.MeasureText(number.Text, Metric).Width > card.ClientSize.Width - card.Padding.Horizontal - 6 ? Strong : Metric;
            card.PerformLayout();
        }
        card.SizeChanged += (_, _) => FitNumber(); number.TextChanged += (_, _) => FitNumber();
        card.Controls.Add(number, 0, 1);
        return card;
    }

    internal static FlowLayoutPanel Toolbar() => new()
    {
        AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 16),
        Padding = new Padding(0), BackColor = Background
    };

    internal static void Button(Button button, bool primary = false, bool destructive = false)
    {
        button.UseMnemonic = false;
        button.FlatStyle = FlatStyle.Flat;
        button.UseVisualStyleBackColor = false;
        button.BackColor = primary ? Primary : Surface;
        button.ForeColor = primary ? Color.White : destructive ? Error : Text;
        button.FlatAppearance.BorderColor = destructive ? Color.FromArgb(226, 187, 190) : Border;
        button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(6, 104, 108) : Selection;
        button.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(5, 89, 94) : Border;
        button.AutoSize = true;
        button.MinimumSize = new Size(110, 38);
        button.Padding = new Padding(12, 3, 12, 3);
        button.Margin = new Padding(0, 0, 8, 8);
        button.Font = Body;
    }

    internal static void Control(Control control)
    {
        if (control is Button) return;
        control.ForeColor = Text;
        control.Margin = new Padding(0, 0, 0, 12);
        switch (control)
        {
            case DataGridView grid: Grid(grid); break;
            case TextBox box: box.BackColor = Surface; box.BorderStyle = BorderStyle.FixedSingle; break;
            case ComboBox box: box.BackColor = Surface; box.FlatStyle = FlatStyle.Standard; break;
            case NumericUpDown number: number.BackColor = Surface; number.BorderStyle = BorderStyle.FixedSingle; break;
            case DateTimePicker picker:
                picker.CalendarMonthBackground = Surface; picker.CalendarForeColor = Text;
                picker.CalendarTitleBackColor = Elevated; picker.CalendarTitleForeColor = Text;
                break;
            case CheckedListBox checks: checks.BackColor = Surface; checks.BorderStyle = BorderStyle.FixedSingle; break;
            case CheckBox check: check.UseMnemonic = false; check.BackColor = Color.Transparent; break;
            case Label label:
                label.UseMnemonic = false;
                label.ForeColor = Muted;
                label.Margin = new Padding(0, 0, 0, 4);
                break;
        }
    }

    internal static void Status(Label status)
    {
        status.UseMnemonic = false;
        status.BackColor = Surface; status.ForeColor = Muted;
        status.Font = Caption; status.Height = 48;
        status.Padding = new Padding(24, 8, 24, 8);
        status.AccessibleName = "Trạng thái và hướng dẫn";
    }

    internal static void Grid(DataGridView grid)
    {
        grid.CellFormatting -= FormatBoolean; grid.CellFormatting += FormatBoolean;
        grid.Font = Body; grid.BackgroundColor = Surface; grid.BorderStyle = BorderStyle.None;
        grid.EnableHeadersVisualStyles = false; grid.GridColor = Border;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        { BackColor = Elevated, ForeColor = Muted, SelectionBackColor = Elevated, SelectionForeColor = Muted, Font = Strong, Padding = new Padding(10, 6, 10, 6), WrapMode = DataGridViewTriState.True };
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        grid.DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Surface, ForeColor = Text, SelectionBackColor = Selection,
            SelectionForeColor = Text, Padding = new Padding(8, 4, 8, 4), NullValue = "—"
        };
        grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(250, 251, 253);
        grid.RowTemplate.Height = 42; grid.RowHeadersVisible = false;
        foreach (DataGridViewRow row in grid.Rows) row.Height = 42;
        grid.AllowUserToResizeRows = false; grid.ShowCellToolTips = true;
        grid.Margin = new Padding(0, 0, 0, 16);
        foreach (DataGridViewColumn column in grid.Columns)
        {
            var field = string.IsNullOrEmpty(column.DataPropertyName) ? column.Name : column.DataPropertyName;
            if (field.EndsWith("revision", StringComparison.OrdinalIgnoreCase)) column.Visible = false;
            column.MinimumWidth = 90;
            if (field is "id" or "itemId" or "showtimeId") { column.MinimumWidth = 60; column.FillWeight = 55; }
            else if (field is "ageRatingCode" or "durationMinutes" or "formatCode") { column.MinimumWidth = 75; column.FillWeight = 75; }
            if (field.EndsWith("Utc", StringComparison.OrdinalIgnoreCase) || field.Contains("Local", StringComparison.OrdinalIgnoreCase)) { column.MinimumWidth = 170; column.FillWeight = 155; }
            else if (field is "startDate" or "endDate" or "startsOn" or "endsOn") { column.MinimumWidth = 125; column.FillWeight = 120; }
            if (field.Contains("Minutes", StringComparison.OrdinalIgnoreCase) || field.Contains("Percent", StringComparison.OrdinalIgnoreCase) || field == "revision") column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            if (field.Contains("title", StringComparison.OrdinalIgnoreCase) || field.Contains("name", StringComparison.OrdinalIgnoreCase) || field == "reason")
            { column.FillWeight = 180; column.MinimumWidth = 170; }
            if (field.Contains("amount", StringComparison.OrdinalIgnoreCase) || field.Contains("price", StringComparison.OrdinalIgnoreCase) || field.Contains("revenue", StringComparison.OrdinalIgnoreCase) || field.Contains("total", StringComparison.OrdinalIgnoreCase) || field.Contains("count", StringComparison.OrdinalIgnoreCase) || field.Contains("quantity", StringComparison.OrdinalIgnoreCase) || field.Contains("factor", StringComparison.OrdinalIgnoreCase) || field.Contains("surcharge", StringComparison.OrdinalIgnoreCase))
                column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        }
    }
    private static void FormatBoolean(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (sender is DataGridView grid && e.ColumnIndex >= 0 && (grid.Columns[e.ColumnIndex] is DataGridViewCheckBoxColumn
            || e.RowIndex >= 0 && grid.Rows[e.RowIndex].Cells[e.ColumnIndex] is DataGridViewCheckBoxCell)) return;
        bool? value = e.Value is bool boolean ? boolean : bool.TryParse(e.Value?.ToString(), out var parsed) ? parsed : null;
        if (value is null) return;
        e.Value = value.Value ? "Có" : "Không"; e.FormattingApplied = true;
    }

    internal static void Fit(FlowLayoutPanel content)
    {
        var width = Math.Max(240, content.ClientSize.Width - content.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 8);
        foreach (Control child in content.Controls)
        {
            if (child is DataGridView || child is FlowLayoutPanel || child is TableLayoutPanel)
            {
                if (child.Name == "editorFields" && child.MinimumSize.Width != width) child.MinimumSize = new Size(width, 0);
                if (child.MaximumSize.Width != width) child.MaximumSize = new Size(width, int.MaxValue);
                if (child.Width != width) child.Width = width;
                if (child.Name == "dashboardLayout") child.Height = Math.Max(340, content.ClientSize.Height - content.Padding.Vertical - 105);
            }
            else if (child is Label label) label.MaximumSize = new Size(width, label.AutoSize ? 0 : int.MaxValue);
            else if (child is TextBox or ComboBox or CheckedListBox) child.Width = Math.Min(640, width);
            else if (child is Button { Name: "loginButton" } button) button.Width = width;
        }
    }
}
