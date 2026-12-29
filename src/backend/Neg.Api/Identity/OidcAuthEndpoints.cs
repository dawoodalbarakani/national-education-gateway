using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;

namespace Neg.Api.Identity;

public static class OidcAuthEndpoints
{
    public static IEndpointRouteBuilder MapOidcAuthenticationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/auth/external").WithTags("External Authentication");

        group.MapGet("/{provider}/challenge", (
            string provider,
            OidcProviderRegistry providers,
            SignInManager<NegUser> signInManager) =>
        {
            if (!providers.TryGet(provider, out var configuredProvider))
            {
                return (IResult)Results.NotFound();
            }

            var callback = BuildCallbackUri(configuredProvider.Name, "login");
            var properties = signInManager.ConfigureExternalAuthenticationProperties(
                configuredProvider.Scheme,
                callback);

            return (IResult)Results.Challenge(properties, [configuredProvider.Scheme]);
        })
        .AllowAnonymous()
        .WithName("StartExternalLogin");

        group.MapGet("/{provider}/link", (
            string provider,
            System.Security.Claims.ClaimsPrincipal principal,
            OidcProviderRegistry providers,
            SignInManager<NegUser> signInManager,
            UserManager<NegUser> userManager) =>
        {
            if (!providers.TryGet(provider, out var configuredProvider))
            {
                return (IResult)Results.NotFound();
            }

            var userId = userManager.GetUserId(principal);
            if (string.IsNullOrWhiteSpace(userId))
            {
                return (IResult)Results.Unauthorized();
            }

            var callback = BuildCallbackUri(configuredProvider.Name, "link");
            var properties = signInManager.ConfigureExternalAuthenticationProperties(
                configuredProvider.Scheme,
                callback,
                userId);

            return (IResult)Results.Challenge(properties, [configuredProvider.Scheme]);
        })
        .RequireAuthorization()
        .WithName("StartExternalAccountLink");

        group.MapGet("/callback", CompleteExternalAuthentication)
            .AllowAnonymous()
            .WithName("CompleteExternalAuthentication");

        return endpoints;
    }

    private static async Task<IResult> CompleteExternalAuthentication(
        string? mode,
        string? provider,
        System.Security.Claims.ClaimsPrincipal principal,
        HttpContext httpContext,
        OidcProviderRegistry providers,
        SignInManager<NegUser> signInManager,
        UserManager<NegUser> userManager)
    {
        if (mode is not ("login" or "link") || string.IsNullOrWhiteSpace(provider)
            || !providers.TryGet(provider, out var configuredProvider))
        {
            return Results.BadRequest();
        }

        var currentUserId = userManager.GetUserId(principal);
        if (mode == "link" && string.IsNullOrWhiteSpace(currentUserId))
        {
            return Results.Unauthorized();
        }

        var externalInfo = await signInManager.GetExternalLoginInfoAsync(
            mode == "link" ? currentUserId : null);

        if (externalInfo is null || !string.Equals(
            externalInfo.LoginProvider,
            configuredProvider.Scheme,
            StringComparison.Ordinal))
        {
            await httpContext.SignOutAsync(IdentityConstants.ExternalScheme);
            return Results.Unauthorized();
        }

        try
        {
            if (mode == "link")
            {
                var user = await userManager.FindByIdAsync(currentUserId!);
                if (user is null)
                {
                    return Results.Unauthorized();
                }

                var result = await userManager.AddLoginAsync(
                    user,
                    new UserLoginInfo(
                        externalInfo.LoginProvider,
                        externalInfo.ProviderKey,
                        externalInfo.ProviderDisplayName));

                return result.Succeeded
                    ? Results.NoContent()
                    : Results.Conflict(new { error = "external_identity_already_linked" });
            }

            var signInResult = await signInManager.ExternalLoginSignInAsync(
                externalInfo.LoginProvider,
                externalInfo.ProviderKey,
                isPersistent: false,
                bypassTwoFactor: false);

            if (signInResult.Succeeded)
            {
                return Results.NoContent();
            }

            if (signInResult.IsLockedOut)
            {
                return Results.StatusCode(StatusCodes.Status423Locked);
            }

            if (signInResult.RequiresTwoFactor)
            {
                return Results.Accepted(value: new { requiresTwoFactor = true });
            }

            return Results.Conflict(new { error = "external_identity_not_linked" });
        }
        finally
        {
            await httpContext.SignOutAsync(IdentityConstants.ExternalScheme);
        }
    }

    private static string BuildCallbackUri(string provider, string mode) =>
        $"/api/v1/auth/external/callback?mode={mode}&provider={Uri.EscapeDataString(provider)}";
}
