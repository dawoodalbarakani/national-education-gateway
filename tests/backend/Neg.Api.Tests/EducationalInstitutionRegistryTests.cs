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
public sealed class EducationalInstitutionRegistryTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;

    public EducationalInstitutionRegistryTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Institution_registry_supports_governed_create_update_and_retirement()
    {
        await EnsureDatabaseAsync();
        var username = await CreateCountryAdministratorAsync();
        var references = await CreateReferenceDataAsync();
        using var client = await CreateAuthenticatedClientAsync(username);

        var typeResponse = await client.PostAsJsonAsync("/api/v1/registry/institutions/types",
            new { key = $"SCHOOL_{Guid.NewGuid():N}"[..14], name = "General Education School" });
        Assert.Equal(HttpStatusCode.Created, typeResponse.StatusCode);
        using var typeJson = System.Text.Json.JsonDocument.Parse(await typeResponse.Content.ReadAsStringAsync());
        var typeId = typeJson.RootElement.GetProperty("id").GetGuid();

        var code = $"SCH-{Guid.NewGuid():N}"[..14];
        var create = await client.PostAsJsonAsync("/api/v1/registry/institutions",
            new
            {
                code,
                officialName = "Al-Nahda Basic Education School",
                displayName = "Al-Nahda School",
                institutionTypeId = typeId,
                ministryAuthorityId = references.MinistryId,
                administrativeUnitId = references.AdministrativeUnitId,
                ownershipType = InstitutionOwnershipType.Public,
                ownerName = "Ministry of Education",
                validFrom = DateOnly.FromDateTime(DateTime.UtcNow)
            });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        using var createdJson = System.Text.Json.JsonDocument.Parse(await create.Content.ReadAsStringAsync());
        var institutionId = createdJson.RootElement.GetProperty("id").GetGuid();

        var duplicate = await client.PostAsJsonAsync("/api/v1/registry/institutions",
            new
            {
                code,
                officialName = "Duplicate institution",
                displayName = "Duplicate",
                institutionTypeId = typeId,
                ministryAuthorityId = references.MinistryId,
                administrativeUnitId = references.AdministrativeUnitId,
                ownershipType = InstitutionOwnershipType.Public,
                ownerName = "Ministry of Education"
            });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var update = await client.PutAsJsonAsync($"/api/v1/registry/institutions/{institutionId}",
            new
            {
                officialName = "Al-Nahda Basic and Secondary Education School",
                displayName = "Al-Nahda Combined School",
                institutionTypeId = typeId,
                ministryAuthorityId = references.MinistryId,
                administrativeUnitId = references.AdministrativeUnitId,
                ownershipType = InstitutionOwnershipType.Public,
                ownerName = "Ministry of Education",
                reason = "Approved name and scope update"
            });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var submitted = await client.PostAsJsonAsync(
            $"/api/v1/registry/lifecycle/institutions/{institutionId}",
            new { action = "submit", reason = "Submit institution for approval" });
        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
        var approved = await client.PostAsJsonAsync(
            $"/api/v1/registry/lifecycle/institutions/{institutionId}",
            new { action = "approve", reason = "Institution registration approved" });
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var lifecycleActivated = await client.PostAsJsonAsync(
            $"/api/v1/registry/lifecycle/institutions/{institutionId}",
            new { action = "activate", reason = "Institution ready to operate" });
        Assert.Equal(HttpStatusCode.OK, lifecycleActivated.StatusCode);

        var suspended = await client.PostAsJsonAsync(
            $"/api/v1/registry/institutions/{institutionId}/suspend",
            new { reason = "Temporary regulatory review" });
        Assert.Equal(HttpStatusCode.OK, suspended.StatusCode);

        var activated = await client.PostAsJsonAsync(
            $"/api/v1/registry/institutions/{institutionId}/activate",
            new { reason = "Review completed" });
        Assert.Equal(HttpStatusCode.OK, activated.StatusCode);

        var retired = await client.PostAsJsonAsync(
            $"/api/v1/registry/institutions/{institutionId}/retire",
            new { reason = "Institution permanently closed" });
        Assert.Equal(HttpStatusCode.OK, retired.StatusCode);

        var cannotReactivate = await client.PostAsJsonAsync(
            $"/api/v1/registry/institutions/{institutionId}/activate",
            new { reason = "Invalid reactivation" });
        Assert.Equal(HttpStatusCode.Conflict, cannotReactivate.StatusCode);

        var read = await client.GetAsync($"/api/v1/registry/institutions/{institutionId}");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        using var readJson = System.Text.Json.JsonDocument.Parse(await read.Content.ReadAsStringAsync());
        Assert.Equal((int)RegistryStatus.Archived, readJson.RootElement.GetProperty("status").GetInt32());

        var audit = await client.GetAsync(
            $"/api/v1/registry/audit?recordType=EducationalInstitution&recordId={institutionId:D}");
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);
        using var auditJson = System.Text.Json.JsonDocument.Parse(await audit.Content.ReadAsStringAsync());
        Assert.True(auditJson.RootElement.GetArrayLength() >= 5);
    }

    [Fact]
    public async Task Institution_registry_rejects_inactive_authorities_and_non_admin_users()
    {
        await EnsureDatabaseAsync();
        var username = await CreateCountryAdministratorAsync();
        var references = await CreateReferenceDataAsync();
        using var client = await CreateAuthenticatedClientAsync(username);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NegDbContext>();
            var ministry = await db.MinistryAuthorities.SingleAsync(item => item.Id == references.MinistryId);
            ministry.Status = RegistryStatus.Suspended;
            await db.SaveChangesAsync();
        }

        var typeResponse = await client.PostAsJsonAsync("/api/v1/registry/institutions/types",
            new { key = $"TYPE_{Guid.NewGuid():N}"[..14], name = "Institution Type" });
        Assert.Equal(HttpStatusCode.Created, typeResponse.StatusCode);
        using var typeJson = System.Text.Json.JsonDocument.Parse(await typeResponse.Content.ReadAsStringAsync());
        var typeId = typeJson.RootElement.GetProperty("id").GetGuid();

        var create = await client.PostAsJsonAsync("/api/v1/registry/institutions",
            new
            {
                code = $"INS-{Guid.NewGuid():N}"[..14],
                officialName = "Inactive Authority Test Institution",
                displayName = "Inactive Authority Test",
                institutionTypeId = typeId,
                ministryAuthorityId = references.MinistryId,
                administrativeUnitId = references.AdministrativeUnitId,
                ownershipType = InstitutionOwnershipType.Private,
                ownerName = "Independent Education Group"
            });
        Assert.Equal(HttpStatusCode.Conflict, create.StatusCode);

        const string password = "Correct-Horse-Battery-42!";
        var ordinaryUsername = $"institution-user-{Guid.NewGuid():N}";
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();
            var user = new NegUser { Id = Guid.NewGuid(), UserName = ordinaryUsername, Email = null };
            Assert.True((await users.CreateAsync(user, password)).Succeeded);
        }
        using var ordinaryClient = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });
        var login = await ordinaryClient.PostAsJsonAsync("/api/v1/auth/login",
            new { username = ordinaryUsername, password });
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        var forbidden = await ordinaryClient.GetAsync("/api/v1/registry/institutions");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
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
        var username = $"institution-admin-{Guid.NewGuid():N}";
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

    private async Task<ReferenceData> CreateReferenceDataAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        var ministry = new MinistryAuthority
        {
            Id = Guid.NewGuid(), Code = $"MOE-{Guid.NewGuid():N}"[..12],
            Name = "Ministry of Education", Status = RegistryStatus.Active,
            ValidFrom = DateOnly.FromDateTime(DateTime.UtcNow)
        };
        var type = new AdministrativeUnitType
        {
            Id = Guid.NewGuid(), Key = $"REGION_{Guid.NewGuid():N}"[..16],
            Name = "Region", LevelOrder = 1
        };
        var unit = new AdministrativeUnit
        {
            Id = Guid.NewGuid(), TypeId = type.Id, Code = $"R-{Guid.NewGuid():N}"[..10],
            Name = "Capital Region", Status = RegistryStatus.Active,
            ValidFrom = DateOnly.FromDateTime(DateTime.UtcNow)
        };
        db.MinistryAuthorities.Add(ministry);
        db.AdministrativeUnitTypes.Add(type);
        db.AdministrativeUnits.Add(unit);
        await db.SaveChangesAsync();
        return new ReferenceData(ministry.Id, unit.Id);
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

    private sealed record ReferenceData(Guid MinistryId, Guid AdministrativeUnitId);
}
