using System.Security.Claims;
using Precine.Infrastructure.Glasses;

namespace Precine.Api.Endpoints;

public static partial class CinemaEndpoints
{
    private static void MapGlassReturns(RouteGroupBuilder g)
    {
        g.MapGet("/glasses/returns", async (HttpRequest req, GlassService svc, CancellationToken ct) =>
        {
            var (page, size) = Page(req);
            return Results.Ok(await svc.Returns(page, size, ct));
        }).RequireAuthorization("glass.returns.view");
        g.MapGet("/glasses/showtimes/{id:long}/return", async (long id, GlassService svc, CancellationToken ct) =>
            Results.Ok(await svc.ReturnDetail(id, ct))).RequireAuthorization("glass.returns.view");
        g.MapPost("/glasses/showtimes/{id:long}/return", async (long id, GlassReturnRequest body, HttpRequest req,
            ClaimsPrincipal user, GlassService svc, CancellationToken ct) =>
        {
            var value = req.Headers.IfMatch.ToString().Trim().Trim('"');
            if (!long.TryParse(value, out long revision) || revision <= 0)
                Fail(428, "REVISION_REQUIRED", "A positive If-Match stock revision is required.");
            var result = await svc.Return(id, Employee(user), revision, body, ct);
            return result.Replayed ? Results.Ok(result.Response)
                : Results.Created($"/api/v1/glasses/showtimes/{id}/return", result.Response);
        }).RequireAuthorization("glass.return");
    }
}
