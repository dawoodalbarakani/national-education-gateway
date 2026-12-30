using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Neg.Api.Identity;
using Neg.Api.Persistence;
using Neg.Api.Registry;

namespace Neg.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class NationalRegistryAuditExplorerAuthorizationTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;

    public NationalRegistryAuditExplorerAuthorizationTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Registry_audit_explorer_rejects_anonymous_requests()
    {
        using var client = CreateClient();
        var response = await client.GetAsync("/api/v1/admin/audit/registry");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Registry_audit_explorer_rejects_authenticated_non_administrators()
    {
        const string password = "Correct-Horse-Battery-42!";
        var username = $"registry-audit-explorer-{Guid.NewGuid():N}";
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();
            var user = new NegUser { Id = Guid.NewGuid(), UserName = username, Email = null };
            Assert.True((await users.CreateAsync(user, password)).Succeeded);
        }

        using var client = CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);

        var response = await client.GetAsync("/api/v1/admin/audit/registry");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("PlatformAdministrator")]
    [InlineData("CountryAdministrator")]
    public async Task Enabled_national_administrator_can_read_audit_explorer(string roleName)
    {
        using var client = CreateClient();
        var username = await CreatePrivilegedUserAsync(roleName);
        const string password = "Correct-Horse-Battery-42!";

        await EnrollAuthenticatorAsync(client, username, password);

        var response = await client.GetAsync("/api/v1/admin/audit/registry?limit=1");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Audit_explorer_rejects_invalid_pagination_and_filters()
    {
        using var client = CreateClient();
        var username = await CreatePrivilegedUserAsync("PlatformAdministrator");
        const string password = "Correct-Horse-Battery-42!";

        await EnrollAuthenticatorAsync(client, username, password);

        var invalidLimit = await client.GetAsync("/api/v1/admin/audit/registry?limit=101");
        var invalidCursor = await client.GetAsync("/api/v1/admin/audit/registry?cursor=not-a-valid-cursor");
        var invalidRecordType = await client.GetAsync("/api/v1/admin/audit/registry?recordType=Unknown");
        var invalidDateRange = await client.GetAsync(
            "/api/v1/admin/audit/registry?from=2026-12-30T12:00:00Z&to=2026-12-29T12:00:00Z");

        Assert.Equal(HttpStatusCode.BadRequest, invalidLimit.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalidCursor.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalidRecordType.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalidDateRange.StatusCode);
    }

    [Fact]
    public async Task Audit_explorer_cursor_pages_are_stable_without_duplicates_or_gaps()
    {
        var action = "P" + Guid.NewGuid().ToString("N")[..31];
        var occurredAt = DateTimeOffset.UtcNow.AddMinutes(-5);
        var seededIds = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
            database.RegistryAuditEvents.AddRange(seededIds.Select(id => new RegistryAuditEvent
            {
                Id = id,
                RecordType = "EducationalInstitution",
                RecordId = Guid.NewGuid().ToString("D"),
                Action = action,
                ActorUserId = Guid.NewGuid(),
                ReasonCode = "pagination-test",
                OccurredAt = occurredAt
            }));
            await database.SaveChangesAsync();
        }

        using var client = CreateClient();
        var username = await CreatePrivilegedUserAsync("PlatformAdministrator");
        const string password = "Correct-Horse-Battery-42!";
        await EnrollAuthenticatorAsync(client, username, password);

        var firstResponse = await client.GetAsync(
            $"/api/v1/admin/audit/registry?action={Uri.EscapeDataString(action)}&limit=2");
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        using var firstJson = JsonDocument.Parse(await firstResponse.Content.ReadAsStringAsync());
        var firstRoot = firstJson.RootElement;
        Assert.Equal(2, firstRoot.GetProperty("count").GetInt32());
        Assert.True(firstRoot.GetProperty("hasMore").GetBoolean());
        var cursor = firstRoot.GetProperty("nextCursor").GetString();
        Assert.False(string.IsNullOrWhiteSpace(cursor));
        var firstPageIds = firstRoot.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("id").GetGuid())
            .ToArray();

        var secondResponse = await client.GetAsync(
            $"/api/v1/admin/audit/registry?action={Uri.EscapeDataString(action)}&limit=2&cursor={Uri.EscapeDataString(cursor!)}");
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        using var secondJson = JsonDocument.Parse(await secondResponse.Content.ReadAsStringAsync());
        var secondRoot = secondJson.RootElement;
        Assert.Equal(1, secondRoot.GetProperty("count").GetInt32());
        Assert.False(secondRoot.GetProperty("hasMore").GetBoolean());
        Assert.Equal(JsonValueKind.Null, secondRoot.GetProperty("nextCursor").ValueKind);
        var secondPageIds = secondRoot.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("id").GetGuid())
            .ToArray();

        var allPageIds = firstPageIds.Concat(secondPageIds).ToArray();
        Assert.Equal(3, allPageIds.Length);
        Assert.Equal(3, allPageIds.Distinct().Count());
        Assert.Equal(seededIds.OrderBy(id => id), allPageIds.OrderBy(id => id));
        Assert.Empty(firstPageIds.Intersect(secondPageIds));
    }

    private HttpClient CreateClient() =>
        _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });

    private async Task<string> CreatePrivilegedUserAsync(string roleName)
    {
        const string password = "Correct-Horse-Battery-42!";
        var username = $"registry-audit-admin-{Guid.NewGuid():N}";
        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        if (!await roles.RoleExistsAsync(roleName))
            Assert.True((await roles.CreateAsync(new IdentityRole<Guid>(roleName))).Succeeded);

        var user = new NegUser { Id = Guid.NewGuid(), UserName = username, Email = null };
        Assert.True((await users.CreateAsync(user, password)).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, roleName)).Succeeded);
        return username;
    }

    private async Task EnrollAuthenticatorAsync(HttpClient client, string username, string password)
    {
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.Accepted, login.StatusCode);

        var setup = await client.PostAsync("/api/v1/auth/2fa/authenticator-key", null);
        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);

        var enrollmentCode = await GenerateAuthenticatorCodeAsync(username);
        var enable = await client.PostAsJsonAsync("/api/v1/auth/2fa/enable", new { code = enrollmentCode });
        Assert.Equal(HttpStatusCode.OK, enable.StatusCode);

        var secondLogin = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.Accepted, secondLogin.StatusCode);
        var challengeCode = await GenerateAuthenticatorCodeAsync(username);
        var challenge = await client.PostAsJsonAsync("/api/v1/auth/login/2fa", new { code = challengeCode });
        Assert.Equal(HttpStatusCode.NoContent, challenge.StatusCode);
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

        var counter = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        Span<byte> counterBytes = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counterBytes, counter);
        using var hmac = new HMACSHA1(bytes.ToArray());
        var hash = hmac.ComputeHash(counterBytes.ToArray());
        var offset = hash[^1] & 0x0f;
        var binary = ((hash[offset] & 0x7f) << 24)
            | ((hash[offset + 1] & 0xff) << 16)
            | ((hash[offset + 2] & 0xff) << 8)
            | (hash[offset + 3] & 0xff);
        return (binary % 1_000_000).ToString("D6");
    }
}
