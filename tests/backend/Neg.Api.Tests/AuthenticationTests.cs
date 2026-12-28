using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Neg.Api.Tests;

public sealed class AuthenticationTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;

    public AuthenticationTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task User_can_register_and_sign_in_with_username_without_email()
    {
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
    public async Task Login_rejects_invalid_password_without_authenticating_user()
    {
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

    [Theory]
    [InlineData("")]
    [InlineData("ab")]
    [InlineData("contains spaces")]
    public async Task Registration_rejects_invalid_usernames(string username)
    {
        using var client = _factory.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            username,
            password = "Correct-Horse-Battery-42!"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
