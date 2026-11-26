using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Precine.Core.Entities;
using Precine.Infrastructure.Catalog;
using Precine.Infrastructure.Persistence;

namespace Precine.Api.Endpoints;
public static partial class CinemaEndpoints
{
    private static void MapPrices(RouteGroupBuilder g)
    {
        g.MapGet("/pricing/versions", async (PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () => Results.Ok(await db.PricingVersions.OrderBy(x => x.EffectiveAtUtc).ToListAsync(ct)), ct)).RequireAuthorization("pricing.view");
        g.MapPost("/pricing/versions", CreatePricing).RequireAuthorization("pricing.create");
        g.MapPut("/pricing/versions/{id:long}", UpdatePricing).RequireAuthorization("pricing.edit");
        g.MapDelete("/pricing/versions/{id:long}", DeletePricing).RequireAuthorization("pricing.delete");
        g.MapGet("/movies/{id:long}/base-prices", async (long id, PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () => Results.Ok(await db.MovieBasePriceVersions.Where(x => x.MovieId == id).OrderBy(x => x.EffectiveAtUtc).ToListAsync(ct)), ct)).RequireAuthorization("pricing.view");
        g.MapPost("/movies/{id:long}/base-prices", CreateBasePrice).RequireAuthorization("pricing.create");
        g.MapPut("/movies/{id:long}/base-prices/{versionId:long}", UpdateBasePrice).RequireAuthorization("pricing.edit");
        g.MapDelete("/movies/{id:long}/base-prices/{versionId:long}", DeleteBasePrice).RequireAuthorization("pricing.delete");
    }

    private static void Price(decimal price)
    {
        if (price < 0 || price > 100000000 || decimal.Round(price, 2) != price)
            Fail(400, "VALIDATION_ERROR", "Money must be 0–100,000,000 VND with at most two decimal places.");
    }

    private static void ValidatePricing(PricingWrite r)
    {
        foreach (var n in new[]
        {
            r.RegularSurcharge,
            r.VipSurcharge,
            r.TwoDSurcharge,
            r.ThreeDSurcharge,
            r.ImaxSurcharge,
            r.WeekdaySurcharge,
            r.WeekendSurcharge
        }

        )
            Price(n);
        foreach (var n in new[]
        {
            r.AdultFactor,
            r.ChildFactor,
            r.SeniorFactor,
            r.StudentFactor
        }

        )
            if (n <= 0 || n > 100 || decimal.Round(n, 4) != n)
                Fail(400, "VALIDATION_ERROR", "Factors must be positive, <=100, at most four decimal places.");
    }

    private static void ApplyPrice(PricingVersion e, PricingWrite r)
    {
        e.RegularSurcharge = r.RegularSurcharge;
        e.VipSurcharge = r.VipSurcharge;
        e.TwoDSurcharge = r.TwoDSurcharge;
        e.ThreeDSurcharge = r.ThreeDSurcharge;
        e.ImaxSurcharge = r.ImaxSurcharge;
        e.WeekdaySurcharge = r.WeekdaySurcharge;
        e.WeekendSurcharge = r.WeekendSurcharge;
        e.AdultFactor = r.AdultFactor;
        e.ChildFactor = r.ChildFactor;
        e.SeniorFactor = r.SeniorFactor;
        e.StudentFactor = r.StudentFactor;
        e.EffectiveAtUtc = r.EffectiveAtUtc;
    }

    private static void EditablePrice(DateTime effective, DateTime? locked, DateTime now)
    {
        if (effective <= now || locked != null)
            Fail(409, "PRICE_VERSION_LOCKED", "Effective or previously used versions cannot be edited or deleted.");
    }

    private static async Task<IResult> CreatePricing(PricingWrite r, ClaimsPrincipal user, PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () =>
    {
        ValidatePricing(r);
        bool initial = !await db.PricingVersions.AnyAsync(ct);
        if (!initial)
        {
            CinemaService.ValidateVersion(r.EffectiveAtUtc, svc.Now);
            if (await db.PricingVersions.AnyAsync(x => x.EffectiveAtUtc > svc.Now, ct))
                Fail(409, "PENDING_PRICE_EXISTS", "Only one pending global version is allowed.");
        }

        var e = new PricingVersion
        {
            CreatedAtUtc = svc.Now,
            ChangedByEmployeeId = Employee(user)
        };
        ApplyPrice(e, r);
        if (initial)
            e.EffectiveAtUtc = svc.Now;
        db.PricingVersions.Add(e);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/pricing/versions/{e.Id}", e);
    }, ct);
    private static async Task<IResult> UpdatePricing(long id, PricingWrite r, HttpRequest req, ClaimsPrincipal user, PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () =>
    {
        var e = await db.PricingVersions.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (e == null)
            return Results.NotFound();
        Revision(req, e.Revision);
        EditablePrice(e.EffectiveAtUtc, e.LockedAtUtc, svc.Now);
        ValidatePricing(r);
        CinemaService.ValidateVersion(r.EffectiveAtUtc, svc.Now);
        if (await db.PricingVersions.AnyAsync(x => x.Id != id && x.EffectiveAtUtc > svc.Now, ct))
            Fail(409, "PENDING_PRICE_EXISTS", "Pending price exists.");
        ApplyPrice(e, r);
        e.CreatedAtUtc = svc.Now;
        e.ChangedByEmployeeId = Employee(user);
        e.Revision++;
        return Results.Ok(e);
    }, ct);
    private static async Task<IResult> DeletePricing(long id, HttpRequest req, PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () =>
    {
        var e = await db.PricingVersions.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (e == null)
            return Results.NotFound();
        Revision(req, e.Revision);
        EditablePrice(e.EffectiveAtUtc, e.LockedAtUtc, svc.Now);
        db.PricingVersions.Remove(e);
        return Results.NoContent();
    }, ct);
    private static async Task<IResult> CreateBasePrice(long id, BasePriceWrite r, ClaimsPrincipal user, PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () =>
    {
        if (!await db.Movies.AnyAsync(x => x.Id == id && !x.IsDeleted, ct))
            return Results.NotFound();
        Price(r.Price);
        CinemaService.ValidateVersion(r.EffectiveAtUtc, svc.Now);
        if (await db.MovieBasePriceVersions.AnyAsync(x => x.MovieId == id && x.EffectiveAtUtc > svc.Now, ct))
            Fail(409, "PENDING_PRICE_EXISTS", "Only one pending base-price version per movie is allowed.");
        var e = new MovieBasePriceVersion
        {
            MovieId = id,
            Price = r.Price,
            EffectiveAtUtc = r.EffectiveAtUtc,
            CreatedAtUtc = svc.Now,
            ChangedByEmployeeId = Employee(user)
        };
        db.MovieBasePriceVersions.Add(e);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/movies/{id}/base-prices/{e.Id}", e);
    }, ct);
    private static async Task<IResult> UpdateBasePrice(long id, long versionId, BasePriceWrite r, HttpRequest req, ClaimsPrincipal user, PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () =>
    {
        var e = await db.MovieBasePriceVersions.SingleOrDefaultAsync(x => x.Id == versionId && x.MovieId == id, ct);
        if (e == null)
            return Results.NotFound();
        Revision(req, e.Revision);
        EditablePrice(e.EffectiveAtUtc, e.LockedAtUtc, svc.Now);
        Price(r.Price);
        CinemaService.ValidateVersion(r.EffectiveAtUtc, svc.Now);
        if (await db.MovieBasePriceVersions.AnyAsync(x => x.MovieId == id && x.Id != versionId && x.EffectiveAtUtc > svc.Now, ct))
            Fail(409, "PENDING_PRICE_EXISTS", "Pending price exists.");
        e.Price = r.Price;
        e.EffectiveAtUtc = r.EffectiveAtUtc;
        e.CreatedAtUtc = svc.Now;
        e.ChangedByEmployeeId = Employee(user);
        e.Revision++;
        return Results.Ok(e);
    }, ct);
    private static async Task<IResult> DeleteBasePrice(long id, long versionId, HttpRequest req, PrecineDbContext db, CinemaService svc, CancellationToken ct) => await svc.Write(async () =>
    {
        var e = await db.MovieBasePriceVersions.SingleOrDefaultAsync(x => x.Id == versionId && x.MovieId == id, ct);
        if (e == null)
            return Results.NotFound();
        Revision(req, e.Revision);
        EditablePrice(e.EffectiveAtUtc, e.LockedAtUtc, svc.Now);
        db.MovieBasePriceVersions.Remove(e);
        return Results.NoContent();
    }, ct);
}
