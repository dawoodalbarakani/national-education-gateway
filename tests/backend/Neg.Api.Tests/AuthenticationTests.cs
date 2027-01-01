using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Neg.Api.Identity;
using Neg.Api.Persistence;

namespace Neg.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class AuthenticationTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;

    public AuthenticationTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task User_can_register_and_sign_in_with_username_without_email()
    {
        await EnsureDatabaseAsync();
        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });
        var username = $"neg-user-{Guid.NewGuid():N}";
        const string password = "Correct-Horse-Battery-42!";

        using var registration = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            username,
            password
        });

        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();
            var createdUser = await userManager.FindByNameAsync(username);
            Assert.NotNull(createdUser);
            Assert.Null(createdUser.Email);
        }

        using var login = await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            username,
            password
        });

        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);

        using var profile = await client.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);

        using var payload = JsonDocument.Parse(await profile.Content.ReadAsStringAsync());
        Assert.Equal(username, payload.RootElement.GetProperty("username").GetString());

        using var logout = await client.PostAsync("/api/v1/auth/logout", null);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        using var afterLogout = await client.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, afterLogout.StatusCode);
    }

    [Fact]
    public async Task Login_is_rate_limited_per_client_ip()
    {
        await EnsureDatabaseAsync();
        const string limitVariable = "Security__RateLimits__Login__PermitLimit";
        var previousLimit = Environment.GetEnvironmentVariable(limitVariable);
        Environment.SetEnvironmentVariable(limitVariable, "20");
        try
        {
            using var isolatedFactory = new NegApiFactory();
            Assert.Equal(20, isolatedFactory.Services.GetRequiredService<IConfiguration>()
                .GetValue<int>("Security:RateLimits:Login:PermitLimit"));
            using var client = isolatedFactory.CreateClient();

            HttpResponseMessage? last = null;
            for (var attempt = 0; attempt < 21; attempt++)
            {
                last?.Dispose();
                last = await client.PostAsJsonAsync("/API/V1/AUTH/LOGIN/", new
                {
                    username = $"missing-user-{attempt}",
                    password = "not-a-real-password"
                });
            }

            Assert.NotNull(last);
            Assert.Equal((HttpStatusCode)429, last.StatusCode);
            Assert.True(last.Headers.Contains("Retry-After"));
            last.Dispose();
        }
        finally
        {
            Environment.SetEnvironmentVariable(limitVariable, previousLimit);
        }
    }

    [Fact]
    public async Task Registration_is_rate_limited_before_user_creation()
    {
        await EnsureDatabaseAsync();
        const string limitVariable = "Security__RateLimits__Registration__PermitLimit";
        var previousLimit = Environment.GetEnvironmentVariable(limitVariable);
        Environment.SetEnvironmentVariable(limitVariable, "5");
        try
        {
            using var isolatedFactory = new NegApiFactory();
            using var client = isolatedFactory.CreateClient();

            HttpResponseMessage? last = null;
            for (var attempt = 0; attempt < 6; attempt++)
            {
                last?.Dispose();
                last = await client.PostAsJsonAsync("/api/v1/auth/register", new
                {
                    username = "ab",
                    password = "Correct-Horse-Battery-42!"
                });
            }

            Assert.NotNull(last);
            Assert.Equal((HttpStatusCode)429, last.StatusCode);
            Assert.True(last.Headers.Contains("Retry-After"));
            last.Dispose();
        }
        finally
        {
            Environment.SetEnvironmentVariable(limitVariable, previousLimit);
        }
    }

    [Fact]
    public async Task Login_rejects_invalid_password_without_authenticating_user()
    {
        await EnsureDatabaseAsync();
        using var client = _factory.CreateClient();
        var username = $"neg-user-{Guid.NewGuid():N}";

        using var registration = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            username,
            password = "Correct-Horse-Battery-42!"
        });
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        using var login = await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            username,
            password = "incorrect-password"
        });

        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task Registration_rejects_passwords_longer_than_256_characters()
    {
        await EnsureDatabaseAsync();
        using var client = _factory.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            username = $"long-password-{Guid.NewGuid():N}",
            password = new string('A', 257)
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Login_rejects_oversized_username_and_password_before_database_lookup()
    {
        using var isolatedFactory = new NegApiFactory();
        using var client = isolatedFactory.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            username = new string('u', 65),
            password = new string('P', 257)
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ab")]
    [InlineData("contains spaces")]
    public async Task Registration_rejects_invalid_usernames(string username)
    {
        await EnsureDatabaseAsync();
        using var client = _factory.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            username,
            password = "Correct-Horse-Battery-42!"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task EnsureDatabaseAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        await database.Database.MigrateAsync();
    }
}
