using Npgsql;

namespace Neg.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class PostgreSqlTenantSettingLifecycleTests
{
    [Fact]
    public async Task Tenant_setting_is_transaction_local_and_does_not_leak_when_a_connection_is_reused()
    {
        await ProvisionRuntimeRoleAsync();

        var connectionString = Environment.GetEnvironmentVariable("NEG_RLS_TEST_DATABASE");
        Assert.False(string.IsNullOrWhiteSpace(connectionString),
            "NEG_RLS_TEST_DATABASE must point to the dedicated non-superuser, non-BYPASSRLS runtime role.");

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();

        Assert.Equal("<unset>", await ReadTenantSettingAsync(connection));

        var firstTenant = Guid.NewGuid();
        await using (var firstTransaction = await connection.BeginTransactionAsync())
        {
            await SetTenantAsync(connection, firstTransaction, firstTenant);
            Assert.Equal(firstTenant.ToString("D"),
                await ReadTenantSettingAsync(connection, firstTransaction));
            await firstTransaction.CommitAsync();
        }

        Assert.Equal("<unset>", await ReadTenantSettingAsync(connection));

        var secondTenant = Guid.NewGuid();
        await using (var secondTransaction = await connection.BeginTransactionAsync())
        {
            await SetTenantAsync(connection, secondTransaction, secondTenant);
            Assert.Equal(secondTenant.ToString("D"),
                await ReadTenantSettingAsync(connection, secondTransaction));
            await secondTransaction.RollbackAsync();
        }

        Assert.Equal("<unset>", await ReadTenantSettingAsync(connection));
    }

    private static async Task ProvisionRuntimeRoleAsync()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("NEG_TEST_DATABASE");
        Assert.False(string.IsNullOrWhiteSpace(adminConnectionString),
            "NEG_TEST_DATABASE must provide the isolated PostgreSQL test administrator connection.");

        await using var connection = new NpgsqlConnection(adminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            DO $neg$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'neg_runtime') THEN
                    CREATE ROLE neg_runtime LOGIN PASSWORD 'neg_runtime_test'
                        NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOBYPASSRLS;
                ELSE
                    ALTER ROLE neg_runtime WITH LOGIN PASSWORD 'neg_runtime_test'
                        NOSUPERUSER NOBYPASSRLS;
                END IF;
                EXECUTE format('GRANT CONNECT ON DATABASE %I TO neg_runtime', current_database());
            END
            $neg$;
            """, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task SetTenantAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid tenantId)
    {
        await using var command = new NpgsqlCommand(
            "SELECT set_config('neg.tenant_id', @tenant, true)", connection, transaction);
        command.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
        await command.ExecuteScalarAsync();
    }

    private static async Task<string> ReadTenantSettingAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction? transaction = null)
    {
        await using var command = new NpgsqlCommand(
            "SELECT COALESCE(NULLIF(current_setting('neg.tenant_id', true), ''), '<unset>')",
            connection,
            transaction);
        return (string)(await command.ExecuteScalarAsync())!;
    }
}
