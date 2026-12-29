using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Neg.Api.Identity;

namespace Neg.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class MultiFactorAuthenticationTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;

    public MultiFactorAuthenticationTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task User_can_enroll_authenticator_and_complete_second_factor_login()
    {
        using var client = CreateClient();
        var username = $"mfa-user-{Guid.NewGuid():N}";
        const string password = "Correct-Horse-Battery-42!";

        var registration = await client.PostAsJsonAsync("/api/v1/auth/register", new { username, password });
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);

        var setup = await client.PostAsync("/api/v1/auth/2fa/authenticator-key", null);
        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);
        using var setupPayload = JsonDocument.Parse(await setup.Content.ReadAsStringAsync());
        Assert.Contains("otpauth://totp/", setupPayload.RootElement.GetProperty("authenticatorUri").GetString());

        var code = await GenerateAuthenticatorCodeAsync(username);
        var enable = await client.PostAsJsonAsync("/api/v1/auth/2fa/enable", new { code });
        Assert.True(enable.StatusCode == HttpStatusCode.OK, await enable.Content.ReadAsStringAsync());
        using var enablePayload = JsonDocument.Parse(await enable.Content.ReadAsStringAsync());
        Assert.Equal(10, enablePayload.RootElement.GetProperty("recoveryCodes").GetArrayLength());

        var status = await client.GetAsync("/api/v1/auth/2fa/status");
        Assert.Equal(HttpStatusCode.Unauthorized, status.StatusCode);

        var secondLogin = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.Accepted, secondLogin.StatusCode);
        var secondFactorCode = await GenerateAuthenticatorCodeAsync(username);
        var challenge = await client.PostAsJsonAsync("/api/v1/auth/login/2fa", new { code = secondFactorCode });
        Assert.Equal(HttpStatusCode.NoContent, challenge.StatusCode);

        var profile = await client.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);
    }

    [Fact]
    public async Task Privileged_user_is_limited_to_enrollment_until_MFA_is_enabled()
    {
        var username = $"mfa-admin-{Guid.NewGuid():N}";
        const string password = "Correct-Horse-Battery-42!";
        await CreatePrivilegedUserAsync(username, password);

        using var client = CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.Accepted, login.StatusCode);

        var blocked = await client.GetAsync($"/api/v1/institutions/{Guid.NewGuid()}/memberships");
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        var status = await client.GetAsync("/api/v1/auth/2fa/status");
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);

        var setup = await client.PostAsync("/api/v1/auth/2fa/authenticator-key", null);
        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);
        var code = await GenerateAuthenticatorCodeAsync(username);
        var enable = await client.PostAsJsonAsync("/api/v1/auth/2fa/enable", new { code });
        Assert.Equal(HttpStatusCode.OK, enable.StatusCode);
    }

    [Fact]
    public async Task Revoking_all_sessions_invalidates_the_current_cookie()
    {
        using var client = CreateClient();
        var username = $"mfa-revoke-{Guid.NewGuid():N}";
        const string password = "Correct-Horse-Battery-42!";
        var registration = await client.PostAsJsonAsync("/api/v1/auth/register", new { username, password });
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);

        var revoke = await client.PostAsync("/api/v1/auth/sessions/revoke-all", null);
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        var profile = await client.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, profile.StatusCode);
    }

    private HttpClient CreateClient() =>
        _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });

    private async Task<string> GenerateAuthenticatorCodeAsync(string username)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();
        var user = await users.FindByNameAsync(username);
        Assert.NotNull(user);
        var code = await users.GenerateTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider);
        Assert.True(await users.VerifyTwoFactorTokenAsync(
            user, TokenOptions.DefaultAuthenticatorProvider, code));
        return code;
    }

    private async Task CreatePrivilegedUserAsync(string username, string password)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        const string roleName = "PlatformAdministrator";

        if (!await roles.RoleExistsAsync(roleName))
            Assert.True((await roles.CreateAsync(new IdentityRole<Guid>(roleName))).Succeeded);

        var user = new NegUser { Id = Guid.NewGuid(), UserName = username, Email = null };
        Assert.True((await users.CreateAsync(user, password)).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, roleName)).Succeeded);
    }
}
