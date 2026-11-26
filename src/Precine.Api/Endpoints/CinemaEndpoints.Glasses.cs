using System.Security.Claims;
using Precine.Infrastructure.Glasses;

namespace Precine.Api.Endpoints;

public static partial class CinemaEndpoints
{
    private static void MapGlasses(RouteGroupBuilder g)
    {
        MapGlassReturns(g);
        g.MapGet("/glasses/showtimes", async (HttpRequest req, GlassService svc, CancellationToken ct) =>
        {
            var (page, size) = Page(req);
            return Results.Ok(await svc.Showtimes(page, size, ct));
        }).RequireAuthorization("GlassShowsRead");
        g.MapGet("/glasses/warnings", async (GlassService svc, CancellationToken ct) => Results.Ok(await svc.Warnings(ct)))
            .RequireAuthorization("glass.view");
        g.MapGet("/glasses/stock", async (GlassService svc, CancellationToken ct) => Results.Ok(await svc.Stock(ct)))
            .RequireAuthorization("glass.view");
        g.MapGet("/glasses/transactions", async (HttpRequest req, GlassService svc, CancellationToken ct) =>
        {
            var (page, size) = Page(req);
            long? showtime = null;
            if (req.Query.ContainsKey("showtimeId"))
            {
                if (!long.TryParse(req.Query["showtimeId"], out var id) || id <= 0)
                    Fail(400, "VALIDATION_ERROR", "Invalid showtime filter.");
                showtime = id;
            }
            return Results.Ok(await svc.Transactions(page, size, showtime, ct));
        }).RequireAuthorization("glass.view");
        g.MapPost("/glasses/transactions", async (GlassAdjustmentRequest body, HttpRequest req, ClaimsPrincipal user, GlassService svc, CancellationToken ct) =>
        {
            if (!Precine.Api.Auth.EmployeeAuthorization.HasPermission(req.HttpContext, body.Operation == "ReceiveReady" ? "glass.receive" : "glass.adjust"))
                Fail(403, "FORBIDDEN", "Bạn không có quyền thực hiện thao tác này.");
            var value = req.Headers.IfMatch.ToString().Trim().Trim('"');
            if (!long.TryParse(value, out long revision) || revision <= 0)
                Fail(428, "REVISION_REQUIRED", "A positive If-Match stock revision is required.");
            var result = await svc.Adjust(Employee(user), revision, body, ct);
            return result.Replayed ? Results.Ok(result.Response)
                : Results.Created("/api/v1/glasses/transactions", result.Response);
        }).RequireAuthorization("GlassStockWrite");
    }
}
