using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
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

        static string Describe(object? value) => value switch
        {
            null => "null",
            Type type => type.FullName ?? type.Name,
            ColumnOperation column =>
                $"Column(Name={column.Name}, ClrType={column.ClrType.Name}, StoreType={column.ColumnType}, Nullable={column.IsNullable}, MaxLength={column.MaxLength})",
            string text => text,
            _ when value.GetType().IsPrimitive || value is decimal =>
                Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
            _ => value.GetType().Name
        };

        var details = string.Join(
            Environment.NewLine,
            differences.Select(operation =>
                $"{operation.GetType().Name}: " + string.Join(", ",
                    operation.GetType().GetProperties()
                        .Where(property => property.CanRead && property.GetIndexParameters().Length == 0)
                        .Select(property => $"{property.Name}={Describe(property.GetValue(operation))}"))));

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
        Assert.Contains("20261229020000_AddInstitutionAuthorization", appliedMigrations);
        Assert.Contains("20261229030000_AddMembershipLifecycle", appliedMigrations);
        Assert.Contains("20261229040000_AddCountryMinistryRegistry", appliedMigrations);
        Assert.Contains("20261229050000_AddAdministrativeHierarchy", appliedMigrations);
        Assert.Contains("20261229060000_AddEducationalInstitutionRegistry", appliedMigrations);
        Assert.Contains("20261229070000_AddOrganizationLifecycleManagement", appliedMigrations);
        Assert.Contains("20261229080000_EnableInstitutionRowLevelSecurity", appliedMigrations);
        Assert.Contains("20261229090000_AddDataGovernanceAndSharingPolicies", appliedMigrations);
        Assert.Contains("20261229100000_AddFederationHubAndContracts", appliedMigrations);
        Assert.Contains("20261229110000_AddIntegrationConnectorLifecycle", appliedMigrations);
        Assert.Contains("20261229120000_AddInstitutionImportPipelines", appliedMigrations);
        Assert.Contains("20261229030000_AddMembershipLifecycle", appliedMigrations);
    }
}
