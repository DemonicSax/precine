using Microsoft.EntityFrameworkCore;
using Precine.Api.Auth;
using Precine.Api.Endpoints;
using Precine.Infrastructure.Persistence;
using Precine.Infrastructure.Seeding;
using Precine.Configuration;
using MySql.Data.MySqlClient;

var builder = WebApplication.CreateBuilder(args);
string connection;
try
{
    var configurationDirectory = File.Exists(Path.Combine(builder.Environment.ContentRootPath, "appsettings.json"))
        ? builder.Environment.ContentRootPath : AppContext.BaseDirectory;
    LocalConfiguration.Load(builder.Configuration, configurationDirectory, builder.Environment.EnvironmentName, LocalConfiguration.LegacySettingsPath);
    connection = LocalConfiguration.ConnectionString(builder.Configuration);
    if (args.Contains("--check-connection", StringComparer.Ordinal))
    {
        await using var db = new MySqlConnection(connection);
        await db.OpenAsync();
        await using var query = new MySqlCommand("SELECT 1", db);
        await query.ExecuteScalarAsync();
        Console.WriteLine("API configuration/MySQL connection PASS (read-only; application workers were not started).");
        return;
    }
}
catch (MySqlException e) { Console.Error.WriteLine(LocalConfiguration.MySqlFailure(e.Number)); Environment.ExitCode = 1; return; }
catch (InvalidOperationException e) { Console.Error.WriteLine(e.Message); Environment.ExitCode = 1; return; }
builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();
builder.Services.AddDbContext<PrecineDbContext>(options => options.UseMySQL(connection));
builder.Services.AddScoped<DemoDataSeeder>();
builder.Services.AddScoped<Precine.Infrastructure.Catalog.CinemaService>();
builder.Services.AddScoped<Precine.Infrastructure.Glasses.GlassService>();
builder.Services.AddScoped<Precine.Infrastructure.Reports.RevenueReportService>();
builder.Services.AddScoped<Precine.Infrastructure.Booking.BookingChanges>();
builder.Services.AddScoped<Precine.Infrastructure.Booking.BookingService>();
builder.Services.AddSignalR();
builder.Services.AddHostedService<Precine.Api.Booking.SeatExpiryWorker>();
builder.Services.AddPrecineAuthentication(builder.Configuration);
var app = builder.Build();
app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.Use(async (context, next) =>
{
    try
    {
        await next(context);
    }
    finally
    {
        var changes = context.RequestServices.GetRequiredService<Precine.Infrastructure.Booking.BookingChanges>();
        var hub = context.RequestServices.GetRequiredService<Microsoft.AspNetCore.SignalR.IHubContext<Precine.Api.Booking.SeatHub>>();
        var clock = context.RequestServices.GetRequiredService<TimeProvider>();
        foreach (var id in changes.ShowtimeIds)
        {
            try { await hub.Clients.Group(Precine.Api.Booking.SeatHub.Group(id)).SendCoreAsync("SeatsChanged", [new { showtimeId = id, serverNowUtc = clock.GetUtcNow().UtcDateTime }], CancellationToken.None); }
            catch (Exception ex) { app.Logger.LogWarning("Seat notification failed ({ExceptionType}); clients must refresh authoritative state.", ex.GetType().Name); }
        }
        changes.ShowtimeIds.Clear();
    }
});
app.MapHealthChecks("/health/live");
app.MapPrecineIdentityEndpoints();
app.MapCinemaEndpoints();
app.MapBookingEndpoints();
app.UseStaticFiles();
// Published demo serves the built SPA; reserved server paths must retain their 404 contract.
foreach (var prefix in new[] { "/api", "/hubs", "/health" })
    app.MapFallback(prefix + "/{**path}", () => Results.NotFound());
app.MapFallbackToFile("index.html");
var importPath = args.FirstOrDefault(x => x.StartsWith("--import-catalog=", StringComparison.Ordinal))?[17..];
var businessDemoPath = args.FirstOrDefault(x => x.StartsWith("--seed-business-demo=", StringComparison.Ordinal))?[21..];
if (businessDemoPath != null && (!app.Configuration.GetValue<bool>("DemoMode") || importPath == null))
    throw new InvalidOperationException("Business demo requires DemoMode and an attributed --import-catalog manifest.");
if (args.Contains("--migrate", StringComparer.Ordinal) || args.Contains("--seed-demo", StringComparer.Ordinal) || importPath != null || businessDemoPath != null)
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<PrecineDbContext>();
    if (businessDemoPath != null && db.Database.GetDbConnection().Database != "precine_demo")
        throw new InvalidOperationException("Business demo is limited to precine_demo.");
    if (args.Contains("--migrate", StringComparer.Ordinal))
        await db.Database.MigrateAsync();
    if (args.Contains("--seed-demo", StringComparer.Ordinal))
    {
        if (!app.Configuration.GetValue<bool>("DemoMode"))
            throw new InvalidOperationException("DemoMode must be enabled explicitly before seeding demo credentials.");
        await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedAsync();
    }

    if (importPath != null)
    {
        if (!app.Configuration.GetValue<bool>("DemoMode") || db.Database.GetDbConnection().Database != "precine_demo")
            throw new InvalidOperationException("Catalog import requires DemoMode and the precine_demo database.");
        await Precine.Api.Demo.CatalogImporter.ImportAsync(importPath, db, scope.ServiceProvider.GetRequiredService<Precine.Infrastructure.Catalog.CinemaService>(), app.Environment);
    }

    if (businessDemoPath != null)
        await Precine.Api.Demo.BusinessDemoImporter.ImportAsync(businessDemoPath, importPath!, db,
            scope.ServiceProvider.GetRequiredService<Precine.Infrastructure.Catalog.CinemaService>(), app.Environment);

    return;
}

await using (var scope = app.Services.CreateAsyncScope())
    await IdentityEndpoints.RemoveObsoletePermissions(scope.ServiceProvider.GetRequiredService<PrecineDbContext>(), CancellationToken.None);
app.Run();
public partial class Program;
