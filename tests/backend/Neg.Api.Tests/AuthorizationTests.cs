using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Neg.Api.Authorization;
using Neg.Api.Identity;
using Neg.Api.Persistence;

namespace Neg.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class AuthorizationTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;

    public AuthorizationTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Active_member_with_scoped_role_and_matching_attributes_is_authorized_and_audited()
    {
        var fixture = await CreateFixtureAsync("documents:read:own");
        await using var scope = _factory.Services.CreateAsyncScope();
        var authorization = scope.ServiceProvider.GetRequiredService<IAuthorizationService>();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        var principal = CreatePrincipal(fixture.UserId);
        var resource = new InstitutionAuthorizationResource(
            fixture.InstitutionId,
            Guid.NewGuid(),
            fixture.UserId,
            fixture.DepartmentId,
            ClassificationLevel: 2,
            CorrelationId: "neg-authz-allow");

        var result = await authorization.AuthorizeAsync(
            principal,
            resource,
            new InstitutionPermissionRequirement("documents", "read"));

        Assert.True(result.Succeeded);
        var audit = await database.AuthorizationDecisionAudits
            .SingleAsync(entry => entry.CorrelationId == "neg-authz-allow");
        Assert.True(audit.Allowed);
        Assert.Equal("permission_granted", audit.ReasonCode);
        Assert.Equal(fixture.InstitutionId, audit.InstitutionId);
    }

    [Fact]
    public async Task User_can_hold_multiple_scoped_memberships_in_the_same_institution()
    {
        var fixture = await CreateFixtureAsync("documents:read:own");
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        var secondDepartmentId = Guid.NewGuid();
        var secondMembership = new InstitutionMembership
        {
            Id = Guid.NewGuid(),
            UserId = fixture.UserId,
            InstitutionId = fixture.InstitutionId,
            Status = InstitutionMembershipStatus.Active,
            DepartmentId = secondDepartmentId,
            ClearanceLevel = 2
        };
        var secondRole = new InstitutionRole
        {
            Id = Guid.NewGuid(),
            InstitutionId = fixture.InstitutionId,
            Key = "department-b-reader",
            Name = "Department B reader"
        };
        database.InstitutionMemberships.Add(secondMembership);
        database.InstitutionRoles.Add(secondRole);
        database.MembershipRoles.Add(new MembershipRole
        {
            MembershipId = secondMembership.Id,
            RoleId = secondRole.Id,
            InstitutionId = fixture.InstitutionId
        });
        database.RolePermissions.Add(new RolePermission
        {
            RoleId = secondRole.Id,
            InstitutionId = fixture.InstitutionId,
            Permission = "documents:read:any"
        });
        await database.SaveChangesAsync();

        var authorization = scope.ServiceProvider.GetRequiredService<IAuthorizationService>();
        var result = await authorization.AuthorizeAsync(
            CreatePrincipal(fixture.UserId),
            new InstitutionAuthorizationResource(
                fixture.InstitutionId, Guid.NewGuid(), Guid.NewGuid(), secondDepartmentId, 1),
            new InstitutionPermissionRequirement("documents", "read"));

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task Non_owner_without_any_scope_permission_is_denied_and_audited()
    {
        var fixture = await CreateFixtureAsync("documents:read:own");
        await using var scope = _factory.Services.CreateAsyncScope();
        var authorization = scope.ServiceProvider.GetRequiredService<IAuthorizationService>();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        var resource = new InstitutionAuthorizationResource(
            fixture.InstitutionId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            fixture.DepartmentId,
            ClassificationLevel: 1,
            CorrelationId: "neg-authz-non-owner");

        var result = await authorization.AuthorizeAsync(
            CreatePrincipal(fixture.UserId),
            resource,
            new InstitutionPermissionRequirement("documents", "read"));

        Assert.False(result.Succeeded);
        var audit = await database.AuthorizationDecisionAudits
            .SingleAsync(entry => entry.CorrelationId == "neg-authz-non-owner");
        Assert.False(audit.Allowed);
        Assert.Equal("permission_not_granted", audit.ReasonCode);
    }

    [Fact]
    public async Task Department_mismatch_and_insufficient_clearance_are_denied()
    {
        var fixture = await CreateFixtureAsync("documents:read:any");
        await using var scope = _factory.Services.CreateAsyncScope();
        var authorization = scope.ServiceProvider.GetRequiredService<IAuthorizationService>();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        var principal = CreatePrincipal(fixture.UserId);

        var wrongDepartment = await authorization.AuthorizeAsync(
            principal,
            new InstitutionAuthorizationResource(
                fixture.InstitutionId, Guid.NewGuid(), null, Guid.NewGuid(), 1, "neg-authz-department"),
            new InstitutionPermissionRequirement("documents", "read"));
        var highClassification = await authorization.AuthorizeAsync(
            principal,
            new InstitutionAuthorizationResource(
                fixture.InstitutionId, Guid.NewGuid(), null, fixture.DepartmentId, 3, "neg-authz-clearance"),
            new InstitutionPermissionRequirement("documents", "read"));

        Assert.False(wrongDepartment.Succeeded);
        Assert.False(highClassification.Succeeded);
        Assert.Equal(
            "department_scope_mismatch",
            (await database.AuthorizationDecisionAudits.SingleAsync(x => x.CorrelationId == "neg-authz-department")).ReasonCode);
        Assert.Equal(
            "insufficient_clearance",
            (await database.AuthorizationDecisionAudits.SingleAsync(x => x.CorrelationId == "neg-authz-clearance")).ReasonCode);
    }

    [Theory]
    [InlineData(InstitutionMembershipStatus.Suspended)]
    [InlineData(InstitutionMembershipStatus.Revoked)]
    public async Task Non_active_membership_cannot_authorize(InstitutionMembershipStatus status)
    {
        var fixture = await CreateFixtureAsync("documents:read:any", status: status);
        await using var scope = _factory.Services.CreateAsyncScope();
        var authorization = scope.ServiceProvider.GetRequiredService<IAuthorizationService>();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();

        var result = await authorization.AuthorizeAsync(
            CreatePrincipal(fixture.UserId),
            new InstitutionAuthorizationResource(
                fixture.InstitutionId, Guid.NewGuid(), null, fixture.DepartmentId, 0, $"neg-authz-{status}"),
            new InstitutionPermissionRequirement("documents", "read"));

        Assert.False(result.Succeeded);
        var audit = await database.AuthorizationDecisionAudits
            .SingleAsync(entry => entry.CorrelationId == $"neg-authz-{status}");
        Assert.Equal("no_active_institution_membership", audit.ReasonCode);
    }

    [Fact]
    public async Task Expired_membership_cannot_authorize()
    {
        var fixture = await CreateFixtureAsync(
            "documents:read:any",
            expiresAt: DateTimeOffset.UtcNow.AddMinutes(-1));
        await using var scope = _factory.Services.CreateAsyncScope();
        var authorization = scope.ServiceProvider.GetRequiredService<IAuthorizationService>();

        var result = await authorization.AuthorizeAsync(
            CreatePrincipal(fixture.UserId),
            new InstitutionAuthorizationResource(
                fixture.InstitutionId, Guid.NewGuid(), null, fixture.DepartmentId, 0),
            new InstitutionPermissionRequirement("documents", "read"));

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task Membership_in_one_institution_cannot_authorize_another_institution()
    {
        var fixture = await CreateFixtureAsync("documents:read:any");
        await using var scope = _factory.Services.CreateAsyncScope();
        var authorization = scope.ServiceProvider.GetRequiredService<IAuthorizationService>();

        var result = await authorization.AuthorizeAsync(
            CreatePrincipal(fixture.UserId),
            new InstitutionAuthorizationResource(
                Guid.NewGuid(), Guid.NewGuid(), null, fixture.DepartmentId, 0),
            new InstitutionPermissionRequirement("documents", "read"));

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task Unauthenticated_principal_is_denied_and_audited()
    {
        var fixture = await CreateFixtureAsync("documents:read:any");
        await using var scope = _factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IInstitutionAuthorizationService>();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        var resource = new InstitutionAuthorizationResource(
            fixture.InstitutionId, Guid.NewGuid(), null, fixture.DepartmentId, 0, "neg-authz-anonymous");

        var decision = await service.EvaluateAsync(
            new ClaimsPrincipal(new ClaimsIdentity()),
            resource,
            "documents",
            "read");

        Assert.False(decision.Allowed);
        Assert.Equal("unauthenticated", decision.ReasonCode);
        Assert.True(await database.AuthorizationDecisionAudits.AnyAsync(
            entry => entry.CorrelationId == "neg-authz-anonymous" && !entry.Allowed));
    }

    [Fact]
    public async Task Role_assignment_cannot_cross_institution_boundary()
    {
        var fixture = await CreateFixtureAsync("documents:read:any");
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        var foreignInstitutionId = Guid.NewGuid();
        var foreignRole = new InstitutionRole
        {
            Id = Guid.NewGuid(),
            InstitutionId = foreignInstitutionId,
            Key = "foreign-admin",
            Name = "Foreign administrator"
        };
        database.InstitutionRoles.Add(foreignRole);
        database.MembershipRoles.Add(new MembershipRole
        {
            MembershipId = fixture.MembershipId,
            RoleId = foreignRole.Id,
            InstitutionId = fixture.InstitutionId
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => database.SaveChangesAsync());
    }

    [Fact]
    public async Task Authorization_fails_closed_when_resource_context_is_not_trusted()
    {
        var fixture = await CreateFixtureAsync("documents:read:any");
        await using var scope = _factory.Services.CreateAsyncScope();
        var authorization = scope.ServiceProvider.GetRequiredService<IAuthorizationService>();

        var result = await authorization.AuthorizeAsync(
            CreatePrincipal(fixture.UserId),
            new object(),
            new InstitutionPermissionRequirement("documents", "read"));

        Assert.False(result.Succeeded);
    }

    private async Task<AuthorizationFixture> CreateFixtureAsync(
        string permission,
        InstitutionMembershipStatus status = InstitutionMembershipStatus.Active,
        DateTimeOffset? expiresAt = null)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        await database.Database.MigrateAsync();

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();
        var user = new NegUser
        {
            Id = Guid.NewGuid(),
            UserName = $"authz-{Guid.NewGuid():N}",
            Email = null
        };
        var creation = await userManager.CreateAsync(user, "Correct-Horse-Battery-42!");
        Assert.True(creation.Succeeded, string.Join("; ", creation.Errors.Select(error => error.Description)));

        var institutionId = Guid.NewGuid();
        var departmentId = Guid.NewGuid();
        var membership = new InstitutionMembership
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            InstitutionId = institutionId,
            Status = status,
            DepartmentId = departmentId,
            ClearanceLevel = 2,
            ExpiresAt = expiresAt
        };
        var role = new InstitutionRole
        {
            Id = Guid.NewGuid(),
            InstitutionId = institutionId,
            Key = "document-reader",
            Name = "Document reader"
        };

        database.InstitutionMemberships.Add(membership);
        database.InstitutionRoles.Add(role);
        database.MembershipRoles.Add(new MembershipRole
        {
            MembershipId = membership.Id,
            RoleId = role.Id,
            InstitutionId = institutionId
        });
        database.RolePermissions.Add(new RolePermission
        {
            RoleId = role.Id,
            InstitutionId = institutionId,
            Permission = permission
        });
        await database.SaveChangesAsync();

        return new AuthorizationFixture(user.Id, institutionId, departmentId, membership.Id);
    }

    private static ClaimsPrincipal CreatePrincipal(Guid userId) =>
        new(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId.ToString())],
            authenticationType: "test"));

    private sealed record AuthorizationFixture(
        Guid UserId,
        Guid InstitutionId,
        Guid DepartmentId,
        Guid MembershipId);
}
