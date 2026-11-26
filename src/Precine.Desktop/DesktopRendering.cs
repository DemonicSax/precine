using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Precine.Desktop;

internal sealed class BufferedFlowPanel : FlowLayoutPanel
{
    internal BufferedFlowPanel() { DoubleBuffered = true; ResizeRedraw = true; }
}

internal sealed class BufferedPanel : Panel
{
    internal BufferedPanel() { DoubleBuffered = true; ResizeRedraw = true; }
}

internal sealed class BufferedGrid : DataGridView
{
    internal BufferedGrid() { DoubleBuffered = true; }
    internal bool PageRowsOnly;
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (!PageRowsOnly) base.OnMouseWheel(e);
    }
}

// Only for synchronous shell rebuilds; never keep redraw disabled during an API request.
internal sealed class PaintBatch : IDisposable
{
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    private readonly Control control;
    private readonly bool redraw;
    internal PaintBatch(Control control)
    {
        this.control = control;
        redraw = control.IsHandleCreated && control.Visible;
        control.SuspendLayout();
        if (redraw) SendMessage(control.Handle, 0x000B, IntPtr.Zero, IntPtr.Zero);
    }
    public void Dispose()
    {
        if (control.IsDisposed) return;
        try { control.ResumeLayout(true); }
        finally
        {
            if (redraw)
            {
                SendMessage(control.Handle, 0x000B, new IntPtr(1), IntPtr.Zero);
                control.Invalidate(true);
            }
        }
    }
}

internal static class GridViewState
{
    private static IEnumerable<Control> Children(Control parent) => parent.Controls.Cast<Control>()
        .SelectMany(child => new[] { child }.Concat(Children(child)));

    private static object? Key(DataGridViewRow? row) => row?.DataBoundItem is EmployeeRow employee ? employee.Id
        : row?.Tag is System.Text.Json.Nodes.JsonObject data ? (data["id"] ?? data["itemId"] ?? data["movieId"] ?? data["showtimeId"])?.ToString() ?? row.Cells[0].Value
        : row?.Cells[0].Value;
    private static string Schema(DataGridView grid) => string.Join("|", grid.Columns.Cast<DataGridViewColumn>().Select(c => c.Name));
    internal static void Restore(Control old, Control replacement) => Capture(old)(replacement);
    internal static Action<Control> Capture(Control old)
    {
        var grids = Children(old).OfType<DataGridView>().Select(grid => new
        {
            Schema = Schema(grid), Selected = Key(grid.CurrentRow), Column = grid.CurrentCell?.ColumnIndex ?? 0,
            Top = grid.FirstDisplayedScrollingRowIndex < 0 ? null : Key(grid.Rows[grid.FirstDisplayedScrollingRowIndex]),
            SortedColumn = grid.SortedColumn?.Index, grid.SortOrder,
            Columns = grid.Columns.Cast<DataGridViewColumn>().Select(c => (c.FillWeight, c.Width)).ToArray()
        }).ToArray();
        var searches = Children(old).OfType<TextBox>().Where(x => x.Name.StartsWith("gridSearch") || x.Name == "employeeSearch")
            .Select(x => (x.Name, x.Text)).ToArray();
        var filters = Children(old).OfType<ComboBox>().Where(x => x.Name is "movieFormatFilter" or "moviePeriodFilter")
            .Select(x => (x.Name, x.SelectedIndex)).ToArray();
        return replacement =>
        {
            var after = Children(replacement).OfType<DataGridView>().ToArray();
            if (grids.Length == 0 || grids.Length != after.Length || !grids.Zip(after).All(p => p.First.Schema == Schema(p.Second))) return;
            // Only local display state; never restore business inputs or paging parameters.
            foreach (var (name, text) in searches)
                if (Children(replacement).OfType<TextBox>().FirstOrDefault(x => x.Name == name) is { } target) target.Text = text;
            foreach (var (name, index) in filters)
                if (Children(replacement).OfType<ComboBox>().FirstOrDefault(x => x.Name == name) is { } target && index < target.Items.Count) target.SelectedIndex = index;
            foreach (var (source, target) in grids.Zip(after))
            {
                for (int i = 0; i < target.ColumnCount; i++)
                {
                    if (target.AutoSizeColumnsMode == DataGridViewAutoSizeColumnsMode.Fill) target.Columns[i].FillWeight = source.Columns[i].FillWeight;
                    else target.Columns[i].Width = source.Columns[i].Width;
                }
                if (source.SortedColumn is { } sorted && source.SortOrder != SortOrder.None)
                    target.Sort(target.Columns[sorted], source.SortOrder == SortOrder.Descending ? ListSortDirection.Descending : ListSortDirection.Ascending);
                var selected = target.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => r.Visible && Equals(Key(r), source.Selected));
                if (selected is not null) target.CurrentCell = selected.Cells[Math.Min(source.Column, target.ColumnCount - 1)];
                var top = target.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => r.Visible && Equals(Key(r), source.Top));
                if (top is not null) target.FirstDisplayedScrollingRowIndex = top.Index;
            }
        };
    }
}
