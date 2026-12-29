using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Neg.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class NationalMinistryAuditAuthorizationTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;
    public NationalMinistryAuditAuthorizationTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Ministry_audit_rejects_anonymous_requests()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });
        var response = await client.GetAsync($"/api/v1/admin/ministries/{Guid.NewGuid():D}/audit");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
