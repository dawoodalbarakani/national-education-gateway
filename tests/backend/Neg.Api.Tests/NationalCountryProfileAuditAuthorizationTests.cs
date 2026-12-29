using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Neg.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class NationalCountryProfileAuditAuthorizationTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;
    public NationalCountryProfileAuditAuthorizationTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Country_profile_audit_rejects_anonymous_requests()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });
        var response = await client.GetAsync("/api/v1/admin/country/audit");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
