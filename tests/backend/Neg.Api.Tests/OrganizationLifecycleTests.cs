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
public sealed class OrganizationLifecycleTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;

    public OrganizationLifecycleTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Organizations_require_approval_and_support_merge_and_closure_with_audit()
    {
        await EnsureDatabaseAsync();
        var username = await CreateCountryAdministratorAsync();
        using var client = await CreateAuthenticatedClientAsync(username);

        var targetId = await CreateMinistryAsync(client, "Target Ministry");
        var sourceId = await CreateMinistryAsync(client, "Source Ministry");

        await TransitionAsync(client, "ministries", targetId, "submit");
        await TransitionAsync(client, "ministries", targetId, "approve");
        var targetActivated = await TransitionAsync(client, "ministries", targetId, "activate");
        Assert.Equal((int)RegistryStatus.Active, targetActivated.GetProperty("status").GetInt32());

        await TransitionAsync(client, "ministries", sourceId, "submit");
        await TransitionAsync(client, "ministries", sourceId, "approve");
        await TransitionAsync(client, "ministries", sourceId, "activate");
        var merged = await TransitionAsync(client, "ministries", sourceId, "merge", targetId);
        Assert.Equal((int)RegistryStatus.Merged, merged.GetProperty("status").GetInt32());
        Assert.Equal(targetId, merged.GetProperty("mergedIntoId").GetGuid());

        var type = await client.PostAsJsonAsync("/api/v1/registry/institutions/types",
            new { key = $"SCHOOL_{Guid.NewGuid():N}"[..16], name = "School" });
        Assert.Equal(HttpStatusCode.Created, type.StatusCode);
        using var typeJson = System.Text.Json.JsonDocument.Parse(await type.Content.ReadAsStringAsync());
        var typeId = typeJson.RootElement.GetProperty("id").GetGuid();

        var institution = await client.PostAsJsonAsync("/api/v1/registry/institutions",
            new
            {
                code = $"SCH-{Guid.NewGuid():N}"[..16],
                officialName = "Lifecycle Test School",
                displayName = "Lifecycle School",
                institutionTypeId = typeId,
                ministryAuthorityId = targetId,
                administrativeUnitId = (Guid?)null,
                ownershipType = InstitutionOwnershipType.Public,
                ownerName = "Ministry of Education"
            });
        Assert.Equal(HttpStatusCode.Created, institution.StatusCode);
        using var institutionJson = System.Text.Json.JsonDocument.Parse(await institution.Content.ReadAsStringAsync());
        var institutionId = institutionJson.RootElement.GetProperty("id").GetGuid();

        var initialVersion = institutionJson.RootElement.GetProperty("version").GetGuid();
        await TransitionAsync(client, "institutions", institutionId, "submit");
        await TransitionAsync(client, "institutions", institutionId, "approve");
        await TransitionAsync(client, "institutions", institutionId, "activate");
        var closed = await TransitionAsync(client, "institutions", institutionId, "close");
        Assert.Equal((int)RegistryStatus.Closed, closed.GetProperty("status").GetInt32());
        Assert.NotEqual(initialVersion, closed.GetProperty("version").GetGuid());

        var reactivation = await client.PostAsJsonAsync(
            $"/api/v1/registry/lifecycle/institutions/{institutionId}",
            new { action = "activate", reason = "Attempt to reopen a closed institution" });
        Assert.Equal(HttpStatusCode.Conflict, reactivation.StatusCode);

        var ministryAuditResponse = await client.GetAsync($"/api/v1/admin/ministries/{sourceId:D}/audit?limit=100");
        Assert.Equal(HttpStatusCode.OK, ministryAuditResponse.StatusCode);
        using var ministryAudit = System.Text.Json.JsonDocument.Parse(await ministryAuditResponse.Content.ReadAsStringAsync());
        Assert.Contains(ministryAudit.RootElement.GetProperty("items").EnumerateArray(), entry =>
            entry.GetProperty("action").GetString() == "merged"
            && entry.GetProperty("relatedRecordId").GetString() == targetId.ToString("D"));

        var auditResponse = await client.GetAsync(
            $"/api/v1/registry/audit?recordType=MinistryAuthority&recordId={sourceId:D}");
        Assert.Equal(HttpStatusCode.OK, auditResponse.StatusCode);
        using var audit = System.Text.Json.JsonDocument.Parse(await auditResponse.Content.ReadAsStringAsync());
        Assert.Contains(audit.RootElement.EnumerateArray(),
            entry => entry.GetProperty("action").GetString() == "merged"
                && entry.GetProperty("relatedRecordId").GetString() == targetId.ToString("D"));
    }

    [Fact]
    public async Task Lifecycle_rejects_invalid_order_and_merge_targets()
    {
        await EnsureDatabaseAsync();
        var username = await CreateCountryAdministratorAsync();
        using var client = await CreateAuthenticatedClientAsync(username);
        var ministryId = await CreateMinistryAsync(client, "Pending Ministry");

        var approveBeforeSubmit = await client.PostAsJsonAsync(
            $"/api/v1/registry/lifecycle/ministries/{ministryId}",
            new { action = "approve", reason = "Approval before submission" });
        Assert.Equal(HttpStatusCode.Conflict, approveBeforeSubmit.StatusCode);

        var mergeWithoutTarget = await client.PostAsJsonAsync(
            $"/api/v1/registry/lifecycle/ministries/{ministryId}",
            new { action = "merge", reason = "Missing merge target" });
        Assert.Equal(HttpStatusCode.Conflict, mergeWithoutTarget.StatusCode);

        var invalidAction = await client.PostAsJsonAsync(
            $"/api/v1/registry/lifecycle/ministries/{ministryId}",
            new { action = "delete", reason = "Unsupported lifecycle operation" });
        Assert.Equal(HttpStatusCode.BadRequest, invalidAction.StatusCode);
    }

    private async Task<Guid> CreateMinistryAsync(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/api/v1/registry/ministries",
            new { code = $"MOE-{Guid.NewGuid():N}"[..16], name });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal((int)RegistryStatus.Draft, json.RootElement.GetProperty("status").GetInt32());
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<System.Text.Json.JsonElement> TransitionAsync(
        HttpClient client, string entity, Guid id, string action, Guid? targetId = null)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/v1/registry/lifecycle/{entity}/{id}",
            new { action, reason = $"Lifecycle action: {action}", targetId });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    private async Task EnsureDatabaseAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        await database.Database.MigrateAsync();
    }

    private async Task<string> CreateCountryAdministratorAsync()
    {
        const string password = "Correct-Horse-Battery-42!";
        var username = $"lifecycle-admin-{Guid.NewGuid():N}";
        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        if (!await roles.RoleExistsAsync("CountryAdministrator"))
            Assert.True((await roles.CreateAsync(new IdentityRole<Guid>("CountryAdministrator"))).Succeeded);
        var user = new NegUser { Id = Guid.NewGuid(), UserName = username, Email = null };
        Assert.True((await users.CreateAsync(user, password)).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, "CountryAdministrator")).Succeeded);
        Assert.True((await users.ResetAuthenticatorKeyAsync(user)).Succeeded);
        Assert.True((await users.SetTwoFactorEnabledAsync(user, true)).Succeeded);
        return username;
    }

    private async Task<HttpClient> CreateAuthenticatedClientAsync(string username)
    {
        var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });
        const string password = "Correct-Horse-Battery-42!";
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.Accepted, login.StatusCode);
        var code = await GenerateAuthenticatorCodeAsync(username);
        var challenge = await client.PostAsJsonAsync("/api/v1/auth/login/2fa", new { code });
        Assert.Equal(HttpStatusCode.NoContent, challenge.StatusCode);
        return client;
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
