using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Neg.Api.Identity;

namespace Neg.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class AdministrativeHierarchyTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;

    public AdministrativeHierarchyTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Configurable_levels_enforce_parent_types_and_support_reparenting()
    {
        const string roleName = "CountryAdministrator";
        const string password = "Correct-Horse-Battery-42!";
        var username = $"hierarchy-admin-{Guid.NewGuid():N}";
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
            if (!await roles.RoleExistsAsync(roleName))
                Assert.True((await roles.CreateAsync(new IdentityRole<Guid>(roleName))).Succeeded);
            var user = new NegUser { Id = Guid.NewGuid(), UserName = username, Email = null };
            Assert.True((await users.CreateAsync(user, password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, roleName)).Succeeded);
            Assert.True((await users.ResetAuthenticatorKeyAsync(user)).Succeeded);
            Assert.True((await users.SetTwoFactorEnabledAsync(user, true)).Succeeded);
        }

        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.Accepted, login.StatusCode);
        var challenge = await client.PostAsJsonAsync(
            "/api/v1/auth/login/2fa", new { code = await GenerateAuthenticatorCodeAsync(username) });
        Assert.Equal(HttpStatusCode.NoContent, challenge.StatusCode);

        var typesResponse = await client.GetAsync("/api/v1/registry/administrative/types");
        Assert.Equal(HttpStatusCode.OK, typesResponse.StatusCode);
        using var typesJson = System.Text.Json.JsonDocument.Parse(await typesResponse.Content.ReadAsStringAsync());
        var types = typesJson.RootElement.EnumerateArray().ToArray();

        async Task<Guid> EnsureType(string key, string name, int level, Guid? parentTypeId)
        {
            var existing = types.FirstOrDefault(item => item.GetProperty("key").GetString() == key);
            if (existing.ValueKind == System.Text.Json.JsonValueKind.Object)
                return existing.GetProperty("id").GetGuid();
            var response = await client.PostAsJsonAsync("/api/v1/registry/administrative/types",
                new { key, name, levelOrder = level, parentTypeId });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            using var payload = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return payload.RootElement.GetProperty("id").GetGuid();
        }

        var regionType = await EnsureType("REGION", "Region", 1, null);
        var governorateType = await EnsureType("GOVERNORATE", "Governorate", 2, regionType);
        var districtType = await EnsureType("DISTRICT", "District", 3, governorateType);

        async Task<Guid> CreateUnit(Guid typeId, Guid? parentId, string code, string name)
        {
            var response = await client.PostAsJsonAsync("/api/v1/registry/administrative/units",
                new { typeId, parentId, code, name });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            using var payload = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return payload.RootElement.GetProperty("id").GetGuid();
        }

        var regionA = await CreateUnit(regionType, null, $"RA{Guid.NewGuid():N}"[..10], "Region A");
        var regionB = await CreateUnit(regionType, null, $"RB{Guid.NewGuid():N}"[..10], "Region B");
        var governorate = await CreateUnit(governorateType, regionA, $"GA{Guid.NewGuid():N}"[..10], "Governorate A");
        var district = await CreateUnit(districtType, governorate, $"DA{Guid.NewGuid():N}"[..10], "District A");

        var wrongParent = await client.PostAsJsonAsync("/api/v1/registry/administrative/units",
            new { typeId = districtType, parentId = regionA, code = $"WR{Guid.NewGuid():N}"[..10], name = "Wrong Parent" });
        Assert.Equal(HttpStatusCode.BadRequest, wrongParent.StatusCode);

        var moved = await client.PostAsJsonAsync(
            $"/api/v1/registry/administrative/units/{governorate}/move",
            new { parentId = regionB, reason = "Boundary adjustment" });
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);

        var tree = await client.GetAsync("/api/v1/registry/administrative/tree");
        Assert.Equal(HttpStatusCode.OK, tree.StatusCode);
        using var treeJson = System.Text.Json.JsonDocument.Parse(await tree.Content.ReadAsStringAsync());
        Assert.True(treeJson.RootElement.GetProperty("units").EnumerateArray()
            .Any(item => item.GetProperty("id").GetGuid() == district));

        var audit = await client.GetAsync("/api/v1/registry/audit?recordType=AdministrativeUnit");
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);
        using var auditJson = System.Text.Json.JsonDocument.Parse(await audit.Content.ReadAsStringAsync());
        Assert.True(auditJson.RootElement.GetArrayLength() >= 5);
    }

    [Fact]
    public async Task Administrative_hierarchy_is_not_accessible_to_regular_users()
    {
        const string password = "Correct-Horse-Battery-42!";
        var username = $"hierarchy-user-{Guid.NewGuid():N}";
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();
            var user = new NegUser { Id = Guid.NewGuid(), UserName = username, Email = null };
            Assert.True((await users.CreateAsync(user, password)).Succeeded);
        }

        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        var response = await client.GetAsync("/api/v1/registry/administrative/tree");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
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
