using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Precine.Infrastructure.Persistence;

namespace Precine.Api.Booking;
public sealed class SeatHub(PrecineDbContext db, EmployeeConnections connections) : Hub
{
    public override async Task OnConnectedAsync()
    {
        if (long.TryParse(Context.User?.FindFirstValue("accountId"), out var employeeId) && Context.User?.FindFirstValue("sub") == "employee:" + employeeId)
            connections.Add(Context.ConnectionId, employeeId, Context.Abort);
        if (!await ValidIdentity(Context.User!, Context.ConnectionAborted))
        {
            connections.Remove(Context.ConnectionId);
            Context.Abort();
            return;
        }

        await base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        connections.Remove(Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }

    public async Task JoinShowtime(long showtimeId)
    {
        if (!await ValidIdentity(Context.User!, Context.ConnectionAborted))
        {
            Context.Abort();
            throw new HubException("Identity revoked.");
        }

        if (!await db.Showtimes.AnyAsync(x => x.Id == showtimeId, Context.ConnectionAborted))
            throw new HubException("Showtime not found.");
        await Groups.AddToGroupAsync(Context.ConnectionId, Group(showtimeId), Context.ConnectionAborted);
    }

    public Task LeaveShowtime(long showtimeId) => Groups.RemoveFromGroupAsync(Context.ConnectionId, Group(showtimeId), Context.ConnectionAborted);
    public static string Group(long id) => "showtime:" + id;
    private async Task<bool> ValidIdentity(ClaimsPrincipal user, CancellationToken ct)
    {
        if (!long.TryParse(user.FindFirstValue("accountId"), out var id) || !int.TryParse(user.FindFirstValue("sv"), out var version))
            return false;
        if (user.FindFirstValue("sub") == "customer:" + id)
            return await db.CustomerAccounts.AnyAsync(x => x.Id == id && x.SecurityVersion == version, ct);
        return int.TryParse(user.FindFirstValue("pv"), out var permissionVersion) && user.FindFirstValue("sub") == "employee:" + id
            && await db.EmployeeAccounts.AnyAsync(x => x.Id == id && x.SecurityVersion == version && x.Role.PermissionVersion == permissionVersion && x.IsActive && !x.MustChangePassword && x.Role.Permissions.Any(p => p.PermissionKey == "counter.sell"), ct);
    }
}

public sealed class SeatExpiryWorker(IServiceScopeFactory scopes, IHubContext<SeatHub> hub, ILogger<SeatExpiryWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var cinema = scope.ServiceProvider.GetRequiredService<Precine.Infrastructure.Catalog.CinemaService>();
                var changes = scope.ServiceProvider.GetRequiredService<Precine.Infrastructure.Booking.BookingChanges>();
                await cinema.Write(() => Task.FromResult(true), stoppingToken);
                foreach (var id in changes.ShowtimeIds)
                    await hub.Clients.Group(SeatHub.Group(id)).SendAsync("SeatsChanged", new { showtimeId = id, serverNowUtc = cinema.Now }, stoppingToken);
            }
            catch (OperationCanceledException)when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                log.LogWarning("Seat expiry cleanup failed ({ExceptionType}); will retry.", ex.GetType().Name);
            }
        }
    }
}
