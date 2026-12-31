using System.Net;
using System.Text.Json;

namespace Neg.Api.Tests;

public sealed class HealthEndpointTests : IClassFixture<NegApiFactory>
{
    private readonly HttpClient _client;

    public HealthEndpointTests(NegApiFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Liveness_endpoint_returns_json_without_checking_database()
    {
        using var response = await _client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("healthy", payload.RootElement.GetProperty("status").GetString());
        var checks = payload.RootElement.GetProperty("checks");
        Assert.Equal(1, checks.GetArrayLength());
        Assert.Equal("self", checks[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task Readiness_endpoint_reports_database_without_exposing_diagnostics()
    {
        using var response = await _client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("healthy", payload.RootElement.GetProperty("status").GetString());
        var checks = payload.RootElement.GetProperty("checks");
        Assert.Contains(checks.EnumerateArray(), check =>
            check.GetProperty("name").GetString() == "database"
            && check.GetProperty("status").GetString() == "healthy");
        Assert.Contains(checks.EnumerateArray(), check =>
            check.GetProperty("name").GetString() == "country-deployment-profile"
            && check.GetProperty("status").GetString() == "healthy");

        var serialized = payload.RootElement.GetRawText();
        Assert.DoesNotContain("connectionString", serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("exception", serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("password", serialized, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Legacy_health_endpoint_remains_a_readiness_alias()
    {
        using var response = await _client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("healthy", payload.RootElement.GetProperty("status").GetString());
    }
}
