using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Neg.Api.Persistence;

public sealed class NegDbContextFactory : IDesignTimeDbContextFactory<NegDbContext>
{
    public NegDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__NegDatabase")
            ?? Environment.GetEnvironmentVariable("NEG_DATABASE");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Set ConnectionStrings__NegDatabase or NEG_DATABASE before running EF Core design-time commands.");
        }

        var options = new DbContextOptionsBuilder<NegDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new NegDbContext(options);
    }
}
