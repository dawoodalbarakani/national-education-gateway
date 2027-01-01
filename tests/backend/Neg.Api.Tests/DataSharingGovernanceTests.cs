using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Neg.Api.Authorization;
using Neg.Api.Identity;
using Neg.Api.Persistence;
using Neg.Api.Registry;

namespace Neg.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class DataSharingGovernanceTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;

    public DataSharingGovernanceTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Institution_sharing_is_denied_by_default_and_requires_owner_approval()
    {
        await EnsureDatabaseAsync();
        var userId = Guid.NewGuid();
        var recipientId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        await SeedGovernanceActorsAsync(userId, recipientId, ownerId);
        var actor = CreatePrincipal(userId);

        await using var scope = _factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IInstitutionDataSharingService>();

        var request = await service.CreateRequestAsync(actor, recipientId,
            new CreateDataSharingRequest(
                DataSharingScope.InstitutionToInstitution,
                ownerId,
                "student.enrollment",
                "student-transfer",
                DataClassification.Confidential,
                30,
                null,
                "Transfer a student's official enrollment record"),
            "neg017-test");
        Assert.Equal(201, request.StatusCode);
        Assert.Equal(DataSharingRequestStatus.PendingApproval, request.Data!.Status);

        var recipientCannotApprove = await service.ReviewRequestAsync(actor, recipientId, request.Data.Id, true,
            new ReviewDataSharingRequest("Recipient cannot approve the owner's policy"),
            "neg017-recipient-approval-attempt");
        Assert.Equal(403, recipientCannotApprove.StatusCode);

        var beforeApproval = await service.EvaluateAsync(actor, recipientId,
            new EvaluateDataSharingRequest(
                DataSharingScope.InstitutionToInstitution, ownerId, "student.enrollment",
                "student-transfer", DataClassification.Confidential, 30, null),
            "neg017-evaluate-before");
        Assert.False(beforeApproval.Data!.Allowed);
        Assert.Equal("no_active_sharing_policy", beforeApproval.Data.ReasonCode);

        var approved = await service.ReviewRequestAsync(actor, ownerId, request.Data.Id, true,
            new ReviewDataSharingRequest("Owner institution approves the limited transfer purpose"),
            "neg017-approve");
        Assert.Equal(200, approved.StatusCode);
        Assert.Equal(DataSharingRequestStatus.Approved, approved.Data!.Status);
        Assert.NotNull(approved.Data.PolicyId);

        var allowed = await service.EvaluateAsync(actor, recipientId,
            new EvaluateDataSharingRequest(
                DataSharingScope.InstitutionToInstitution, ownerId, "student.enrollment",
                "student-transfer", DataClassification.Confidential, 30, null),
            "neg017-evaluate-allowed");
        Assert.True(allowed.Data!.Allowed);
        Assert.Equal(approved.Data.PolicyId, allowed.Data.PolicyId);
        Assert.Equal(30, allowed.Data.MaximumRetentionDays);

        var wrongPurpose = await service.EvaluateAsync(actor, recipientId,
            new EvaluateDataSharingRequest(
                DataSharingScope.InstitutionToInstitution, ownerId, "student.enrollment",
                "marketing", DataClassification.Confidential, 30, null),
            "neg017-wrong-purpose");
        Assert.False(wrongPurpose.Data!.Allowed);

        var higherClassification = await service.EvaluateAsync(actor, recipientId,
            new EvaluateDataSharingRequest(
                DataSharingScope.InstitutionToInstitution, ownerId, "student.enrollment",
                "student-transfer", DataClassification.Restricted, 30, null),
            "neg017-higher-classification");
        Assert.False(higherClassification.Data!.Allowed);

        var excessiveRetention = await service.EvaluateAsync(actor, recipientId,
            new EvaluateDataSharingRequest(
                DataSharingScope.InstitutionToInstitution, ownerId, "student.enrollment",
                "student-transfer", DataClassification.Confidential, 31, null),
            "neg017-excessive-retention");
        Assert.False(excessiveRetention.Data!.Allowed);

        var revoked = await service.RevokePolicyAsync(actor, ownerId, approved.Data.PolicyId!.Value,
            new RevokeDataSharingPolicyRequest("Transfer agreement withdrawn by the data owner"),
            "neg017-revoke");
        Assert.Equal(200, revoked.StatusCode);
        Assert.Equal(DataSharingPolicyStatus.Revoked, revoked.Data!.Status);

        var afterRevocation = await service.EvaluateAsync(actor, recipientId,
            new EvaluateDataSharingRequest(
                DataSharingScope.InstitutionToInstitution, ownerId, "student.enrollment",
                "student-transfer", DataClassification.Confidential, 30, null),
            "neg017-evaluate-revoked");
        Assert.False(afterRevocation.Data!.Allowed);

        var deniedRequest = await service.CreateRequestAsync(actor, recipientId,
            new CreateDataSharingRequest(
                DataSharingScope.InstitutionToInstitution, ownerId, "student.attendance",
                "quality-assurance", DataClassification.Internal, 14, null,
                "Request attendance data for quality assurance"),
            "neg017-denied-request");
        Assert.Equal(201, deniedRequest.StatusCode);
        var denied = await service.ReviewRequestAsync(actor, ownerId, deniedRequest.Data!.Id, false,
            new ReviewDataSharingRequest("Owner declined this sharing purpose"),
            "neg017-deny");
        Assert.Equal(DataSharingRequestStatus.Denied, denied.Data!.Status);
        Assert.Null(denied.Data.PolicyId);
    }

    [Fact]
    public async Task National_aggregation_requires_approved_aggregate_domain_and_minimum_group_size()
    {
        await EnsureDatabaseAsync();
        var userId = Guid.NewGuid();
        var institutionId = Guid.NewGuid();
        await SeedGovernanceActorsAsync(userId, institutionId, institutionId);
        var actor = CreatePrincipal(userId);

        await using var scope = _factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IInstitutionDataSharingService>();

        var invalid = await service.CreateRequestAsync(actor, institutionId,
            new CreateDataSharingRequest(
                DataSharingScope.NationalAggregation, null, "student.records",
                "national-reporting", DataClassification.Confidential, 90, 20,
                "Attempt to aggregate identifiable student records"),
            "neg017-invalid-aggregation");
        Assert.Equal(400, invalid.StatusCode);

        var invalidEvaluation = await service.EvaluateAsync(actor, institutionId,
            new EvaluateDataSharingRequest(
                DataSharingScope.NationalAggregation, null, "student.records",
                "national-reporting", DataClassification.Confidential, 90, 20),
            "neg017-invalid-evaluation");
        Assert.Equal(400, invalidEvaluation.StatusCode);

        await using (var auditScope = _factory.Services.CreateAsyncScope())
        {
            var auditDatabase = auditScope.ServiceProvider.GetRequiredService<NegDbContext>();
            Assert.True(await auditDatabase.AuthorizationDecisionAudits.AnyAsync(item =>
                item.CorrelationId == "neg017-invalid-aggregation" && item.Allowed));
            Assert.True(await auditDatabase.AuthorizationDecisionAudits.AnyAsync(item =>
                item.CorrelationId == "neg017-invalid-evaluation" && item.Allowed));
        }

        var request = await service.CreateRequestAsync(actor, institutionId,
            new CreateDataSharingRequest(
                DataSharingScope.NationalAggregation, null, "national-aggregate.enrollment",
                "national-reporting", DataClassification.Internal, 365, 20,
                "Provide anonymized enrollment totals for national reporting"),
            "neg017-aggregate-request");
        Assert.Equal(201, request.StatusCode);

        var approved = await service.ReviewRequestAsync(actor, institutionId, request.Data!.Id, true,
            new ReviewDataSharingRequest("Approved for aggregate-only national reporting"),
            "neg017-aggregate-approve");
        Assert.Equal(200, approved.StatusCode);

        var allowed = await service.EvaluateAsync(actor, institutionId,
            new EvaluateDataSharingRequest(
                DataSharingScope.NationalAggregation, null, "national-aggregate.enrollment",
                "national-reporting", DataClassification.Internal, 365, 20),
            "neg017-aggregate-evaluate");
        Assert.True(allowed.Data!.Allowed);

        var tooSmall = await service.EvaluateAsync(actor, institutionId,
            new EvaluateDataSharingRequest(
                DataSharingScope.NationalAggregation, null, "national-aggregate.enrollment",
                "national-reporting", DataClassification.Internal, 365, 9),
            "neg017-aggregate-small-group");
        Assert.False(tooSmall.Data!.Allowed);
    }

    private async Task SeedGovernanceActorsAsync(Guid userId, Guid recipientId, Guid ownerId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        database.Users.Add(new NegUser
        {
            Id = userId,
            UserName = $"sharing-user-{Guid.NewGuid():N}",
            NormalizedUserName = $"SHARING-USER-{Guid.NewGuid():N}",
            CreatedAt = now
        });

        foreach (var institutionId in new[] { recipientId, ownerId }.Distinct())
        {
            var ministry = new MinistryAuthority
            {
                Id = Guid.NewGuid(), Code = $"MOE-{Guid.NewGuid():N}"[..16],
                Name = "Ministry of Education", Status = RegistryStatus.Active,
                ValidFrom = today, CreatedAt = now, UpdatedAt = now, Version = Guid.NewGuid()
            };
            var type = new EducationalInstitutionType
            {
                Id = Guid.NewGuid(), Key = $"SCHOOL_{Guid.NewGuid():N}"[..16],
                Name = "School", CreatedAt = now
            };
            database.MinistryAuthorities.Add(ministry);
            database.EducationalInstitutionTypes.Add(type);
            database.EducationalInstitutions.Add(new EducationalInstitution
            {
                Id = institutionId,
                Code = $"SCH-{Guid.NewGuid():N}"[..16],
                OfficialName = "Data Sharing Test Institution",
                DisplayName = "Sharing Test Institution",
                InstitutionTypeId = type.Id,
                MinistryAuthorityId = ministry.Id,
                OwnershipType = InstitutionOwnershipType.Public,
                OwnerName = "Ministry of Education",
                Status = RegistryStatus.Active,
                ValidFrom = today,
                CreatedAt = now,
                UpdatedAt = now,
                Version = Guid.NewGuid()
            });

            var membershipId = Guid.NewGuid();
            var roleId = Guid.NewGuid();
            database.InstitutionMemberships.Add(new InstitutionMembership
            {
                Id = membershipId,
                UserId = userId,
                InstitutionId = institutionId,
                Status = InstitutionMembershipStatus.Active,
                ClearanceLevel = 4,
                ValidFrom = now.AddMinutes(-1),
                CreatedAt = now,
                UpdatedAt = now
            });
            database.InstitutionRoles.Add(new InstitutionRole
            {
                Id = roleId,
                InstitutionId = institutionId,
                Key = "data-governance-admin",
                Name = "Data Governance Administrator",
                CreatedAt = now
            });
            database.MembershipRoles.Add(new MembershipRole
            {
                MembershipId = membershipId,
                RoleId = roleId,
                InstitutionId = institutionId
            });
            var permissions = institutionId == ownerId
                ? new[]
                {
                    "data-sharing:request:any",
                    "data-sharing:approve:any",
                    "data-sharing:deny:any",
                    "data-sharing:revoke:any",
                    "data-sharing:evaluate:any",
                    "data-sharing:read:any"
                }
                : new[]
                {
                    "data-sharing:request:any",
                    "data-sharing:evaluate:any",
                    "data-sharing:read:any"
                };
            foreach (var permission in permissions)
            {
                database.RolePermissions.Add(new RolePermission
                {
                    RoleId = roleId,
                    InstitutionId = institutionId,
                    Permission = permission
                });
            }
        }

        await database.SaveChangesAsync();
    }

    private static ClaimsPrincipal CreatePrincipal(Guid userId) =>
        new(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId.ToString("D"))],
            authenticationType: "integration-test"));

    private async Task EnsureDatabaseAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        await database.Database.MigrateAsync();
    }
}
