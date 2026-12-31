using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Neg.Api.Identity;
using Neg.Api.Persistence;
using Neg.Api.Registry;

namespace Neg.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class ReportingEndpointsTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;

    public ReportingEndpointsTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task National_registry_report_rejects_anonymous_requests()
    {
        await EnsureDatabaseAsync();
        using var client = CreateClient();
        var response = await client.GetAsync("/api/v1/reports/national/registry");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Institution_workforce_report_rejects_anonymous_requests()
    {
        await EnsureDatabaseAsync();
        using var client = CreateClient();
        var response = await client.GetAsync($"/api/v1/institutions/{Guid.NewGuid()}/reports/workforce");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task National_registry_report_returns_aggregates_without_audit_subject_details()
    {
        await EnsureDatabaseAsync();
        const string password = "Correct-Horse-Battery-42!";
        var username = $"report-admin-{Guid.NewGuid():N}";
        var actorId = Guid.NewGuid();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
            var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
            if (!await roles.RoleExistsAsync("CountryAdministrator"))
                Assert.True((await roles.CreateAsync(new IdentityRole<Guid>("CountryAdministrator"))).Succeeded);
            var user = new NegUser { Id = actorId, UserName = username, Email = null };
            Assert.True((await users.CreateAsync(user, password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, "CountryAdministrator")).Succeeded);
            database.RegistryAuditEvents.Add(new RegistryAuditEvent
            {
                Id = Guid.NewGuid(), RecordType = "Institution", RecordId = Guid.NewGuid().ToString("D"),
                Action = "Updated", ActorUserId = actorId, ReasonCode = "private_test_reason",
                Reason = "this private reason must never appear in an aggregate report",
                OccurredAt = DateTimeOffset.UtcNow
            });
            await database.SaveChangesAsync();
        }

        using var client = CreateClient();
        await AuthenticatePrivilegedUserAsync(client, username, password);

        var response = await client.GetAsync("/api/v1/reports/national/registry");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadAsStringAsync();
        Assert.Contains("educationalInstitutions", payload, StringComparison.Ordinal);
        Assert.Contains("byRecordType", payload, StringComparison.Ordinal);
        Assert.DoesNotContain(username, payload, StringComparison.Ordinal);
        Assert.DoesNotContain(actorId.ToString("D"), payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("private_test_reason", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("this private reason", payload, StringComparison.Ordinal);

        var invalidPeriod = await client.GetAsync("/api/v1/reports/national/registry?from=2026-01-01&to=2026-04-15");
        Assert.Equal(HttpStatusCode.BadRequest, invalidPeriod.StatusCode);
    }

    private HttpClient CreateClient() => _factory.CreateClient(
        new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        { HandleCookies = true, BaseAddress = new Uri("https://localhost") });

    private async Task EnsureDatabaseAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<NegDbContext>().Database.MigrateAsync();
    }

    private async Task AuthenticatePrivilegedUserAsync(HttpClient client, string username, string password)
    {
        Assert.Equal(HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password })).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsync("/api/v1/auth/2fa/authenticator-key", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsJsonAsync("/api/v1/auth/2fa/enable", new { code = await GenerateAuthenticatorCodeAsync(username) })).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync("/api/v1/auth/login/2fa", new { code = await GenerateAuthenticatorCodeAsync(username) })).StatusCode);
    }

    private async Task<string> GenerateAuthenticatorCodeAsync(string username)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();
        var user = await users.FindByNameAsync(username);
        Assert.NotNull(user);
        var key = await users.GetAuthenticatorKeyAsync(user);
        Assert.False(string.IsNullOrWhiteSpace(key));
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bytes = new List<byte>();
        var buffer = 0;
        var bits = 0;
        foreach (var character in key!)
        {
            buffer = (buffer << 5) | alphabet.IndexOf(character);
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                bytes.Add((byte)((buffer >> bits) & 0xff));
            }
        }
        Span<byte> counterBytes = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counterBytes, DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
        var hash = HMACSHA1.HashData(bytes.ToArray(), counterBytes);
        var offset = hash[^1] & 0x0f;
        var binary = ((hash[offset] & 0x7f) << 24) | ((hash[offset + 1] & 0xff) << 16)
            | ((hash[offset + 2] & 0xff) << 8) | (hash[offset + 3] & 0xff);
        return (binary % 1_000_000).ToString("D6");
    }
}
