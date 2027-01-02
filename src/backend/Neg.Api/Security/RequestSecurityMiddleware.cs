using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace Neg.Api.Security;

public sealed class RequestSecurityMiddleware(RequestDelegate next, IConfiguration configuration)
{
    private static readonly HashSet<string> SafeMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        HttpMethods.Get,
        HttpMethods.Head,
        HttpMethods.Options
    };

    public async Task InvokeAsync(HttpContext context)
    {
        ApplySecurityHeaders(context);

        if (string.Equals(context.Request.Method, "TRACE", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            context.Response.Headers.Allow = "GET, HEAD, POST, PUT, PATCH, DELETE, OPTIONS";
            return;
        }

        if (!SafeMethods.Contains(context.Request.Method)
            && IsBrowserOriginPresent(context)
            && !IsTrustedOrigin(context))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { error = "untrusted_request_origin" });
            return;
        }

        if (string.Equals(context.Request.Headers["Sec-Fetch-Site"].ToString(), "cross-site", StringComparison.OrdinalIgnoreCase)
            && !SafeMethods.Contains(context.Request.Method))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { error = "cross_site_request_rejected" });
            return;
        }

        await next(context);
    }

    private static void ApplySecurityHeaders(HttpContext context)
    {
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers["X-Frame-Options"] = "DENY";
        context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        context.Response.Headers["Content-Security-Policy"] =
            "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
    }

    private static bool IsBrowserOriginPresent(HttpContext context) =>
        context.Request.Headers.ContainsKey("Origin")
        || context.Request.Headers.ContainsKey("Referer");

    private bool IsTrustedOrigin(HttpContext context)
    {
        var rawOrigin = context.Request.Headers["Origin"].ToString();
        if (string.IsNullOrWhiteSpace(rawOrigin))
            rawOrigin = context.Request.Headers["Referer"].ToString();

        if (!Uri.TryCreate(rawOrigin, UriKind.Absolute, out var origin)
            || (origin.Scheme != Uri.UriSchemeHttps && origin.Scheme != Uri.UriSchemeHttp)
            || !string.IsNullOrEmpty(origin.UserInfo))
            return false;

        var originAuthority = origin.GetLeftPart(UriPartial.Authority);
        var configuredOrigins = configuration.GetSection("Security:AllowedOrigins").Get<string[]>() ?? [];
        var countryDeploymentEnabled = configuration.GetValue<bool>("CountryDeployment:Enabled");
        var countryOrigins = countryDeploymentEnabled
            ? configuration.GetSection("CountryDeployment:AllowedOrigins").Get<string[]>() ?? []
            : [];
        var countryPublicOrigin = countryDeploymentEnabled ? configuration["CountryDeployment:PublicOrigin"] : null;
        var trustedOrigins = configuredOrigins.Concat(countryOrigins)
            .Append(countryPublicOrigin)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (trustedOrigins.Length == 0)
        {
            var requestAuthority = $"{context.Request.Scheme}://{context.Request.Host}";
            return string.Equals(originAuthority, requestAuthority, StringComparison.OrdinalIgnoreCase);
        }

        return trustedOrigins.Any(value =>
            Uri.TryCreate(value, UriKind.Absolute, out var allowed)
            && (allowed.Scheme == Uri.UriSchemeHttps || allowed.Scheme == Uri.UriSchemeHttp)
            && string.Equals(
                allowed.GetLeftPart(UriPartial.Authority),
                originAuthority,
                StringComparison.OrdinalIgnoreCase));
    }
}
