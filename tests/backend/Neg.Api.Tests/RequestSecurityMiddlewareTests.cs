using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Neg.Api.Security;

namespace Neg.Api.Tests;

public sealed class RequestSecurityMiddlewareTests
{
    [Fact]
    public async Task Trace_method_is_rejected_even_without_browser_origin_headers()
    {
        var context = CreateContext("TRACE", authenticated: false);
        var reached = false;
        var middleware = CreateMiddleware(_ => { reached = true; return Task.CompletedTask; });

        await middleware.InvokeAsync(context);

        Assert.False(reached);
        Assert.Equal(StatusCodes.Status405MethodNotAllowed, context.Response.StatusCode);
    }

    [Fact]
    public async Task Authenticated_mutation_from_untrusted_origin_is_rejected()
    {
        var context = CreateContext("POST", authenticated: true);
        context.Request.Headers.Origin = "https://evil.example";
        var reached = false;
        var middleware = CreateMiddleware(_ => { reached = true; return Task.CompletedTask; });

        await middleware.InvokeAsync(context);

        Assert.False(reached);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
        Assert.Equal("nosniff", context.Response.Headers["X-Content-Type-Options"]);
        Assert.Equal("DENY", context.Response.Headers["X-Frame-Options"]);
    }

    [Fact]
    public async Task Authenticated_mutation_from_configured_frontend_origin_is_allowed()
    {
        var context = CreateContext("POST", authenticated: true);
        context.Request.Headers.Origin = "https://neg.momken.com";
        var reached = false;
        var middleware = CreateMiddleware(_ => { reached = true; return Task.CompletedTask; });

        await middleware.InvokeAsync(context);

        Assert.True(reached);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.Equal("strict-origin-when-cross-origin", context.Response.Headers["Referrer-Policy"]);
    }

    [Fact]
    public async Task Country_deployment_frontend_origin_is_trusted_without_global_origin_configuration()
    {
        var context = CreateContext("POST", authenticated: true);
        context.Request.Headers.Origin = "https://portal.country.example";
        var reached = false;
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["CountryDeployment:Enabled"] = "true",
                ["CountryDeployment:PublicOrigin"] = "https://portal.country.example",
                ["CountryDeployment:AllowedOrigins:0"] = "https://portal.country.example"
            })
            .Build();
        var middleware = new RequestSecurityMiddleware(_ => { reached = true; return Task.CompletedTask; }, configuration);

        await middleware.InvokeAsync(context);

        Assert.True(reached);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Fact]
    public async Task Disabled_country_profile_does_not_expand_the_trusted_origin_list()
    {
        var context = CreateContext("POST", authenticated: true);
        context.Request.Headers.Origin = "https://portal.country.example";
        var reached = false;
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["CountryDeployment:Enabled"] = "false",
                ["CountryDeployment:PublicOrigin"] = "https://portal.country.example",
                ["CountryDeployment:AllowedOrigins:0"] = "https://portal.country.example"
            })
            .Build();
        var middleware = new RequestSecurityMiddleware(_ => { reached = true; return Task.CompletedTask; }, configuration);

        await middleware.InvokeAsync(context);

        Assert.False(reached);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Safe_read_request_is_not_rejected_for_cross_origin_origin_header()
    {
        var context = CreateContext("GET", authenticated: true);
        context.Request.Headers.Origin = "https://evil.example";
        var reached = false;
        var middleware = CreateMiddleware(_ => { reached = true; return Task.CompletedTask; });

        await middleware.InvokeAsync(context);

        Assert.True(reached);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Fact]
    public async Task Anonymous_login_from_configured_frontend_origin_is_allowed()
    {
        var context = CreateContext("POST", authenticated: false);
        context.Request.Path = "/api/v1/auth/login";
        context.Request.Headers.Origin = "https://neg.momken.com";
        var reached = false;
        var middleware = CreateMiddleware(_ => { reached = true; return Task.CompletedTask; });

        await middleware.InvokeAsync(context);

        Assert.True(reached);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    private static DefaultHttpContext CreateContext(string method, bool authenticated)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Scheme = "https";
        context.Request.Host = new HostString("apineg.momken.com");
        context.Response.Body = new MemoryStream();
        if (authenticated)
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D"))],
                authenticationType: "test-cookie"));
        }
        return context;
    }

    private static RequestSecurityMiddleware CreateMiddleware(RequestDelegate next)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Security:AllowedOrigins:0"] = "https://neg.momken.com"
            })
            .Build();
        return new RequestSecurityMiddleware(next, configuration);
    }
}
