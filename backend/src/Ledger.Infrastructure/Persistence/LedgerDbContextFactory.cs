using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Ledger.Infrastructure.Persistence;

/// <summary>
/// Design-time factory used by the EF Core tools (e.g. generating or
/// applying migrations). Set the <c>LEDGER_CONNECTION_STRING</c> environment
/// variable to target a specific database (e.g. the Docker Compose
/// PostgreSQL published on localhost:5432); otherwise a harmless design-time
/// placeholder is used, which is sufficient for generating migrations.
/// Runtime registration lives in DependencyInjection.
/// </summary>
public sealed class LedgerDbContextFactory : IDesignTimeDbContextFactory<LedgerDbContext>
{
    public LedgerDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("LEDGER_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            // No credentials: migration *generation* never connects.
            // Applying migrations requires LEDGER_CONNECTION_STRING.
            connectionString =
                "Host=localhost;Port=5432;Database=student_fee_ledger_design";
        }

        var optionsBuilder = new DbContextOptionsBuilder<LedgerDbContext>();
        optionsBuilder.UseNpgsql(connectionString);

        return new LedgerDbContext(optionsBuilder.Options);
    }
}
