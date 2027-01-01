using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Neg.Api.Tests;

public sealed class NegApiFactory : WebApplicationFactory<Program>
{
    public NegApiFactory()
    {
        Environment.SetEnvironmentVariable("Authentication__OidcProviders__test__Enabled", "true");
        Environment.SetEnvironmentVariable("Authentication__OidcProviders__test__Authority", "https://issuer.example.test");
        Environment.SetEnvironmentVariable("Authentication__OidcProviders__test__ClientId", "neg-test-client");
        Environment.SetEnvironmentVariable("Authentication__OidcProviders__test__ClientSecret", "not-a-real-secret");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            var connectionString = Environment.GetEnvironmentVariable("NEG_TEST_DATABASE")
                ?? "Host=localhost;Port=5432;Database=neg_test;Username=postgres;Password=postgres";

            var settings = new Dictionary<string, string?>
            {
                ["ConnectionStrings:NegDatabase"] = connectionString,
                ["Identity:AllowSelfRegistration"] = "true",
                ["Authentication:OidcProviders:test:Enabled"] = "true",
                ["Authentication:OidcProviders:test:Authority"] = "https://issuer.example.test",
                ["Authentication:OidcProviders:test:ClientId"] = "neg-test-client",
                ["Authentication:OidcProviders:test:ClientSecret"] = "not-a-real-secret"
            };
            configuration.AddInMemoryCollection(settings);
        });
    }
}
