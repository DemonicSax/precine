using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Precine.Desktop;

// Fixed display snapshots for the round-6/7 tables, owned by one API session.
internal sealed class SessionTables : IDisposable
{
    internal readonly TableSnapshot<EmployeePage> Employees = new();
    internal readonly TableSnapshot<JsonNode> Transactions = new();
    internal readonly TableSnapshot<JsonNode> Showtimes = new();
    internal readonly TableSnapshot<JsonNode> Sales = new();
    internal readonly TableSnapshot<JsonNode> Movies = new();
    internal int MovieFormat, MoviePeriod;
    private readonly Dictionary<(string Room, DateTime Day), TableSnapshot<JsonNode>> schedules = new();
    private CancellationTokenSource session = new();
    internal CancellationToken Token => session.Token;
    internal TableSnapshot<JsonNode> Schedule(string room, DateTime day)
    {
        var key = (room, day.Date);
        if (!schedules.TryGetValue(key, out var value)) schedules[key] = value = new();
        return value;
    }
    internal void InvalidateSchedules() { foreach (var value in schedules.Values) value.Invalidate(); }
    internal void Clear()
    {
        session.Cancel(); session.Dispose(); session = new();
        Employees.Invalidate(); Transactions.Invalidate(); Showtimes.Invalidate(); Sales.Invalidate(); Movies.Invalidate();
        InvalidateSchedules(); schedules.Clear();
        Employees.ResetView(); Transactions.ResetView(); Showtimes.ResetView(); Sales.ResetView(); Movies.ResetView();
        MovieFormat = MoviePeriod = 0;
    }
    internal static async Task<JsonNode> Pages(EmployeeApi api, string path, CancellationToken token, string totalField = "total", Action<string, double>? measure = null)
    {
        JsonNode? first = null;
        int? expectedTotal = null;
        var rows = new JsonArray();
        for (int page = 1; ; page++)
        {
            long readStart = Stopwatch.GetTimestamp();
            var data = await api.SendAsync<JsonNode>(HttpMethod.Get, "api/v1/" + path + (path.Contains('?') ? "&" : "?") + $"page={page}&pageSize=100", operationToken: token);
            measure?.Invoke("http-parse", Stopwatch.GetElapsedTime(readStart).TotalMilliseconds);
            long aggregateStart = Stopwatch.GetTimestamp();
            if (data?["items"] is not JsonArray items || data[totalField] is not JsonValue total || !total.TryGetValue<int>(out var count) || count < 0)
                throw new JsonException("Invalid table response");
            expectedTotal ??= count;
            if (expectedTotal != count || items.Any(item => item is not JsonObject)) throw new JsonException("Inconsistent table response");
            first ??= data;
            foreach (var item in items) rows.Add(item?.DeepClone());
            measure?.Invoke("aggregate", Stopwatch.GetElapsedTime(aggregateStart).TotalMilliseconds);
            if (rows.Count == count) break;
            if (items.Count == 0 || rows.Count > count) throw new JsonException("Incomplete table response");
        }
        first["items"] = rows;
        return first;
    }
    public void Dispose() { Clear(); session.Dispose(); }
}

internal sealed class TableSnapshot<T> where T : class
{
    internal T? Data { get; private set; }
    internal Action<Control>? ViewState;
    internal GridPagingState Paging = new();
    internal void ResetView() { ViewState = null; Paging = new(); }
    private Task<T>? pending;
    private List<Func<bool>>? viewers;
    private int revision;
    internal void Invalidate() { revision++; Data = null; pending = null; viewers = null; }
    internal async Task<T> Refresh(Func<CancellationToken, Task<T>> read, CancellationToken session, Func<bool> viewerAlive)
    {
        while (true)
        {
            session.ThrowIfCancellationRequested();
            if (!viewerAlive()) throw new OperationCanceledException();
            int expected = revision;
            if (pending is null)
            {
                viewers = [viewerAlive];
                pending = Load(read, session, expected, viewers);
            }
            else viewers!.Add(viewerAlive);
            try { return await pending; }
            catch (OperationCanceledException) when (!session.IsCancellationRequested && expected != revision) { }
            catch (Exception) when (!session.IsCancellationRequested && expected != revision) { }
        }
    }
    private async Task<T> Load(Func<CancellationToken, Task<T>> read, CancellationToken session, int expected, List<Func<bool>> viewers)
    {
        // Publish the task before even a synchronous HTTP fixture can complete it.
        await Task.Yield();
        try
        {
            session.ThrowIfCancellationRequested();
            // Once HTTP starts it remains session-owned, including a late 401 after navigation.
            if (!viewers.Any(alive => alive())) throw new OperationCanceledException();
            var value = await read(session);
            session.ThrowIfCancellationRequested();
            if (expected != revision) throw new OperationCanceledException();
            Data = value;
            return value;
        }
        finally { if (expected == revision) { pending = null; this.viewers = null; } }
    }
}
