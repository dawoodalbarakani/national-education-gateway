using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Neg.Api.Identity;

namespace Neg.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class NationalRegistryIntegrityAuthorizationTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;

    public NationalRegistryIntegrityAuthorizationTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Registry_integrity_report_rejects_anonymous_requests()
    {
        using var client = CreateClient();

        var response = await client.GetAsync("/api/v1/admin/registry/integrity");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Registry_integrity_report_rejects_authenticated_non_administrators()
    {
        const string password = "Correct-Horse-Battery-42!";
        var username = $"registry-integrity-user-{Guid.NewGuid():N}";
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();
            var user = new NegUser { Id = Guid.NewGuid(), UserName = username, Email = null };
            Assert.True((await users.CreateAsync(user, password)).Succeeded);
        }

        using var client = CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);

        var response = await client.GetAsync("/api/v1/admin/registry/integrity");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("PlatformAdministrator")]
    [InlineData("CountryAdministrator")]
    public async Task Enabled_national_administrator_can_read_registry_integrity_report(string roleName)
    {
        using var client = CreateClient();
        var username = await CreatePrivilegedUserAsync(roleName);
        const string password = "Correct-Horse-Battery-42!";

        await EnrollAuthenticatorAndAuthenticateAsync(client, username, password);

        var response = await client.GetAsync("/api/v1/admin/registry/integrity");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("application/json", response.Content.Headers.ContentType?.MediaType);
    }

    private HttpClient CreateClient() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });

    private async Task<string> CreatePrivilegedUserAsync(string roleName)
    {
        const string password = "Correct-Horse-Battery-42!";
        var username = $"registry-integrity-admin-{Guid.NewGuid():N}";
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

    private async Task EnrollAuthenticatorAndAuthenticateAsync(
        HttpClient client,
        string username,
        string password)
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
