using System.Globalization;
using System.Text;

namespace Precine.Desktop;

// Only the showtime editor uses this picker; typed text never identifies a movie.
internal sealed class ShowtimeMoviePicker : UserControl
{
    internal sealed record Movie(string Id, string Title)
    {
        public override string ToString() => $"{Title} — Mã phim: {Id}";
    }
    private readonly List<Movie> movies;
    private readonly TextBox query = new() { Name = "showtimeMovieQuery", Dock = DockStyle.Top, AccessibleName = "Tìm phim theo tên" };
    private readonly ListBox results = new() { Name = "showtimeMovieResults", Dock = DockStyle.Fill, IntegralHeight = false, AccessibleName = "Kết quả tìm phim" };
    private readonly Label empty = new() { Name = "showtimeMovieEmpty", Dock = DockStyle.Fill, Text = "Không tìm thấy phim phù hợp." };
    private bool confirming;
    internal string? SelectedId { get; private set; }
    internal event EventHandler? SelectionChanged;

    internal ShowtimeMoviePicker(IEnumerable<Movie> movies, string? existingId)
    {
        Name = "showtimeMovie"; Width = 600; Height = 32;
        this.movies = movies.ToList(); Controls.Add(results); Controls.Add(empty); Controls.Add(query);
        results.Visible = empty.Visible = false;
        query.TextChanged += (_, _) =>
        {
            if (confirming) return;
            SelectedId = null; Filter(); SelectionChanged?.Invoke(this, EventArgs.Empty);
        };
        query.Click += (_, _) => Filter();
        SizeChanged += (_, _) => { if (Parent is TableLayoutPanel card && card.RowStyles.Count > 1 && card.RowStyles[1].Height != Math.Max(40, Height)) card.RowStyles[1].Height = Math.Max(40, Height); };
        query.KeyDown += Navigate; results.KeyDown += Navigate;
        results.MouseClick += (_, e) => { if (results.IndexFromPoint(e.Location) >= 0) Confirm(); };
        var existing = this.movies.SingleOrDefault(x => x.Id == existingId);
        if (existing is not null) { SelectedId = existing.Id; query.Text = existing.ToString(); }
        else if (existingId is not null) query.Text = $"Phim hiện tại không còn trong danh sách lựa chọn — Mã phim: {existingId}";
        // Initial text is descriptive, not a user edit; don't open the list on entry.
        SelectedId = existing?.Id; Collapse();
    }
    private static string Fold(string value)
    {
        var text = new StringBuilder();
        foreach (char c in value.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) text.Append(c is 'đ' or 'Đ' ? 'd' : char.ToLowerInvariant(c));
        return text.ToString();
    }
    private void Filter()
    {
        results.Items.Clear();
        string term = SelectedId is null ? Fold(query.Text) : "";
        foreach (var movie in movies.Where(x => Fold(x.Title).Contains(term, StringComparison.Ordinal))) results.Items.Add(movie);
        results.SelectedIndex = -1; Height = 154;
        results.Visible = results.Items.Count > 0; empty.Visible = !results.Visible;
    }
    private void Collapse() { results.Visible = empty.Visible = false; Height = 32; }
    private void Confirm()
    {
        if (results.SelectedItem is not Movie movie) return;
        confirming = true;
        try { query.Text = movie.ToString(); SelectedId = movie.Id; }
        finally { confirming = false; }
        Collapse(); SelectionChanged?.Invoke(this, EventArgs.Empty); query.Focus();
    }
    private void Navigate(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { Collapse(); }
        else if (e.KeyCode is Keys.Up or Keys.Down)
        {
            if (!results.Visible) Filter();
            if (results.Items.Count > 0) results.SelectedIndex = Math.Clamp(results.SelectedIndex + (e.KeyCode == Keys.Down ? 1 : -1), 0, results.Items.Count - 1);
        }
        else if (e.KeyCode == Keys.Enter) Confirm();
        else return;
        e.Handled = true; e.SuppressKeyPress = true;
    }
}
