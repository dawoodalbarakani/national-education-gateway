using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Http;
using Neg.Api.Security;

namespace Neg.Api.Identity;

public static class MultiFactorAuthenticationEndpoints
{
    public static IEndpointRouteBuilder MapMultiFactorAuthenticationEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/auth").WithTags("Multi-factor Authentication");

        group.MapGet("/2fa/status", async (
            ClaimsPrincipal principal,
            UserManager<NegUser> users) =>
        {
            var user = await users.GetUserAsync(principal);
            if (user is null) return Results.Unauthorized();

            var recoveryCodes = await users.CountRecoveryCodesAsync(user);
            return Results.Ok(new
            {
                enabled = await users.GetTwoFactorEnabledAsync(user),
                authenticatorConfigured = !string.IsNullOrWhiteSpace(await users.GetAuthenticatorKeyAsync(user)),
                recoveryCodesRemaining = recoveryCodes
            });
        }).RequireAuthorization().WithName("GetTwoFactorStatus");

        group.MapPost("/2fa/authenticator-key", async (
            ClaimsPrincipal principal,
            UserManager<NegUser> users,
            SignInManager<NegUser> signInManager,
            IConfiguration configuration) =>
        {
            var user = await users.GetUserAsync(principal);
            if (user is null) return Results.Unauthorized();

            if (await users.GetTwoFactorEnabledAsync(user))
                return Results.Conflict(new { error = "mfa_already_enabled" });

            var key = await users.GetAuthenticatorKeyAsync(user);
            if (string.IsNullOrWhiteSpace(key))
            {
                var reset = await users.ResetAuthenticatorKeyAsync(user);
                if (!reset.Succeeded) return Results.Problem(statusCode: 500);
                await signInManager.RefreshSignInAsync(user);
                key = await users.GetAuthenticatorKeyAsync(user);
            }

            if (string.IsNullOrWhiteSpace(key)) return Results.Problem(statusCode: 500);

            var issuer = Uri.EscapeDataString(configuration["Identity:AuthenticatorIssuer"] ?? "National Education Gateway");
            var account = Uri.EscapeDataString(user.UserName ?? user.Id.ToString());
            var uri = $"otpauth://totp/{issuer}:{account}?secret={key}&issuer={issuer}&digits=6&period=30";

            return Results.Ok(new { sharedKey = key, authenticatorUri = uri });
        }).RequireAuthorization().WithName("BeginAuthenticatorEnrollment");

        group.MapPost("/2fa/enable", async (
            EnableTwoFactorRequest request,
            ClaimsPrincipal principal,
            UserManager<NegUser> users,
            SignInManager<NegUser> signInManager) =>
        {
            var user = await users.GetUserAsync(principal);
            if (user is null) return Results.Unauthorized();

            if (!IsValidAuthenticatorCode(request.Code)
                || !await users.VerifyTwoFactorTokenAsync(
                    user, TokenOptions.DefaultAuthenticatorProvider, NormalizeCode(request.Code)))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["code"] = ["The authenticator code is invalid."]
                });

            var enabled = await users.SetTwoFactorEnabledAsync(user, true);
            if (!enabled.Succeeded) return Results.Problem(statusCode: 500);

            var recoveryCodes = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
            if (recoveryCodes is null) return Results.Problem(statusCode: 500);

            await users.UpdateSecurityStampAsync(user);
            await signInManager.SignOutAsync();

            return Results.Ok(new { enabled = true, recoveryCodes });
        }).RequireAuthorization().WithName("EnableTwoFactor");

        group.MapPost("/2fa/disable", async (
            DisableTwoFactorRequest request,
            ClaimsPrincipal principal,
            UserManager<NegUser> users,
            SignInManager<NegUser> signInManager,
            IConfiguration configuration) =>
        {
            var user = await users.GetUserAsync(principal);
            if (user is null) return Results.Unauthorized();

            if (await IsPrivilegedAsync(user, users, configuration))
                return Results.Conflict(new { error = "mfa_required_for_privileged_account" });

            if (!IsValidAuthenticatorCode(request.Code)
                || !await users.VerifyTwoFactorTokenAsync(
                    user, TokenOptions.DefaultAuthenticatorProvider, NormalizeCode(request.Code)))
                return Results.Unauthorized();

            var disabled = await users.SetTwoFactorEnabledAsync(user, false);
            if (!disabled.Succeeded) return Results.Problem(statusCode: 500);

            await users.UpdateSecurityStampAsync(user);
            await signInManager.SignOutAsync();
            return Results.NoContent();
        }).RequireAuthorization().WithName("DisableTwoFactor");

        group.MapPost("/2fa/recovery-codes", async (
            RegenerateRecoveryCodesRequest request,
            ClaimsPrincipal principal,
            UserManager<NegUser> users) =>
        {
            var user = await users.GetUserAsync(principal);
            if (user is null) return Results.Unauthorized();
            if (!await users.GetTwoFactorEnabledAsync(user)) return Results.Conflict();

            if (!IsValidAuthenticatorCode(request.Code)
                || !await users.VerifyTwoFactorTokenAsync(
                    user, TokenOptions.DefaultAuthenticatorProvider, NormalizeCode(request.Code)))
                return Results.Unauthorized();

            var codes = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
            return codes is null
                ? Results.Problem(statusCode: 500)
                : Results.Ok(new { recoveryCodes = codes });
        }).RequireAuthorization().WithName("RegenerateTwoFactorRecoveryCodes");

        group.MapPost("/login/2fa", async (
            TwoFactorLoginRequest request,
            SignInManager<NegUser> signInManager) =>
        {
            if (!string.IsNullOrWhiteSpace(request.RecoveryCode))
            {
                if (!IsValidRecoveryCode(request.RecoveryCode)) return Results.Unauthorized();
                var recoveryResult = await signInManager.TwoFactorRecoveryCodeSignInAsync(
                    request.RecoveryCode.Trim());
                return recoveryResult.Succeeded
                    ? Results.NoContent()
                    : Results.Unauthorized();
            }

            if (!IsValidAuthenticatorCode(request.Code)) return Results.Unauthorized();

            var result = await signInManager.TwoFactorAuthenticatorSignInAsync(
                NormalizeCode(request.Code),
                isPersistent: false,
                rememberClient: false);

            return result.Succeeded ? Results.NoContent() : Results.Unauthorized();
        }).AllowAnonymous().WithName("CompleteTwoFactorLogin")
            .Produces<RateLimitExceededResponse>(StatusCodes.Status429TooManyRequests);

        group.MapPost("/sessions/revoke-all", async (
            ClaimsPrincipal principal,
            UserManager<NegUser> users,
            SignInManager<NegUser> signInManager) =>
        {
            var user = await users.GetUserAsync(principal);
            if (user is null) return Results.Unauthorized();

            var updated = await users.UpdateSecurityStampAsync(user);
            if (!updated.Succeeded) return Results.Problem(statusCode: 500);

            await signInManager.SignOutAsync();
            return Results.NoContent();
        }).RequireAuthorization().WithName("RevokeAllSessions");

        return endpoints;
    }

    private static string NormalizeCode(string? code) =>
        (code ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal);

    private static bool IsValidAuthenticatorCode(string? code)
    {
        var normalized = NormalizeCode(code);
        return normalized.Length == 6 && normalized.All(char.IsAsciiDigit);
    }

    private static bool IsValidRecoveryCode(string? code)
    {
        var normalized = code?.Trim();
        return normalized is { Length: >= 6 and <= 64 }
            && normalized.All(character => char.IsAsciiLetterOrDigit(character) || character == '-');
    }

    private static async Task<bool> IsPrivilegedAsync(
        NegUser user,
        UserManager<NegUser> users,
        IConfiguration configuration)
    {
        var privilegedRoles = configuration.GetSection("Identity:PrivilegedRoles").Get<string[]>()
            ?? ["PlatformAdministrator", "CountryAdministrator", "InstitutionAdministrator"];
        var roles = await users.GetRolesAsync(user);
        return roles.Intersect(privilegedRoles, StringComparer.OrdinalIgnoreCase).Any();
    }
}
