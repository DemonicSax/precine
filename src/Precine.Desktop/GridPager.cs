using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;

namespace Precine.Desktop;

internal sealed class GridPagingState
{
    internal int Page = 1;
    internal int PageSize = 20;
    internal string Search = "";
    internal int SortColumn = -1;
    internal bool Descending;
}

internal sealed class GridPager : FlowLayoutPanel
{
    private sealed record Entry(object? Item, object?[] Values, string SearchText);
    internal Action<string, double>? Measure;
    private readonly DataGridView grid;
    private readonly GridPagingState state;
    private readonly List<Entry> entries;
    private List<Entry> results;
    private List<Entry>? displayed;
    private Func<object?, bool> filter = _ => true;
    private TextBox? search;
    private Label? resultCount;
    private readonly bool employees, directRows;
    private readonly Button first, previous, next, last;
    private readonly TextBox input;
    private readonly Label totals;
    private bool rendering, fitPending;
    private int Pages => (results.Count + state.PageSize - 1) / state.PageSize;

    internal GridPager(DataGridView grid, string prefix, GridPagingState state, JsonArray? data = null, Action<string, double>? measure = null)
    {
        this.grid = grid; this.state = state; Measure = measure;
        Name = prefix + "Paging"; AutoSize = true; WrapContents = false;
        employees = grid.DataSource is List<EmployeeRow>;
        directRows = data is not null;
        long entriesStart = Stopwatch.GetTimestamp();
        // The showtime and movie lists opt into building page rows directly from its full DTOs.
        entries = data is not null ? data.OfType<JsonObject>().Select(DirectEntry).ToList() : employees
            ? ((List<EmployeeRow>)grid.DataSource!).Select(row =>
            {
                var values = grid.Columns.Cast<DataGridViewColumn>().Select(c => TypeDescriptor.GetProperties(row)[c.DataPropertyName]?.GetValue(row)).ToArray();
                return new Entry(row, values, string.Join(" ", grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).Select(c => values[c.Index])));
            }).ToList()
            : grid.Rows.Cast<DataGridViewRow>().Select(row => new Entry(row.Tag, row.Cells.Cast<DataGridViewCell>().Select(c => c.Value).ToArray(),
                string.Join(" ", row.Cells.Cast<DataGridViewCell>().Where(c => c.Visible).Select(c => c.FormattedValue)))).ToList();
        Measure?.Invoke("pager-entries", Stopwatch.GetElapsedTime(entriesStart).TotalMilliseconds);
        results = entries;
        Button Navigation(string part, string caption, Func<int> destination)
        {
            var button = new Button { Name = prefix + part + "Button", Text = caption, AccessibleName = part switch
                { "First" => "Trang đầu", "Previous" => "Trang trước", "Next" => "Trang sau", _ => "Trang cuối" }, AutoSize = true, MinimumSize = new Size(48, 36) };
            DesktopTheme.Button(button); button.MinimumSize = new Size(48, 36);
            button.Click += (_, _) => GoTo(destination()); Controls.Add(button); return button;
        }
        first = Navigation("First", "<<", () => 1);
        previous = Navigation("Previous", "<", () => state.Page - 1);
        Controls.Add(new Label { Text = "Trang", AutoSize = true, Margin = new Padding(8, 10, 4, 0) });
        input = new TextBox { Name = prefix + "PageInput", AccessibleName = "Số trang", Width = 64, TextAlign = HorizontalAlignment.Center };
        Controls.Add(input);
        input.KeyDown += (_, e) =>
        {
            if (!input.Enabled || e.KeyCode != Keys.Enter) return;
            e.Handled = true; e.SuppressKeyPress = true;
            if (int.TryParse(input.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int page) && page >= 1 && page <= Pages) GoTo(page);
            else InvalidPage();
        };
        next = Navigation("Next", ">", () => state.Page + 1);
        last = Navigation("Last", ">>", () => Pages);
        totals = new Label { Name = prefix + "PageTotals", AutoSize = true, Margin = new Padding(8, 10, 4, 0) };
        Controls.Add(totals);
        Render();
        grid.ScrollBars = ScrollBars.Horizontal;
        if (grid is BufferedGrid buffered) buffered.PageRowsOnly = true;
        grid.SizeChanged += QueueFit;
        grid.Layout += QueueFit;
        grid.ColumnWidthChanged += QueueFit;
        grid.ColumnHeadersHeightChanged += QueueFit;
        foreach (DataGridViewColumn column in grid.Columns) column.SortMode = DataGridViewColumnSortMode.Programmatic;
        grid.ColumnHeaderMouseClick += SortColumn;
        grid.Tag = this;
        Rebuild(false);
        FitRows();
    }

    private Entry DirectEntry(JsonObject item)
    {
        var values = grid.Columns.Cast<DataGridViewColumn>().Select(c => (object?)item[c.Name]?.ToString()).ToArray();
        string SearchValue(DataGridViewColumn column)
        {
            string value = values[column.Index]?.ToString() ?? "";
            if (column.Name is "startDate" or "endDate" && DateOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return date.ToString("dd/MM/yyyy");
            if (bool.TryParse(value, out var boolean)) return boolean ? "Có" : "Không";
            return column.Name.EndsWith("Utc", StringComparison.Ordinal) && DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var instant)
                ? instant.ToOffset(TimeSpan.FromHours(7)).ToString("dd/MM/yyyy HH:mm") : value;
        }
        return new Entry(item, values, string.Join(" ", grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).Select(SearchValue)));
    }

    internal void ReplaceRows(JsonArray data)
    {
        if (!directRows) throw new InvalidOperationException("Direct rows are required");
        string? selected = (grid.CurrentRow?.Tag as JsonObject)?["id"]?.ToString();
        int column = grid.CurrentCell?.ColumnIndex ?? 0;
        long start = Stopwatch.GetTimestamp();
        var updated = data.OfType<JsonObject>().Select(DirectEntry).ToList();
        entries.Clear(); entries.AddRange(updated);
        Measure?.Invoke("pager-entries", Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        // Reuse the live search/sort/page and controls. Full DTOs, including hidden revisions, are replaced.
        Rebuild(false);
        if (selected is not null && grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => (r.Tag as JsonObject)?["id"]?.ToString() == selected) is { } retained)
            grid.CurrentCell = retained.Cells[Math.Min(column, grid.ColumnCount - 1)];
    }

    private void InvalidPage()
    {
        using var dialog = new Form { Name = "invalidPageDialog", Text = "Trang không hợp lệ", ClientSize = new Size(420, 150),
            Font = DesktopTheme.Body, BackColor = DesktopTheme.Surface, ForeColor = DesktopTheme.Text,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent };
        var message = new Label { Text = $"Nhập số nguyên từ 1 đến {Pages}.", Dock = DockStyle.Fill, Padding = new Padding(20), TextAlign = ContentAlignment.MiddleLeft };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 60, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(12) };
        var close = new Button { Text = "Đóng", AutoSize = true, DialogResult = DialogResult.OK };
        DesktopTheme.Button(close); actions.Controls.Add(close);
        dialog.Controls.Add(message); dialog.Controls.Add(actions);
        dialog.AcceptButton = dialog.CancelButton = close;
        dialog.ShowDialog(FindForm());
        input.Text = state.Page.ToString(CultureInfo.InvariantCulture); input.Focus(); input.SelectAll();
    }

    internal void ConnectSearch(TextBox box)
    {
        search = box; search.AccessibleName = search.PlaceholderText = "Tìm kiếm";
        search.Text = state.Search; search.TextChanged += SearchChanged;
        Rebuild(false);
    }

    internal void ConnectResultCount(Label label) { resultCount = label; Render(); }

    internal void Filter(Func<object?, bool> predicate, bool resetPage)
    {
        filter = predicate; Rebuild(resetPage);
    }

    private void SearchChanged(object? sender, EventArgs e)
    {
        if (search is null || state.Search == search.Text) return;
        state.Search = search.Text; Rebuild(true);
    }

    private void SortColumn(object? sender, DataGridViewCellMouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || e.ColumnIndex < 0) return;
        state.Descending = state.SortColumn == e.ColumnIndex && !state.Descending;
        state.SortColumn = e.ColumnIndex;
        Rebuild(true);
    }

    private void Rebuild(bool resetPage)
    {
        long start = Stopwatch.GetTimestamp();
        IEnumerable<Entry> matching = entries.Where(entry => filter(entry.Item) && entry.SearchText.Contains(state.Search.Trim(), StringComparison.CurrentCultureIgnoreCase));
        if (state.SortColumn >= 0 && state.SortColumn < grid.Columns.Count)
        {
            var comparer = Comparer<object?>.Create((a, b) =>
            {
                if (a is null || b is null) return a is null ? b is null ? 0 : -1 : 1;
                if (decimal.TryParse(a.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var left) && decimal.TryParse(b.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var right)) return left.CompareTo(right);
                return StringComparer.CurrentCultureIgnoreCase.Compare(a.ToString(), b.ToString());
            });
            matching = state.Descending ? matching.OrderByDescending(x => x.Values[state.SortColumn], comparer) : matching.OrderBy(x => x.Values[state.SortColumn], comparer);
        }
        results = matching.ToList();
        Measure?.Invoke("pager-filter-sort", Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        if (resetPage) state.Page = 1;
        Render();
    }

    private void QueueFit(object? sender, EventArgs e)
    {
        if (rendering || fitPending || IsDisposed || grid.IsDisposed) return;
        if (!grid.IsHandleCreated) { FitRows(); return; }
        fitPending = true;
        grid.BeginInvoke((Action)(() => { fitPending = false; if (!IsDisposed && !grid.IsDisposed) FitRows(); }));
    }

    private void FitRows()
    {
        int border = grid.BorderStyle == BorderStyle.None ? 0 : 2 * (grid.BorderStyle == BorderStyle.Fixed3D ? SystemInformation.Border3DSize.Height : SystemInformation.BorderSize.Height);
        int width = grid.ClientSize.Width - border - (grid.RowHeadersVisible ? grid.RowHeadersWidth : 0);
        int horizontal = grid.Columns.GetColumnsWidth(DataGridViewElementStates.Visible) > width ? SystemInformation.HorizontalScrollBarHeight : 0;
        int available = grid.ClientSize.Height - border - (grid.ColumnHeadersVisible ? grid.ColumnHeadersHeight : 0) - horizontal;
        int size = Math.Max(1, available / grid.RowTemplate.Height);
        if (state.PageSize == size) return;
        var selected = directRows ? grid.CurrentRow?.Tag : null;
        int column = grid.CurrentCell?.ColumnIndex ?? 0;
        int firstRow = Math.Max(0, state.Page - 1) * state.PageSize;
        state.PageSize = size;
        state.Page = firstRow / size + 1;
        Render();
        if (selected is not null && grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(row => ReferenceEquals(row.Tag, selected)) is { } retained)
            grid.CurrentCell = retained.Cells[Math.Min(column, grid.ColumnCount - 1)];
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            grid.SizeChanged -= QueueFit; grid.Layout -= QueueFit;
            grid.ColumnWidthChanged -= QueueFit; grid.ColumnHeadersHeightChanged -= QueueFit;
            grid.ColumnHeaderMouseClick -= SortColumn;
            if (search is not null) search.TextChanged -= SearchChanged;
        }
        base.Dispose(disposing);
    }

    private void GoTo(int page) { if (Pages == 0) return; state.Page = Math.Clamp(page, 1, Pages); Render(); }
    internal void RestorePosition(int page, int pageSize) { FitRows(); GoTo(Math.Max(0, page - 1) * pageSize / state.PageSize + 1); }

    private void Render()
    {
        if (rendering) return;
        long start = Stopwatch.GetTimestamp();
        rendering = true;
        try
        {
            state.Page = Pages == 0 ? 0 : Math.Clamp(state.Page, 1, Pages);
            var rows = results.Skip((state.Page - 1) * state.PageSize).Take(state.PageSize).ToList();
            if (displayed is null || !rows.SequenceEqual(displayed))
            {
                if (employees) grid.DataSource = rows.Select(x => (EmployeeRow)x.Item!).ToList();
                else
                {
                    grid.Rows.Clear();
                    foreach (var row in rows)
                    {
                        var view = (DataGridViewRow)grid.RowTemplate.Clone();
                        view.CreateCells(grid, row.Values.Select(value => value!).ToArray());
                        view.Tag = row.Item; grid.Rows.Add(view);
                    }
                }
                displayed = rows;
            }
            foreach (DataGridViewColumn column in grid.Columns)
                column.HeaderCell.SortGlyphDirection = column.Index == state.SortColumn ? state.Descending ? SortOrder.Descending : SortOrder.Ascending : SortOrder.None;
            input.Text = state.Page.ToString(CultureInfo.InvariantCulture);
            input.Enabled = Pages > 0;
            first.Enabled = previous.Enabled = state.Page > 1;
            next.Enabled = last.Enabled = state.Page < Pages;
            totals.Text = $"/ {Pages} • {results.Count} bản ghi";
            if (resultCount is not null)
            {
                resultCount.Text = results.Count == 0 ? "Không có kết quả" : $"{results.Count} bản ghi • Chọn một dòng để thao tác";
                resultCount.AccessibleName = resultCount.Text;
            }
        }
        finally { rendering = false; Measure?.Invoke("pager-render", Stopwatch.GetElapsedTime(start).TotalMilliseconds); }
    }
}
