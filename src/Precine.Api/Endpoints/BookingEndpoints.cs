using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using Precine.Api.Booking;
using Precine.Api.Auth;
using Precine.Infrastructure.Booking;
using Precine.Infrastructure.Catalog;

namespace Precine.Api.Endpoints;
public static class BookingEndpoints
{
    public static IEndpointRouteBuilder MapBookingEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/booking");
        group.AddEndpointFilter(async (context, next) =>
        {
            var services = context.HttpContext.RequestServices;
            try
            {
                return await next(context);
            }
            catch (CinemaRuleException ex)
            {
                return Results.Problem(statusCode: ex.Status, title: ex.Code, detail: ex.Message, extensions: new Dictionary<string, object?> { { "code", ex.Code }, { "hiddenItemIds", ex.Code == "FOOD_HIDDEN" ? ex.Affected : null } });
            }
        });
        group.MapGet("/showtimes/{id:long}/seats", async (long id, ClaimsPrincipal user, BookingService booking, CinemaService cinema, CancellationToken ct) => await cinema.Write(async () => Results.Ok(await booking.SeatMap(id, Owner(user), ct)), ct)).RequireAuthorization("Booking");
        group.MapGet("/session", async (ClaimsPrincipal user, BookingService booking, CinemaService cinema, CancellationToken ct) => await cinema.Write(async () => Results.Json(await booking.Current(Owner(user), ct) ?? System.Text.Json.JsonSerializer.SerializeToElement<object?>(null)), ct)).RequireAuthorization("Booking");
        group.MapPost("/sessions", async (BookingSelection input, ClaimsPrincipal user, BookingService booking, CinemaService cinema, CancellationToken ct) => await cinema.Write(async () => Results.Ok(await booking.Select(input, Owner(user), null, null, ct)), ct)).RequireAuthorization("Booking");
        group.MapPut("/sessions/{id:guid}", async (Guid id, BookingSelection input, HttpRequest req, ClaimsPrincipal user, BookingService booking, CinemaService cinema, CancellationToken ct) => await cinema.Write(async () => Results.Ok(await booking.Select(input, Owner(user), id, Revision(req), ct)), ct)).RequireAuthorization("Booking");
        group.MapDelete("/sessions/{id:guid}", async (Guid id, ClaimsPrincipal user, BookingService booking, CinemaService cinema, CancellationToken ct) => await cinema.Write(async () =>
        {
            await booking.ReleaseOwned(id, Owner(user), ct);
            return Results.NoContent();
        }, ct)).RequireAuthorization("Booking");
        group.MapGet("/sessions/{id:guid}/quote", async (Guid id, ClaimsPrincipal user, BookingService booking, CinemaService cinema, CancellationToken ct) => await cinema.Write(async () => Results.Ok(await booking.Quote(id, Owner(user), ct)), ct)).RequireAuthorization("Booking");
        group.MapPost("/sessions/{id:guid}/payments", async (Guid id, BookingPayment input, ClaimsPrincipal user, BookingService booking, CinemaService cinema, CancellationToken ct) => await cinema.Write(async () =>
        {
            var(sale, replay) = await booking.Pay(id, Owner(user), input, ct);
            return replay ? Results.Ok(sale) : Results.Json(sale, statusCode: 201);
        }, ct)).RequireAuthorization("Booking");
        group.MapPut("/sessions/{id:guid}/cart", async (Guid id, BookingCartWrite input, HttpRequest req, ClaimsPrincipal user, BookingService booking, CinemaService cinema, CancellationToken ct) => await cinema.Write(async () => Results.Ok(await booking.SetCart(id, Owner(user), input, Revision(req), ct)), ct)).RequireAuthorization("Booking");
        group.MapGet("/sales", async (HttpRequest req, ClaimsPrincipal user, BookingService booking, CinemaService cinema, CancellationToken ct) => await cinema.Write(async () => Results.Ok(await booking.History(Owner(user), EmployeeAuthorization.HasPermission(req.HttpContext, "sales.view"), ParsePage(req, "page", 1), ParsePage(req, "pageSize", 20), ct)), ct)).RequireAuthorization("SaleRead");
        group.MapGet("/sales/{id:guid}/print", async (Guid id, ClaimsPrincipal user, BookingService booking, CinemaService cinema, CancellationToken ct) => {
            return await cinema.Write(async () => { var sale = await booking.ReadSale(id, Owner(user), true, ct); return sale == null ? Results.NotFound() : Results.Ok(sale); }, ct);
        }).RequireAuthorization("sales.print");
        group.MapGet("/sales/{id:guid}", async (Guid id, ClaimsPrincipal user, HttpContext context, BookingService booking, CinemaService cinema, CancellationToken ct) => await cinema.Write(async () =>
        {
            var sale = await booking.ReadSale(id, Owner(user), EmployeeAuthorization.HasPermission(context, "sales.view"), ct);
            return sale == null ? Results.NotFound() : Results.Ok(sale);
        }, ct)).RequireAuthorization("SaleRead");
        app.MapHub<SeatHub>("/hubs/seats", options => options.CloseOnAuthenticationExpiration = true).RequireAuthorization("Booking");
        return app;
    }

    private static int ParsePage(HttpRequest req, string key, int fallback) => req.Query.ContainsKey(key) ? int.TryParse(req.Query[key], out var value) ? value : 0 : fallback;
    private static string Owner(ClaimsPrincipal user) => user.FindFirstValue("sub") ?? throw new InvalidOperationException("Authenticated subject missing.");
    private static long? Revision(HttpRequest req) => long.TryParse(req.Headers.IfMatch.ToString().Trim().Trim('"'), out var rev) ? rev : null;
}
