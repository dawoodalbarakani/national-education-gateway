using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Neg.Api.Persistence;

namespace Neg.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class PersistenceTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;

    public PersistenceTests(NegApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Database_uses_the_postgresql_provider()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<NegDbContext>();

        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", dbContext.Database.ProviderName);
        Assert.True(await dbContext.Database.CanConnectAsync());
    }

    [Fact]
    public async Task Database_migrations_apply_and_are_recorded()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<NegDbContext>();

        await dbContext.Database.MigrateAsync();

        var pendingMigrations = await dbContext.Database.GetPendingMigrationsAsync();
        var appliedMigrations = await dbContext.Database.GetAppliedMigrationsAsync();

        Assert.Empty(pendingMigrations);
        Assert.Contains("20261229000000_InitialPersistence", appliedMigrations);
        Assert.Contains("20261229010000_AddIdentity", appliedMigrations);
    }
}
