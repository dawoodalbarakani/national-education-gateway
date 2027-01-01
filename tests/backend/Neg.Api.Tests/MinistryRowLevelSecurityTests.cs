using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Neg.Api.Identity;
using Neg.Api.Persistence;
using Neg.Api.Registry;
using Npgsql;

namespace Neg.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class MinistryRowLevelSecurityTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;
    public MinistryRowLevelSecurityTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Ministry_memberships_are_isolated_by_forced_transaction_local_RLS()
    {
        await EnsureDatabaseAsync();
        await ProvisionRuntimeRoleAsync();
        var runtimeConnectionString = Environment.GetEnvironmentVariable("NEG_RLS_TEST_DATABASE");
        Assert.False(string.IsNullOrWhiteSpace(runtimeConnectionString),
            "NEG_RLS_TEST_DATABASE must use a non-superuser, non-BYPASSRLS runtime role.");

        var ministryA = Guid.NewGuid();
        var ministryB = Guid.NewGuid();
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();
        await SeedAsync(ministryA, ministryB, userA, userB);

        await using var connection = new NpgsqlConnection(runtimeConnectionString);
        await connection.OpenAsync();
        await using (var roleCheck = new NpgsqlCommand(
            "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user", connection))
            Assert.False((bool)(await roleCheck.ExecuteScalarAsync())!);

        await using (var policyCheck = new NpgsqlCommand("""
            SELECT c.relrowsecurity AND c.relforcerowsecurity,
                   (SELECT COUNT(*) FROM pg_policies p WHERE p.schemaname = 'public'
                    AND p.tablename = 'MinistryMemberships' AND p.policyname = 'ministry_authority_isolation')
            FROM pg_class c WHERE c.relname = 'MinistryMemberships'
              AND c.relnamespace = 'public'::regnamespace
            """, connection))
        await using (var reader = await policyCheck.ExecuteReaderAsync())
        {
            Assert.True(await reader.ReadAsync());
            Assert.True(reader.GetBoolean(0));
            Assert.Equal(1L, reader.GetInt64(1));
        }

        await using (var noScope = new NpgsqlCommand("SELECT COUNT(*) FROM \"MinistryMemberships\"", connection))
            Assert.Equal(0L, (long)(await noScope.ExecuteScalarAsync())!);

        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await SetMinistryAsync(connection, transaction, ministryA);
            Assert.Equal(1L, await CountMembershipsAsync(connection, transaction, ministryA));
            Assert.Equal(0L, await CountMembershipsAsync(connection, transaction, ministryB));
            await transaction.CommitAsync();
        }

        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await SetMinistryAsync(connection, transaction, ministryB);
            Assert.Equal(1L, await CountMembershipsAsync(connection, transaction, ministryB));
            Assert.Equal(0L, await CountMembershipsAsync(connection, transaction, ministryA));
            await transaction.CommitAsync();
        }

        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await SetMinistryAsync(connection, transaction, ministryA);
            await using var crossAuthorityInsert = new NpgsqlCommand("""
                INSERT INTO "MinistryMemberships"
                    ("Id", "UserId", "MinistryAuthorityId", "Role", "Status", "ValidFrom",
                     "ExpiresAt", "RevokedAt", "CreatedByUserId", "CreatedAt", "UpdatedAt")
                VALUES (@id, @user, @ministry, 1, 1, now(), NULL, NULL, @creator, now(), now())
                """, connection, transaction);
            crossAuthorityInsert.Parameters.AddWithValue("id", Guid.NewGuid());
            crossAuthorityInsert.Parameters.AddWithValue("user", userB);
            crossAuthorityInsert.Parameters.AddWithValue("ministry", ministryB);
            crossAuthorityInsert.Parameters.AddWithValue("creator", userA);
            var exception = await Assert.ThrowsAsync<PostgresException>(() => crossAuthorityInsert.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
            await transaction.RollbackAsync();
        }
    }

    private async Task SeedAsync(Guid ministryA, Guid ministryB, Guid userA, Guid userB)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        const string password = "Correct-Horse-Battery-42!";
        Assert.True((await users.CreateAsync(new NegUser { Id = userA, UserName = $"rls-ministry-a-{Guid.NewGuid():N}" }, password)).Succeeded);
        Assert.True((await users.CreateAsync(new NegUser { Id = userB, UserName = $"rls-ministry-b-{Guid.NewGuid():N}" }, password)).Succeeded);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        database.MinistryAuthorities.AddRange(
            new MinistryAuthority { Id = ministryA, Code = $"A{Guid.NewGuid():N}"[..12].ToUpperInvariant(), Name = "RLS Ministry A", ValidFrom = today },
            new MinistryAuthority { Id = ministryB, Code = $"B{Guid.NewGuid():N}"[..12].ToUpperInvariant(), Name = "RLS Ministry B", ValidFrom = today });
        await database.SaveChangesAsync();
        await using var transaction = await database.Database.BeginTransactionAsync();
        await database.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT set_config('neg.ministry_id', {ministryA.ToString("D")}, true)");
        database.MinistryMemberships.Add(new MinistryMembership
        {
            Id = Guid.NewGuid(), UserId = userA, MinistryAuthorityId = ministryA,
            Role = MinistryPortalRole.MinistryViewer, Status = MinistryMembershipStatus.Active,
            ValidFrom = DateTimeOffset.UtcNow.AddMinutes(-1), CreatedByUserId = userA
        });
        await database.SaveChangesAsync();
        await transaction.CommitAsync();

        await using var secondTransaction = await database.Database.BeginTransactionAsync();
        await database.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT set_config('neg.ministry_id', {ministryB.ToString("D")}, true)");
        database.MinistryMemberships.Add(new MinistryMembership
        {
            Id = Guid.NewGuid(), UserId = userB, MinistryAuthorityId = ministryB,
            Role = MinistryPortalRole.MinistryViewer, Status = MinistryMembershipStatus.Active,
            ValidFrom = DateTimeOffset.UtcNow.AddMinutes(-1), CreatedByUserId = userB
        });
        await database.SaveChangesAsync();
        await secondTransaction.CommitAsync();
    }

    private async Task EnsureDatabaseAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<NegDbContext>().Database.MigrateAsync();
    }

    private async Task ProvisionRuntimeRoleAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        await database.Database.ExecuteSqlRawAsync("""
            DO $neg$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'neg_runtime') THEN
                    CREATE ROLE neg_runtime LOGIN PASSWORD 'neg_runtime_test'
                        NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOBYPASSRLS;
                ELSE
                    ALTER ROLE neg_runtime WITH LOGIN PASSWORD 'neg_runtime_test'
                        NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOBYPASSRLS;
                END IF;
            END
            $neg$;
            GRANT CONNECT ON DATABASE neg_test TO neg_runtime;
            GRANT USAGE ON SCHEMA public TO neg_runtime;
            GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO neg_runtime;
            GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO neg_runtime;
            """);
    }

    private static async Task SetMinistryAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid ministryId)
    {
        await using var command = new NpgsqlCommand(
            "SELECT set_config('neg.ministry_id', @ministry, true)", connection, transaction);
        command.Parameters.AddWithValue("ministry", ministryId.ToString("D"));
        await command.ExecuteScalarAsync();
    }

    private static async Task<long> CountMembershipsAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, Guid ministryId)
    {
        await using var command = new NpgsqlCommand(
            "SELECT COUNT(*) FROM \"MinistryMemberships\" WHERE \"MinistryAuthorityId\" = @ministry",
            connection, transaction);
        command.Parameters.AddWithValue("ministry", ministryId);
        return (long)(await command.ExecuteScalarAsync())!;
    }
}
