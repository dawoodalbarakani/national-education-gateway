using System.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Neg.Api.Identity;

namespace Neg.Api.Tests;

public sealed class OidcAuthenticationTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;

    public OidcAuthenticationTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public void Configured_provider_requires_code_pkce_nonce_and_validated_tokens()
    {
        var options = _factory.Services
            .GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>()
            .Get("neg-oidc-test");

        Assert.Equal("https://issuer.example.test", options.Authority);
        Assert.Equal("neg-test-client", options.ClientId);
        Assert.Equal("/signin-oidc/test", options.CallbackPath);
        Assert.Equal(IdentityConstants.ExternalScheme, options.SignInScheme);
        Assert.Equal(OpenIdConnectResponseType.Code, options.ResponseType);
        Assert.True(options.UsePkce);
        Assert.True(options.RequireHttpsMetadata);
        Assert.True(options.ProtocolValidator.RequireNonce);
        Assert.False(options.SaveTokens);
        Assert.True(options.TokenValidationParameters.ValidateIssuer);
        Assert.True(options.TokenValidationParameters.ValidateAudience);
        Assert.Equal("neg-test-client", options.TokenValidationParameters.ValidAudience);
        Assert.True(options.TokenValidationParameters.ValidateLifetime);
        Assert.True(options.TokenValidationParameters.ValidateIssuerSigningKey);
        Assert.True(options.TokenValidationParameters.RequireSignedTokens);
        Assert.Contains("openid", options.Scope);
        Assert.Contains("profile", options.Scope);
        Assert.DoesNotContain("email", options.Scope);
    }

    [Fact]
    public async Task External_login_rejects_an_unconfigured_provider()
    {
        using var client = CreateClient();

        using var response = await client.GetAsync("/api/v1/auth/external/unknown/challenge");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task External_account_linking_requires_an_authenticated_local_user()
    {
        using var client = CreateClient();

        using var response = await client.GetAsync("/api/v1/auth/external/test/link");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task External_callback_rejects_missing_external_identity_cookie()
    {
        using var client = CreateClient();

        using var response = await client.GetAsync(
            "/api/v1/auth/external/callback?mode=login&provider=test");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Oidc_middleware_rejects_invalid_state_without_correlation_cookie()
    {
        using var client = CreateClient();

        using var response = await client.GetAsync(
            "/signin-oidc/test?code=untrusted-code&state=invalid-state");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private HttpClient CreateClient() =>
        _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        });
}
