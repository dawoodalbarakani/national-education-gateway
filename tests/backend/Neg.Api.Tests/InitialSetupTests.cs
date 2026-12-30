using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Neg.Api.Persistence;

namespace Neg.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class InitialSetupTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;

    public InitialSetupTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Initial_setup_is_available_only_until_an_administrator_exists()
    {
        await EnsureDatabaseAsync();
        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = false,
            BaseAddress = new Uri("https://localhost")
        });

        using var initialStatus = await client.GetAsync("/api/v1/system/setup/status");
        Assert.Equal(HttpStatusCode.OK, initialStatus.StatusCode);
        using var initialPayload = JsonDocument.Parse(await initialStatus.Content.ReadAsStringAsync());
        var setupRequired = initialPayload.RootElement.GetProperty("setupRequired").GetBoolean();

        using var setupResponse = await client.PostAsJsonAsync("/api/v1/system/setup", new
        {
            username = $"first-admin-{Guid.NewGuid():N}",
            password = "Correct-Horse-Battery-42!"
        });

        if (setupRequired)
            Assert.Equal(HttpStatusCode.Created, setupResponse.StatusCode);
        else
            Assert.Equal(HttpStatusCode.Conflict, setupResponse.StatusCode);

        using var secondAttempt = await client.PostAsJsonAsync("/api/v1/system/setup", new
        {
            username = $"second-admin-{Guid.NewGuid():N}",
            password = "Correct-Horse-Battery-42!"
        });
        Assert.Equal(HttpStatusCode.Conflict, secondAttempt.StatusCode);

        using var finalStatus = await client.GetAsync("/api/v1/system/setup/status");
        Assert.Equal(HttpStatusCode.OK, finalStatus.StatusCode);
        using var finalPayload = JsonDocument.Parse(await finalStatus.Content.ReadAsStringAsync());
        Assert.False(finalPayload.RootElement.GetProperty("setupRequired").GetBoolean());
    }

    private async Task EnsureDatabaseAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        await database.Database.MigrateAsync();
    }
}
