using System.Collections.Concurrent;

namespace Precine.Api.Booking;

// Connection handles only; permissions are always read from the database.
public sealed class EmployeeConnections
{
    private readonly ConcurrentDictionary<string, (long EmployeeId, Action Abort)> connections = new();
    public void Add(string connectionId, long employeeId, Action abort) => connections[connectionId] = (employeeId, abort);
    public void Remove(string connectionId) => connections.TryRemove(connectionId, out _);
    public void Revoke(IEnumerable<long> employeeIds)
    {
        var ids = employeeIds.ToHashSet();
        foreach (var entry in connections)
            if (ids.Contains(entry.Value.EmployeeId) && connections.TryRemove(entry.Key, out var connection)) connection.Abort();
    }
}
