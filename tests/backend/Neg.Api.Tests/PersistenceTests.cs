using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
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
    public async Task Model_snapshot_matches_the_runtime_model()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        var migrationsAssembly = dbContext.GetService<IMigrationsAssembly>();
        var modelDiffer = dbContext.GetService<IMigrationsModelDiffer>();
        var runtimeModel = dbContext.GetService<IDesignTimeModel>().Model;
        var snapshotModel = migrationsAssembly.ModelSnapshot!.Model;
        var initializedSnapshot = dbContext.GetService<IModelRuntimeInitializer>()
            .Initialize(snapshotModel, designTime: true);

        var differences = modelDiffer.GetDifferences(
            initializedSnapshot.GetRelationalModel(),
            runtimeModel.GetRelationalModel());

        var details = string.Join(
            Environment.NewLine,
            differences.Select(operation =>
                $"{operation.GetType().Name}: {JsonSerializer.Serialize(operation, operation.GetType())}"));

        Assert.True(differences.Count == 0, details);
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
