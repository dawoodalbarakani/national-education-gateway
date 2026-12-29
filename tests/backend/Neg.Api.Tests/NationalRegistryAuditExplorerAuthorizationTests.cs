using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Neg.Api.Identity;

namespace Neg.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class NationalRegistryAuditExplorerAuthorizationTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;

    public NationalRegistryAuditExplorerAuthorizationTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Registry_audit_explorer_rejects_anonymous_requests()
    {
        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });

        var response = await client.GetAsync("/api/v1/admin/audit/registry");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Registry_audit_explorer_rejects_authenticated_non_administrators()
    {
        const string password = "Correct-Horse-Battery-42!";
        var username = $"registry-audit-explorer-{Guid.NewGuid():N}";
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

        var response = await client.GetAsync("/api/v1/admin/audit/registry");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
