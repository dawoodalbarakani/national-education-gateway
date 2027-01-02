using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;

namespace Neg.Api.Security;

public sealed record RateLimitExceededResponse(string Error);

public sealed class ClientRateLimitMiddleware(
    RequestDelegate next,
    PartitionedRateLimiter<HttpContext> limiter)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (!IsRateLimitedPath(context.Request.Path.Value))
        {
            await next(context);
            return;
        }

        using var lease = await limiter.AcquireAsync(context, 1, context.RequestAborted);
        if (!lease.IsAcquired)
        {
            var retryAfterSeconds = lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
                ? Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds))
                : 60;
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.Response.Headers["Retry-After"] = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
            await context.Response.WriteAsJsonAsync(
                new RateLimitExceededResponse("rate_limit_exceeded"), context.RequestAborted);
            return;
        }

        await next(context);
    }

    private static bool IsRateLimitedPath(string? path)
    {
        var normalizedPath = path?.TrimEnd('/');
        return string.Equals(normalizedPath, "/api/v1/auth/login", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalizedPath, "/api/v1/auth/login/2fa", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalizedPath, "/api/v1/auth/register", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalizedPath, "/api/v1/federation/token", StringComparison.OrdinalIgnoreCase);
    }
}
