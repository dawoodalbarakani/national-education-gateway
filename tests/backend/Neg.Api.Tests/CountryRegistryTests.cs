using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Neg.Api.Identity;

namespace Neg.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class CountryRegistryTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;

    public CountryRegistryTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Country_profile_and_ministry_lifecycle_are_governed_and_audited()
    {
        const string roleName = "CountryAdministrator";
        const string password = "Correct-Horse-Battery-42!";
        var username = $"registry-admin-{Guid.NewGuid():N}";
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
        var code = await GenerateAuthenticatorCodeAsync(username);
        var challenge = await client.PostAsJsonAsync("/api/v1/auth/login/2fa", new { code });
        Assert.Equal(HttpStatusCode.NoContent, challenge.StatusCode);

        var invalidCountry = await client.PutAsJsonAsync("/api/v1/registry/country", new
        {
            countryCode = "YEM",
            countryName = "Yemen",
            timeZoneId = "Asia/Aden"
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalidCountry.StatusCode);

        var invalidTimeZone = await client.PutAsJsonAsync("/api/v1/registry/country", new
        {
            countryCode = "YE",
            countryName = "Yemen",
            timeZoneId = "Not/A-Real-Time-Zone"
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalidTimeZone.StatusCode);

        var profile = await client.PutAsJsonAsync("/api/v1/registry/country", new
        {
            countryCode = "YE",
            countryName = "Yemen",
            timeZoneId = "Asia/Aden"
        });
        Assert.Equal(HttpStatusCode.Created, profile.StatusCode);

        var readProfile = await client.GetAsync("/api/v1/registry/country");
        Assert.Equal(HttpStatusCode.OK, readProfile.StatusCode);
        using var readProfilePayload = System.Text.Json.JsonDocument.Parse(await readProfile.Content.ReadAsStringAsync());
        Assert.Equal("YE", readProfilePayload.RootElement.GetProperty("countryCode").GetString());
        Assert.Equal("Asia/Aden", readProfilePayload.RootElement.GetProperty("timeZoneId").GetString());

        var duplicateProfile = await client.PutAsJsonAsync("/api/v1/registry/country", new
        {
            countryCode = "SA",
            countryName = "Saudi Arabia",
            timeZoneId = "Asia/Riyadh"
        });
        Assert.Equal(HttpStatusCode.Conflict, duplicateProfile.StatusCode);

        var ministry = await client.PostAsJsonAsync("/api/v1/registry/ministries", new
        {
            code = "MOE",
            name = "Ministry of Education"
        });
        Assert.Equal(HttpStatusCode.Created, ministry.StatusCode);
        using var ministryPayload = System.Text.Json.JsonDocument.Parse(await ministry.Content.ReadAsStringAsync());
        var ministryId = ministryPayload.RootElement.GetProperty("id").GetGuid();

        var ministryList = await client.GetAsync("/api/v1/registry/ministries?status=Draft");
        Assert.Equal(HttpStatusCode.OK, ministryList.StatusCode);
        using var ministryListPayload = System.Text.Json.JsonDocument.Parse(await ministryList.Content.ReadAsStringAsync());
        Assert.Contains(ministryListPayload.RootElement.EnumerateArray(), item =>
            item.GetProperty("id").GetGuid() == ministryId);

        var ministryDetail = await client.GetAsync($"/api/v1/registry/ministries/{ministryId}");
        Assert.Equal(HttpStatusCode.OK, ministryDetail.StatusCode);

        var invalidReason = await client.PostAsJsonAsync(
            $"/api/v1/registry/lifecycle/ministries/{ministryId}",
            new { action = "submit", reason = " " });
        Assert.Equal(HttpStatusCode.BadRequest, invalidReason.StatusCode);

        var submitted = await client.PostAsJsonAsync(
            $"/api/v1/registry/lifecycle/ministries/{ministryId}",
            new { action = "submit", reason = "Submit new authority for approval" });
        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
        var approved = await client.PostAsJsonAsync(
            $"/api/v1/registry/lifecycle/ministries/{ministryId}",
            new { action = "approve", reason = "Authority registration approved" });
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var activated = await client.PostAsJsonAsync(
            $"/api/v1/registry/lifecycle/ministries/{ministryId}",
            new { action = "activate", reason = "Authority ready to operate" });
        Assert.Equal(HttpStatusCode.OK, activated.StatusCode);

        var suspended = await client.PostAsJsonAsync(
            $"/api/v1/registry/ministries/{ministryId}/suspend",
            new { reason = "Administrative restructuring" });
        Assert.Equal(HttpStatusCode.OK, suspended.StatusCode);

        var archived = await client.PostAsJsonAsync(
            $"/api/v1/registry/ministries/{ministryId}/archive",
            new { reason = "Authority dissolved" });
        Assert.Equal(HttpStatusCode.OK, archived.StatusCode);

        var reactivate = await client.PostAsJsonAsync(
            $"/api/v1/registry/ministries/{ministryId}/activate",
            new { reason = "Attempted invalid transition" });
        Assert.Equal(HttpStatusCode.Conflict, reactivate.StatusCode);

        var audit = await client.GetAsync("/api/v1/registry/audit?recordType=MinistryAuthority");
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);
    }

    [Fact]
    public async Task Registry_management_rejects_non_administrative_accounts()
    {
        const string password = "Correct-Horse-Battery-42!";
        var username = $"registry-user-{Guid.NewGuid():N}";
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
        var response = await client.GetAsync("/api/v1/registry/country");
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
