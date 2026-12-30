using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Persistence;

namespace Neg.Api.Identity;

public static partial class SetupEndpoints
{
    private const string AdministratorRole = "PlatformAdministrator";
    private static readonly string[] AdministrativeRoles =
    [
        "PlatformAdministrator",
        "CountryAdministrator",
        "InstitutionAdministrator"
    ];

    private static readonly Regex ValidUsername = UsernamePattern();

    public static IEndpointRouteBuilder MapSetupEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/system/setup").WithTags("Initial Setup");

        group.MapGet("/status", async (NegDbContext database, CancellationToken cancellationToken) =>
        {
            var completed = await HasAdministratorAsync(database, cancellationToken);
            return Results.Ok(new { setupRequired = !completed });
        })
        .AllowAnonymous()
        .WithName("GetInitialSetupStatus");

        group.MapPost("/", async (
            InitialAdministratorRequest request,
            NegDbContext database,
            UserManager<NegUser> users,
            RoleManager<IdentityRole<Guid>> roles,
            SignInManager<NegUser> signInManager,
            CancellationToken cancellationToken) =>
        {
            var username = request.Username?.Trim();
            if (string.IsNullOrWhiteSpace(username) || !ValidUsername.IsMatch(username))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["username"] = ["اسم المستخدم يجب أن يتكون من 3 إلى 64 حرفاً إنجليزياً أو رقماً أو . أو _ أو -."]
                });
            }

            if (string.IsNullOrWhiteSpace(request.Password))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["password"] = ["كلمة المرور مطلوبة."]
                });
            }

            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            await database.Database
                .SqlQueryRaw<int>("SELECT 1 AS \\"Value\\" FROM pg_advisory_xact_lock(742019, 1)")
                .SingleAsync(cancellationToken);

            if (await HasAdministratorAsync(database, cancellationToken))
            {
                await transaction.RollbackAsync(cancellationToken);
                return Results.Conflict(new { error = "initial_setup_already_completed" });
            }

            if (!await roles.RoleExistsAsync(AdministratorRole))
            {
                var roleResult = await roles.CreateAsync(new IdentityRole<Guid>(AdministratorRole));
                if (!roleResult.Succeeded)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return Results.Problem(
                        title: "تعذر إنشاء دور مدير المنصة.",
                        statusCode: StatusCodes.Status500InternalServerError);
                }
            }

            var administrator = new NegUser
            {
                Id = Guid.NewGuid(),
                UserName = username,
                Email = null,
                EmailConfirmed = false
            };

            var createResult = await users.CreateAsync(administrator, request.Password);
            if (!createResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Results.ValidationProblem(createResult.Errors
                    .GroupBy(error => error.Code)
                    .ToDictionary(
                        group => group.Key,
                        group => group.Select(error => error.Description).ToArray()));
            }

            var assignResult = await users.AddToRoleAsync(administrator, AdministratorRole);
            if (!assignResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Results.Problem(
                    title: "تعذر منح صلاحية مدير المنصة.",
                    statusCode: StatusCodes.Status500InternalServerError);
            }

            await transaction.CommitAsync(cancellationToken);
            await signInManager.SignInAsync(administrator, isPersistent: false);

            return Results.Created("/api/v1/auth/me", new
            {
                id = administrator.Id,
                username = administrator.UserName,
                requiresMfaEnrollment = true
            });
        })
        .AllowAnonymous()
        .WithName("CreateInitialAdministrator");

        return endpoints;
    }

    private static Task<bool> HasAdministratorAsync(
        NegDbContext database,
        CancellationToken cancellationToken) =>
        database.UserRoles
            .Join(database.Roles,
                userRole => userRole.RoleId,
                role => role.Id,
                (userRole, role) => new { userRole.UserId, role.NormalizedName })
            .AnyAsync(
                assignment => AdministrativeRoles
                    .Select(role => role.ToUpperInvariant())
                    .Contains(assignment.NormalizedName!),
                cancellationToken);

    [GeneratedRegex("^[A-Za-z0-9._-]{3,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex UsernamePattern();
}

public sealed record InitialAdministratorRequest(string Username, string Password);
