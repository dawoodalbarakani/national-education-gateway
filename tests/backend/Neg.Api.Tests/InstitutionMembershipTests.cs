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
public sealed class InstitutionMembershipTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;

    public InstitutionMembershipTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Membership_is_created_pending_and_requires_authorized_activation()
    {
        var fixture = await CreateManagerFixtureAsync();
        await using var scope = _factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IInstitutionMembershipService>();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();

        var created = await service.CreateAsync(
            CreatePrincipal(fixture.ManagerId),
            fixture.InstitutionId,
            new CreateInstitutionMembershipRequest(
                fixture.TargetUserId,
                fixture.DepartmentId,
                2,
                DateTimeOffset.UtcNow.AddMinutes(-1),
                null),
            "neg-membership-create");

        Assert.Equal(201, created.StatusCode);
        Assert.NotNull(created.Data);
        Assert.Equal(InstitutionMembershipStatus.Pending, created.Data.Status);

        var targetRole = new InstitutionRole
        {
            Id = Guid.NewGuid(),
            InstitutionId = fixture.InstitutionId,
            Key = "target-document-reader",
            Name = "Target document reader"
        };
        database.InstitutionRoles.Add(targetRole);
        database.MembershipRoles.Add(new MembershipRole
        {
            MembershipId = created.Data.Id,
            RoleId = targetRole.Id,
            InstitutionId = fixture.InstitutionId
        });
        database.RolePermissions.Add(new RolePermission
        {
            RoleId = targetRole.Id,
            InstitutionId = fixture.InstitutionId,
            Permission = "documents:read:any"
        });
        await database.SaveChangesAsync();

        Assert.False(await CanTargetReadAsync(scope.ServiceProvider, fixture, created.Data.Id));

        var activated = await service.TransitionAsync(
            CreatePrincipal(fixture.ManagerId),
            fixture.InstitutionId,
            created.Data.Id,
            InstitutionMembershipStatus.Active,
            null,
            "neg-membership-activate");

        Assert.Equal(200, activated.StatusCode);
        Assert.Equal(InstitutionMembershipStatus.Active, activated.Data!.Status);
        Assert.True(await CanTargetReadAsync(scope.ServiceProvider, fixture, created.Data.Id));

        var events = await database.InstitutionMembershipLifecycleEvents
            .Where(entry => entry.MembershipId == created.Data.Id)
            .OrderBy(entry => entry.OccurredAt)
            .ToListAsync();

        Assert.Collection(
            events,
            createdEvent =>
            {
                Assert.Null(createdEvent.PreviousStatus);
                Assert.Equal(InstitutionMembershipStatus.Pending, createdEvent.NewStatus);
                Assert.Equal("created", createdEvent.EventType);
            },
            activatedEvent =>
            {
                Assert.Equal(InstitutionMembershipStatus.Pending, activatedEvent.PreviousStatus);
                Assert.Equal(InstitutionMembershipStatus.Active, activatedEvent.NewStatus);
                Assert.Equal(fixture.ManagerId, activatedEvent.ActorUserId);
            });
    }

    [Fact]
    public async Task Suspension_revocation_and_reactivation_follow_lifecycle_rules()
    {
        var fixture = await CreateManagerFixtureAsync();
        await using var scope = _factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IInstitutionMembershipService>();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();

        var created = await CreateTargetMembershipAsync(scope.ServiceProvider, service, fixture);
        var membershipId = created.Id;

        var activated = await service.TransitionAsync(
            CreatePrincipal(fixture.ManagerId), fixture.InstitutionId, membershipId,
            InstitutionMembershipStatus.Active, null, "neg-life-activate");
        Assert.Equal(200, activated.StatusCode);

        var suspended = await service.TransitionAsync(
            CreatePrincipal(fixture.ManagerId), fixture.InstitutionId, membershipId,
            InstitutionMembershipStatus.Suspended, "temporary review", "neg-life-suspend");
        Assert.Equal(200, suspended.StatusCode);
        Assert.False(await CanTargetReadAsync(scope.ServiceProvider, fixture, membershipId));

        var reactivated = await service.TransitionAsync(
            CreatePrincipal(fixture.ManagerId), fixture.InstitutionId, membershipId,
            InstitutionMembershipStatus.Active, "review completed", "neg-life-reactivate");
        Assert.Equal(200, reactivated.StatusCode);
        Assert.True(await CanTargetReadAsync(scope.ServiceProvider, fixture, membershipId));

        var revoked = await service.TransitionAsync(
            CreatePrincipal(fixture.ManagerId), fixture.InstitutionId, membershipId,
            InstitutionMembershipStatus.Revoked, "affiliation ended", "neg-life-revoke");
        Assert.Equal(200, revoked.StatusCode);
        Assert.False(await CanTargetReadAsync(scope.ServiceProvider, fixture, membershipId));

        var cannotReactivate = await service.TransitionAsync(
            CreatePrincipal(fixture.ManagerId), fixture.InstitutionId, membershipId,
            InstitutionMembershipStatus.Active, null, "neg-life-terminal");
        Assert.Equal(409, cannotReactivate.StatusCode);

        var persisted = await database.InstitutionMemberships
            .SingleAsync(entry => entry.Id == membershipId && entry.InstitutionId == fixture.InstitutionId);
        Assert.Equal(InstitutionMembershipStatus.Revoked, persisted.Status);
        Assert.NotNull(persisted.RevokedAt);
        Assert.Equal(fixture.ManagerId, persisted.RevokedByUserId);

        var lifecycle = await database.InstitutionMembershipLifecycleEvents
            .Where(entry => entry.MembershipId == membershipId)
            .OrderBy(entry => entry.OccurredAt)
            .Select(entry => entry.NewStatus)
            .ToListAsync();
        Assert.Equal(
            [
                InstitutionMembershipStatus.Pending,
                InstitutionMembershipStatus.Active,
                InstitutionMembershipStatus.Suspended,
                InstitutionMembershipStatus.Active,
                InstitutionMembershipStatus.Revoked
            ],
            lifecycle);
    }

    [Fact]
    public async Task Membership_lookup_is_bound_to_the_route_institution()
    {
        var fixture = await CreateManagerFixtureAsync();
        await using var scope = _factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IInstitutionMembershipService>();
        var created = await CreateTargetMembershipAsync(scope.ServiceProvider, service, fixture);

        var result = await service.GetAsync(
            CreatePrincipal(fixture.ManagerId),
            Guid.NewGuid(),
            created.Id,
            "neg-membership-cross-tenant");

        Assert.Equal(404, result.StatusCode);
        Assert.Equal("membership_not_found", result.ErrorCode);
    }

    [Fact]
    public async Task Membership_management_requires_institution_scoped_permission()
    {
        var fixture = await CreateManagerFixtureAsync(grantManagementPermissions: false);
        await using var scope = _factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IInstitutionMembershipService>();

        var result = await service.CreateAsync(
            CreatePrincipal(fixture.ManagerId),
            fixture.InstitutionId,
            new CreateInstitutionMembershipRequest(
                fixture.TargetUserId, fixture.DepartmentId, 1, null, null),
            "neg-membership-denied");

        Assert.Equal(403, result.StatusCode);
        Assert.Equal("membership_create_forbidden", result.ErrorCode);
    }

    [Fact]
    public async Task User_cannot_create_or_administer_their_own_membership()
    {
        var fixture = await CreateManagerFixtureAsync();
        await using var scope = _factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IInstitutionMembershipService>();

        var createSelf = await service.CreateAsync(
            CreatePrincipal(fixture.ManagerId),
            fixture.InstitutionId,
            new CreateInstitutionMembershipRequest(
                fixture.ManagerId, null, 0, null, null),
            "neg-membership-self-create");

        var selfTransition = await service.TransitionAsync(
            CreatePrincipal(fixture.ManagerId),
            fixture.InstitutionId,
            fixture.ManagerMembershipId,
            InstitutionMembershipStatus.Suspended,
            "self suspension",
            "neg-membership-self-transition");

        Assert.Equal(403, createSelf.StatusCode);
        Assert.Equal(403, selfTransition.StatusCode);
    }

    [Fact]
    public async Task Suspension_and_revocation_require_a_reason()
    {
        var fixture = await CreateManagerFixtureAsync();
        await using var scope = _factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IInstitutionMembershipService>();
        var created = await CreateTargetMembershipAsync(scope.ServiceProvider, service, fixture);

        await service.TransitionAsync(
            CreatePrincipal(fixture.ManagerId), fixture.InstitutionId, created.Id,
            InstitutionMembershipStatus.Active, null, "neg-reason-activate");

        var suspend = await service.TransitionAsync(
            CreatePrincipal(fixture.ManagerId), fixture.InstitutionId, created.Id,
            InstitutionMembershipStatus.Suspended, null, "neg-reason-suspend");
        var revoke = await service.TransitionAsync(
            CreatePrincipal(fixture.ManagerId), fixture.InstitutionId, created.Id,
            InstitutionMembershipStatus.Revoked, "   ", "neg-reason-revoke");

        Assert.Equal(400, suspend.StatusCode);
        Assert.Equal("membership_transition_reason_required", suspend.ErrorCode);
        Assert.Equal(400, revoke.StatusCode);
    }

    [Fact]
    public async Task Duplicate_non_revoked_membership_scope_is_rejected()
    {
        var fixture = await CreateManagerFixtureAsync();
        await using var scope = _factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IInstitutionMembershipService>();
        var request = new CreateInstitutionMembershipRequest(
            fixture.TargetUserId, fixture.DepartmentId, 1, null, null);

        var first = await service.CreateAsync(
            CreatePrincipal(fixture.ManagerId), fixture.InstitutionId, request, "neg-duplicate-one");
        var second = await service.CreateAsync(
            CreatePrincipal(fixture.ManagerId), fixture.InstitutionId, request, "neg-duplicate-two");

        Assert.Equal(201, first.StatusCode);
        Assert.Equal(409, second.StatusCode);
        Assert.Equal("membership_scope_already_exists", second.ErrorCode);
    }

    [Fact]
    public async Task Future_valid_from_date_prevents_authorization_after_activation()
    {
        var fixture = await CreateManagerFixtureAsync();
        await using var scope = _factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IInstitutionMembershipService>();
        var future = DateTimeOffset.UtcNow.AddHours(2);

        var created = await service.CreateAsync(
            CreatePrincipal(fixture.ManagerId),
            fixture.InstitutionId,
            new CreateInstitutionMembershipRequest(
                fixture.TargetUserId, fixture.DepartmentId, 2, future, null),
            "neg-membership-future");

        Assert.Equal(201, created.StatusCode);
        var role = new InstitutionRole
        {
            Id = Guid.NewGuid(),
            InstitutionId = fixture.InstitutionId,
            Key = "future-reader",
            Name = "Future reader"
        };
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        database.InstitutionRoles.Add(role);
        database.MembershipRoles.Add(new MembershipRole
        {
            MembershipId = created.Data!.Id,
            RoleId = role.Id,
            InstitutionId = fixture.InstitutionId
        });
        database.RolePermissions.Add(new RolePermission
        {
            RoleId = role.Id,
            InstitutionId = fixture.InstitutionId,
            Permission = "documents:read:any"
        });
        await database.SaveChangesAsync();

        var activated = await service.TransitionAsync(
            CreatePrincipal(fixture.ManagerId), fixture.InstitutionId, created.Data.Id,
            InstitutionMembershipStatus.Active, null, "neg-membership-future-activate");
        Assert.Equal(200, activated.StatusCode);
        Assert.False(await CanTargetReadAsync(scope.ServiceProvider, fixture, created.Data.Id));
    }

    private async Task<InstitutionMembershipDto> CreateTargetMembershipAsync(
        IServiceProvider services,
        IInstitutionMembershipService service,
        ManagerFixture fixture)
    {
        var result = await service.CreateAsync(
            CreatePrincipal(fixture.ManagerId),
            fixture.InstitutionId,
            new CreateInstitutionMembershipRequest(
                fixture.TargetUserId, fixture.DepartmentId, 2, null, null),
            "neg-membership-target-create");

        Assert.Equal(201, result.StatusCode);
        Assert.NotNull(result.Data);

        var database = services.GetRequiredService<NegDbContext>();
        var role = new InstitutionRole
        {
            Id = Guid.NewGuid(),
            InstitutionId = fixture.InstitutionId,
            Key = $"target-reader-{Guid.NewGuid():N}",
            Name = "Target reader"
        };
        database.InstitutionRoles.Add(role);
        database.MembershipRoles.Add(new MembershipRole
        {
            MembershipId = result.Data.Id,
            RoleId = role.Id,
            InstitutionId = fixture.InstitutionId
        });
        database.RolePermissions.Add(new RolePermission
        {
            RoleId = role.Id,
            InstitutionId = fixture.InstitutionId,
            Permission = "documents:read:any"
        });
        await database.SaveChangesAsync();

        return result.Data;
    }

    private static async Task<bool> CanTargetReadAsync(
        IServiceProvider services,
        ManagerFixture fixture,
        Guid membershipId)
    {
        var database = services.GetRequiredService<NegDbContext>();
        var membership = await database.InstitutionMemberships
            .AsNoTracking()
            .SingleAsync(entry => entry.Id == membershipId);
        var authorization = services.GetRequiredService<IAuthorizationService>();
        var result = await authorization.AuthorizeAsync(
            CreatePrincipal(fixture.TargetUserId),
            new InstitutionAuthorizationResource(
                fixture.InstitutionId,
                membership.Id,
                fixture.TargetUserId,
                membership.DepartmentId,
                1),
            new InstitutionPermissionRequirement("documents", "read"));
        return result.Succeeded;
    }

    private async Task<ManagerFixture> CreateManagerFixtureAsync(bool grantManagementPermissions = true)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        await database.Database.MigrateAsync();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();

        var manager = new NegUser
        {
            Id = Guid.NewGuid(),
            UserName = $"membership-manager-{Guid.NewGuid():N}",
            Email = null
        };
        var target = new NegUser
        {
            Id = Guid.NewGuid(),
            UserName = $"membership-target-{Guid.NewGuid():N}",
            Email = null
        };
        var managerCreated = await userManager.CreateAsync(manager, "Correct-Horse-Battery-42!");
        var targetCreated = await userManager.CreateAsync(target, "Correct-Horse-Battery-42!");
        Assert.True(managerCreated.Succeeded);
        Assert.True(targetCreated.Succeeded);

        var institutionId = Guid.NewGuid();
        var managerMembership = new InstitutionMembership
        {
            Id = Guid.NewGuid(),
            UserId = manager.Id,
            InstitutionId = institutionId,
            Status = InstitutionMembershipStatus.Active,
            DepartmentId = null,
            ClearanceLevel = 4,
            ValidFrom = DateTimeOffset.UtcNow.AddMinutes(-1)
        };
        var role = new InstitutionRole
        {
            Id = Guid.NewGuid(),
            InstitutionId = institutionId,
            Key = "membership-manager",
            Name = "Membership manager"
        };
        database.InstitutionMemberships.Add(managerMembership);
        database.InstitutionRoles.Add(role);
        database.MembershipRoles.Add(new MembershipRole
        {
            MembershipId = managerMembership.Id,
            RoleId = role.Id,
            InstitutionId = institutionId
        });

        string[] permissions = grantManagementPermissions
            ? [
                "memberships:create:any",
                "memberships:read:any",
                "memberships:activate:any",
                "memberships:suspend:any",
                "memberships:revoke:any"
            ]
            : ["memberships:read:any"];

        foreach (var permission in permissions)
        {
            database.RolePermissions.Add(new RolePermission
            {
                RoleId = role.Id,
                InstitutionId = institutionId,
                Permission = permission
            });
        }

        await database.SaveChangesAsync();

        return new ManagerFixture(
            manager.Id,
            target.Id,
            institutionId,
            Guid.NewGuid(),
            managerMembership.Id);
    }

    private static ClaimsPrincipal CreatePrincipal(Guid userId) =>
        new(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId.ToString())],
            authenticationType: "test"));

    private sealed record ManagerFixture(
        Guid ManagerId,
        Guid TargetUserId,
        Guid InstitutionId,
        Guid DepartmentId,
        Guid ManagerMembershipId);
}
