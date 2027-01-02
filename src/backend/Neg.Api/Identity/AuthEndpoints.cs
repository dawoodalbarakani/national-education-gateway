using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Http;
using Neg.Api.Security;

namespace Neg.Api.Identity;

public static partial class AuthEndpoints
{
    private static readonly Regex ValidUsername = UsernamePattern();

    public static IEndpointRouteBuilder MapAuthenticationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/auth").WithTags("Authentication");

        group.MapPost("/register", async (
            RegisterRequest request,
            UserManager<NegUser> userManager,
            IConfiguration configuration) =>
        {
            if (!configuration.GetValue<bool>("Identity:AllowSelfRegistration"))
            {
                return (IResult)Results.NotFound();
            }

            var username = request.Username?.Trim();
            if (string.IsNullOrWhiteSpace(username) || !ValidUsername.IsMatch(username))
            {
                return (IResult)Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["username"] = ["Username must be 3-64 characters and contain only letters, digits, dot, underscore, or hyphen."]
                });
            }

            if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length > 256)
            {
                return (IResult)Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["password"] = ["Password is required and must not exceed 256 characters."]
                });
            }

            var user = new NegUser
            {
                Id = Guid.NewGuid(),
                UserName = username,
                Email = null,
                EmailConfirmed = false
            };

            var result = await userManager.CreateAsync(user, request.Password);
            if (!result.Succeeded)
            {
                return (IResult)Results.ValidationProblem(result.Errors
                    .GroupBy(error => error.Code)
                    .ToDictionary(grouping => grouping.Key, grouping => grouping.Select(error => error.Description).ToArray()));
            }

            return (IResult)Results.Created($"/api/v1/auth/users/{user.Id}", new { id = user.Id, username = user.UserName });
        })
        .WithName("RegisterUser")
        .Produces<RateLimitExceededResponse>(StatusCodes.Status429TooManyRequests);

        group.MapPost("/login", async (
            LoginRequest request,
            SignInManager<NegUser> signInManager,
            UserManager<NegUser> userManager,
            IConfiguration configuration) =>
        {
            if (string.IsNullOrWhiteSpace(request.Username)
                || !ValidUsername.IsMatch(request.Username.Trim())
                || string.IsNullOrWhiteSpace(request.Password)
                || request.Password.Length > 256)
            {
                return (IResult)Results.Unauthorized();
            }

            var user = await userManager.FindByNameAsync(request.Username.Trim());
            if (user is null) return (IResult)Results.Unauthorized();

            var privilegedRoles = configuration.GetSection("Identity:PrivilegedRoles").Get<string[]>()
                ?? ["PlatformAdministrator", "CountryAdministrator", "InstitutionAdministrator"];
            var userRoles = await userManager.GetRolesAsync(user);
            var privileged = userRoles.Intersect(privilegedRoles, StringComparer.OrdinalIgnoreCase).Any();

            var result = await signInManager.PasswordSignInAsync(
                user,
                request.Password,
                isPersistent: false,
                lockoutOnFailure: true);

            if (result.RequiresTwoFactor)
                return Results.Accepted(value: new { requiresTwoFactor = true });

            if (!result.Succeeded)
                return Results.Unauthorized();

            if (privileged && !await userManager.GetTwoFactorEnabledAsync(user))
                return Results.Accepted(value: new { requiresMfaEnrollment = true });

            return Results.NoContent();
        })
        .WithName("LoginWithUsername")
        .Produces<RateLimitExceededResponse>(StatusCodes.Status429TooManyRequests);

        group.MapPost("/logout", async (SignInManager<NegUser> signInManager) =>
        {
            await signInManager.SignOutAsync();
            return Results.NoContent();
        })
        .RequireAuthorization()
        .WithName("Logout");

        group.MapGet("/me", (ClaimsPrincipal principal) =>
        {
            var username = principal.Identity?.Name;
            return string.IsNullOrWhiteSpace(username)
                ? (IResult)Results.Unauthorized()
                : Results.Ok(new { username });
        })
        .RequireAuthorization()
        .WithName("GetCurrentUser");

        return endpoints;
    }

    [GeneratedRegex("^[A-Za-z0-9._-]{3,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex UsernamePattern();
}
