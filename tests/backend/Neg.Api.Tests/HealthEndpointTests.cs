using System.Net;

namespace Neg.Api.Tests;

public sealed class HealthEndpointTests : IClassFixture<NegApiFactory>
{
    private readonly HttpClient _client;

    public HealthEndpointTests(NegApiFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Health_endpoint_returns_success()
    {
        using var response = await _client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
