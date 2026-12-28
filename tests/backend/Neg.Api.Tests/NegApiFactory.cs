using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Neg.Api.Tests;

public sealed class NegApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            var connectionString = Environment.GetEnvironmentVariable("NEG_TEST_DATABASE")
                ?? "Host=localhost;Port=5432;Database=neg_test;Username=postgres;Password=postgres";

            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:NegDatabase"] = connectionString,
                ["Identity:AllowSelfRegistration"] = "true"
            });
        });
    }
}
