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
public sealed class NationalAdministrationReadAuthorizationMatrixTests : IClassFixture<NegApiFactory>
{
    private const string Password = "Correct-Horse-Battery-42!";
    private readonly NegApiFactory _factory;

    private static readonly string[] ReadEndpoints =
    [
        "/api/v1/admin/dashboard/summary",
        "/api/v1/admin/institutions/search",
        $"/api/v1/admin/institutions/{Guid.Empty:D}/audit",
        $"/api/v1/admin/ministries/{Guid.Empty:D}/audit",
        $"/api/v1/admin/administrative/units/{Guid.Empty:D}/audit",
        "/api/v1/admin/country/audit",
        "/api/v1/admin/audit/registry?limit=1",
        "/api/v1/admin/registry/integrity"
    ];

    public NationalAdministrationReadAuthorizationMatrixTests(NegApiFactory factory) =>
        _factory = factory;

    [Fact]
    public async Task Every_national_administration_read_endpoint_rejects_anonymous_requests()
    {
        using var client = CreateClient();

        foreach (var endpoint in ReadEndpoints)
        {
            var response = await client.GetAsync(endpoint);
            Assert.True(
                response.StatusCode == HttpStatusCode.Unauthorized,
                $"{endpoint} returned {(int)response.StatusCode}; expected 401.");
        }
    }

    [Fact]
    public async Task Every_national_administration_read_endpoint_rejects_authenticated_non_administrators()
    {
        var username = $"national-read-user-{Guid.NewGuid():N}";
        await CreateUserAsync(username, roleName: null);

        using var client = CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password = Password });
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);

        foreach (var endpoint in ReadEndpoints)
        {
            var response = await client.GetAsync(endpoint);
            Assert.True(
                response.StatusCode == HttpStatusCode.Forbidden,
                $"{endpoint} returned {(int)response.StatusCode}; expected 403.");
        }
    }

    [Theory]
    [InlineData("PlatformAdministrator")]
    [InlineData("CountryAdministrator")]
    public async Task Enabled_national_administrator_can_pass_authorization_on_every_read_endpoint(string roleName)
    {
        var username = $"national-read-admin-{Guid.NewGuid():N}";
        await CreateUserAsync(username, roleName);

        using var client = CreateClient();
        await EnrollAuthenticatorAndAuthenticateAsync(client, username);

        foreach (var endpoint in ReadEndpoints)
        {
            var response = await client.GetAsync(endpoint);
            Assert.True(
                response.StatusCode is HttpStatusCode.OK or HttpStatusCode.NotFound,
                $"{roleName} received {(int)response.StatusCode} from {endpoint}; expected an authorized resource response (200 or resource-not-found 404), not an authorization denial.");
        }
    }

    private HttpClient CreateClient() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });

    private async Task CreateUserAsync(string username, string? roleName)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();
        var user = new NegUser { Id = Guid.NewGuid(), UserName = username, Email = null };
        Assert.True((await users.CreateAsync(user, Password)).Succeeded);

        if (roleName is null)
            return;

        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        if (!await roles.RoleExistsAsync(roleName))
            Assert.True((await roles.CreateAsync(new IdentityRole<Guid>(roleName))).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, roleName)).Succeeded);
    }

    private async Task EnrollAuthenticatorAndAuthenticateAsync(HttpClient client, string username)
    {
        var initialLogin = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { username, password = Password });
        Assert.Equal(HttpStatusCode.Accepted, initialLogin.StatusCode);

        var setup = await client.PostAsync("/api/v1/auth/2fa/authenticator-key", null);
        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);

        var enrollmentCode = await GenerateAuthenticatorCodeAsync(username);
        var enable = await client.PostAsJsonAsync(
            "/api/v1/auth/2fa/enable", new { code = enrollmentCode });
        Assert.Equal(HttpStatusCode.OK, enable.StatusCode);

        var secondLogin = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { username, password = Password });
        Assert.Equal(HttpStatusCode.Accepted, secondLogin.StatusCode);

        var challengeCode = await GenerateAuthenticatorCodeAsync(username);
        var challenge = await client.PostAsJsonAsync(
            "/api/v1/auth/login/2fa", new { code = challengeCode });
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
