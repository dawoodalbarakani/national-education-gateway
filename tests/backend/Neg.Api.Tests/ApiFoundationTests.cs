using System.Net;
using System.Text.Json;


namespace Neg.Api.Tests;

public sealed class ApiFoundationTests : IClassFixture<NegApiFactory>
{
    private readonly HttpClient _client;

    public ApiFoundationTests(NegApiFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task System_info_returns_versioned_api_metadata()
    {
        using var response = await _client.GetAsync("/api/v1/system/info");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("National Education Gateway", payload.RootElement.GetProperty("name").GetString());
        Assert.Equal("1.0", payload.RootElement.GetProperty("apiVersion").GetString());
        Assert.Equal(JsonValueKind.Null, payload.RootElement.GetProperty("countryDeployment").ValueKind);
    }

    [Fact]
    public async Task OpenApi_document_is_available_in_development()
    {
        using var response = await _client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(
            "National Education Gateway API",
            document.RootElement.GetProperty("info").GetProperty("title").GetString());
    }

    [Fact]
    public async Task Rate_limit_responses_and_input_bounds_are_documented_in_openapi()
    {
        using var response = await _client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = document.RootElement.GetProperty("paths");

        foreach (var path in new[]
        {
            "/api/v1/auth/register",
            "/api/v1/auth/login",
            "/api/v1/auth/login/2fa",
            "/api/v1/federation/token"
        })
        {
            var responses = paths.GetProperty(path).GetProperty("post").GetProperty("responses");
            Assert.True(responses.TryGetProperty("429", out var rateLimited), $"Missing 429 response for {path}.");
            Assert.True(rateLimited.GetProperty("content").TryGetProperty("application/json", out _));
        }

        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        var register = schemas.GetProperty("RegisterRequest").GetProperty("properties");
        Assert.Equal(64, register.GetProperty("username").GetProperty("maxLength").GetInt32());
        Assert.Equal(256, register.GetProperty("password").GetProperty("maxLength").GetInt32());
        var login = schemas.GetProperty("LoginRequest").GetProperty("properties");
        Assert.Equal(64, login.GetProperty("username").GetProperty("maxLength").GetInt32());
        Assert.Equal(256, login.GetProperty("password").GetProperty("maxLength").GetInt32());
        var twoFactor = schemas.GetProperty("TwoFactorLoginRequest").GetProperty("properties");
        Assert.Equal(16, twoFactor.GetProperty("code").GetProperty("maxLength").GetInt32());
        Assert.Equal(64, twoFactor.GetProperty("recoveryCode").GetProperty("maxLength").GetInt32());
        Assert.True(schemas.GetProperty("RateLimitExceededResponse").GetProperty("properties")
            .TryGetProperty("error", out _));
    }

    [Fact]
    public async Task Unknown_route_returns_problem_details_with_trace_identifier()
    {
        using var response = await _client.GetAsync("/api/v1/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(404, problem.RootElement.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(problem.RootElement.GetProperty("traceId").GetString()));
    }

    [Fact]
    public async Task Readiness_health_endpoint_returns_success()
    {
        using var response = await _client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
