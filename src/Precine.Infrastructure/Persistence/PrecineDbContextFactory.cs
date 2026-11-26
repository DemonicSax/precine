using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Precine.Infrastructure.Persistence;

/// <summary>Migration tooling only. Real database updates require an explicit connection string.</summary>
public sealed class PrecineDbContextFactory : IDesignTimeDbContextFactory<PrecineDbContext>
{
    public PrecineDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("PRECINE_DATABASE_CONNECTION")
            ?? "Server=localhost;Database=precine;User=precine;Password=design-time-placeholder;";
        return new PrecineDbContext(new DbContextOptionsBuilder<PrecineDbContext>().UseMySQL(connection).Options);
    }
}
