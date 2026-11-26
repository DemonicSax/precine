using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Precine.Core.Entities;
using Precine.Infrastructure.Persistence;

namespace Precine.Infrastructure.Seeding;

/// <summary>Explicit demo initialization. Run after migrations; never resets existing credentials or stock.</summary>
public sealed class DemoDataSeeder(PrecineDbContext db, IPasswordHasher<EmployeeAccount> passwordHasher)
{
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        foreach (var code in new[] { "2D", "3D", "IMAX" })
            if (!await db.ScreeningFormats.AnyAsync(x => x.Code == code, cancellationToken))
                db.ScreeningFormats.Add(new ScreeningFormat { Code = code });
        foreach (var code in new[] { "P", "K", "T13", "T16", "T18" })
            if (!await db.AgeRatings.AnyAsync(x => x.Code == code, cancellationToken))
                db.AgeRatings.Add(new AgeRating { Code = code, AllowsChild = code is "P" or "K" });
        foreach (var (code, factor) in new[] { ("Adult", 1m), ("Child", .7m), ("Senior", .8m), ("Student", .8m) })
            if (!await db.CustomerTypes.AnyAsync(x => x.Code == code, cancellationToken))
                db.CustomerTypes.Add(new CustomerType { Code = code, Factor = factor });
        if (!await db.GlassStocks.AnyAsync(x => x.Id == 1, cancellationToken))
            db.GlassStocks.Add(new GlassStock { ReadyCount = 250 });
        if (!await db.EmployeeAccounts.AnyAsync(x => x.UsernameNormalized == "ADMIN", cancellationToken))
        {
            var admin = new EmployeeAccount { Username = "admin", UsernameNormalized = "ADMIN", RoleId = Core.Security.PermissionCatalog.AdminRoleId, MustChangePassword = true };
            admin.PasswordHash = passwordHasher.HashPassword(admin, "Admin@123");
            db.EmployeeAccounts.Add(admin);
        }
        await db.SaveChangesAsync(cancellationToken);

        // Only initialize the five demo rooms once. Existing rooms and their configurations are preserved.
        if (!await db.Rooms.AnyAsync(cancellationToken))
        {
            for (var number = 1; number <= 5; number++)
            {
                var room = new Room { Name = $"Phòng {number}" };
                db.Rooms.Add(room);
                await db.SaveChangesAsync(cancellationToken);
                for (var row = 0; row < 10; row++)
                for (var seat = 1; seat <= 10; seat++)
                    db.Seats.Add(new Seat
                    {
                        RoomId = room.Id, RowLetter = ((char)('A' + row)).ToString(), SeatNumber = seat,
                        Code = $"{(char)('A' + row)}{seat:00}", Tier = row < 3 ? "Regular" : "VIP"
                    });
                foreach (var format in number == 1 ? new[] { "2D", "3D", "IMAX" } : number == 2 ? new[] { "2D", "3D" } : new[] { "2D" })
                    db.RoomFormats.Add(new RoomFormat { RoomId = room.Id, FormatCode = format });
            }
            await db.SaveChangesAsync(cancellationToken);
        }
        // Explicit demo seed only; never restores hidden/deleted items or overwrites prices.
        if (!await db.FoodCategories.AnyAsync(cancellationToken) && !await db.FoodItems.AnyAsync(cancellationToken))
        {
            var category = new FoodCategory { Name = "F&B demo" };
            db.FoodCategories.Add(category);
            await db.SaveChangesAsync(cancellationToken);
            foreach (var (name, price, description) in new[] { ("Bắp rang demo", 45000m, "Một phần bắp rang — dữ liệu demo"), ("Nước ngọt demo", 30000m, "Một ly nước ngọt — dữ liệu demo"), ("Combo demo", 65000m, "Bắp và nước — dữ liệu demo") })
                db.FoodItems.Add(new FoodItem { CategoryId = category.Id, Name = name, Price = price, Description = description });
            await db.SaveChangesAsync(cancellationToken);
        }
        await CatalogDemoSeeder.SeedAsync(db, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}

