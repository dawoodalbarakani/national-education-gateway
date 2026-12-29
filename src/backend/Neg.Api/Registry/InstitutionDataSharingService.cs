using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Authorization;
using Neg.Api.Persistence;

namespace Neg.Api.Registry;

public sealed partial class InstitutionDataSharingService(
    NegDbContext database,
    IInstitutionAuthorizationService authorizationService,
    IHttpContextAccessor httpContextAccessor,
    IInstitutionTenantContext tenantContext) : IInstitutionDataSharingService
{
    private static readonly Regex KeyPattern = KeyRegex();

    public async Task<DataSharingOperationResult<DataSharingRequestDto>> CreateRequestAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        CreateDataSharingRequest request,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        var actorId = GetActorId(actor);
        if (actorId is null) return Failure<DataSharingRequestDto>(StatusCodes.Status401Unauthorized, "unauthenticated");
        if (institutionId == Guid.Empty || !TenantMatches(actor, institutionId))
            return Failure<DataSharingRequestDto>(StatusCodes.Status404NotFound, "tenant_context_mismatch");
        if (!ValidRequest(request))
            return Failure<DataSharingRequestDto>(StatusCodes.Status400BadRequest, "invalid_data_sharing_request");
        if (!await IsAuthorizedAsync(actor, institutionId, null, "request", (int)request.Classification, correlationId, cancellationToken))
            return Failure<DataSharingRequestDto>(StatusCodes.Status403Forbidden, "data_sharing_request_forbidden");

        var ownerId = request.Scope == DataSharingScope.NationalAggregation
            ? institutionId
            : request.OwnerInstitutionId!.Value;
        var recipientId = request.Scope == DataSharingScope.InstitutionToInstitution
            ? institutionId
            : (Guid?)null;

        if (request.Scope == DataSharingScope.InstitutionToInstitution)
        {
            if (ownerId == institutionId || request.AggregationGroupSize is not null)
                return Failure<DataSharingRequestDto>(StatusCodes.Status400BadRequest, "invalid_institution_sharing_scope");
            if (!await IsActiveInstitutionAsync(ownerId, cancellationToken))
                return Failure<DataSharingRequestDto>(StatusCodes.Status404NotFound, "owner_institution_not_found_or_active");
        }
        else if (request.Scope == DataSharingScope.NationalAggregation)
        {
            if (request.OwnerInstitutionId is not null && request.OwnerInstitutionId != institutionId)
                return Failure<DataSharingRequestDto>(StatusCodes.Status400BadRequest, "aggregation_owner_must_be_requester");
            if (!IsValidAggregation(request.DataDomain, request.Purpose, request.Classification, request.AggregationGroupSize))
                return Failure<DataSharingRequestDto>(StatusCodes.Status400BadRequest, "national_aggregation_constraints_not_met");
        }
        else
        {
            return Failure<DataSharingRequestDto>(StatusCodes.Status400BadRequest, "unsupported_data_sharing_scope");
        }

        var now = DateTimeOffset.UtcNow;
        var entity = new DataSharingRequest
        {
            Id = Guid.NewGuid(),
            RequesterInstitutionId = institutionId,
            OwnerInstitutionId = ownerId,
            RecipientInstitutionId = recipientId,
            Scope = request.Scope,
            DataDomain = request.DataDomain.Trim().ToLowerInvariant(),
            Purpose = request.Purpose.Trim().ToLowerInvariant(),
            RequestedClassification = request.Classification,
            RequestedRetentionDays = request.RetentionDays,
            AggregationGroupSize = request.AggregationGroupSize,
            Status = DataSharingRequestStatus.PendingApproval,
            Reason = request.Reason.Trim(),
            RequestedByUserId = actorId.Value,
            CreatedAt = now,
            UpdatedAt = now,
            Version = Guid.NewGuid()
        };
        database.DataSharingRequests.Add(entity);
        database.DataSharingAuditEvents.Add(CreateAudit(
            entity, actorId.Value, "requested", "sharing_request_created",
            request.Reason, null, correlationId, now));
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return Failure<DataSharingRequestDto>(StatusCodes.Status409Conflict, "data_sharing_request_conflict");
        }

        return Success(ToDto(entity), StatusCodes.Status201Created);
    }

    public async Task<DataSharingOperationResult<IReadOnlyList<DataSharingRequestDto>>> ListRequestsAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        if (GetActorId(actor) is null)
            return Failure<IReadOnlyList<DataSharingRequestDto>>(StatusCodes.Status401Unauthorized, "unauthenticated");
        if (institutionId == Guid.Empty || !TenantMatches(actor, institutionId))
            return Failure<IReadOnlyList<DataSharingRequestDto>>(StatusCodes.Status404NotFound, "tenant_context_mismatch");
        if (!await IsAuthorizedAsync(actor, institutionId, null, "read", 0, correlationId, cancellationToken))
            return Failure<IReadOnlyList<DataSharingRequestDto>>(StatusCodes.Status403Forbidden, "data_sharing_read_forbidden");

        var requests = await database.DataSharingRequests.AsNoTracking()
            .Where(item => item.RequesterInstitutionId == institutionId || item.OwnerInstitutionId == institutionId)
            .OrderByDescending(item => item.CreatedAt)
            .Take(100)
            .ToListAsync(cancellationToken);
        return Success<IReadOnlyList<DataSharingRequestDto>>(requests.Select(ToDto).ToArray(), StatusCodes.Status200OK);
    }

    public async Task<DataSharingOperationResult<DataSharingRequestDto>> ReviewRequestAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        Guid requestId,
        bool approve,
        ReviewDataSharingRequest request,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        var actorId = GetActorId(actor);
        if (actorId is null) return Failure<DataSharingRequestDto>(StatusCodes.Status401Unauthorized, "unauthenticated");
        if (institutionId == Guid.Empty || !TenantMatches(actor, institutionId))
            return Failure<DataSharingRequestDto>(StatusCodes.Status404NotFound, "tenant_context_mismatch");
        if (requestId == Guid.Empty || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 256)
            return Failure<DataSharingRequestDto>(StatusCodes.Status400BadRequest, "review_reason_required");

        var action = approve ? "approve" : "deny";
        if (!await IsAuthorizedAsync(actor, institutionId, requestId, action, 0, correlationId, cancellationToken))
            return Failure<DataSharingRequestDto>(StatusCodes.Status403Forbidden, "data_sharing_review_forbidden");

        var entity = await database.DataSharingRequests
            .SingleOrDefaultAsync(item => item.Id == requestId && item.OwnerInstitutionId == institutionId, cancellationToken);
        if (entity is null) return Failure<DataSharingRequestDto>(StatusCodes.Status404NotFound, "data_sharing_request_not_found");
        if (entity.Status != DataSharingRequestStatus.PendingApproval)
            return Failure<DataSharingRequestDto>(StatusCodes.Status409Conflict, "data_sharing_request_not_pending");
        if (approve && entity.RecipientInstitutionId is Guid recipientId
            && !await IsActiveInstitutionAsync(recipientId, cancellationToken))
            return Failure<DataSharingRequestDto>(StatusCodes.Status409Conflict, "recipient_institution_not_active");

        var now = DateTimeOffset.UtcNow;
        if (approve)
        {
            var policy = new InstitutionDataSharingPolicy
            {
                Id = Guid.NewGuid(),
                OwnerInstitutionId = entity.OwnerInstitutionId,
                RecipientInstitutionId = entity.RecipientInstitutionId,
                Scope = entity.Scope,
                DataDomain = entity.DataDomain,
                Purpose = entity.Purpose,
                MaximumClassification = entity.RequestedClassification,
                RetentionDays = entity.RequestedRetentionDays,
                MinimumAggregationGroupSize = entity.AggregationGroupSize,
                Status = DataSharingPolicyStatus.Active,
                ValidFrom = DateOnly.FromDateTime(now.UtcDateTime),
                ApprovedByUserId = actorId.Value,
                ApprovedAt = now,
                CreatedAt = now,
                Version = Guid.NewGuid()
            };
            database.InstitutionDataSharingPolicies.Add(policy);
            entity.PolicyId = policy.Id;
        }

        entity.Status = approve ? DataSharingRequestStatus.Approved : DataSharingRequestStatus.Denied;
        entity.ReviewedByUserId = actorId.Value;
        entity.ReviewedAt = now;
        entity.DecisionReason = request.Reason.Trim();
        entity.UpdatedAt = now;
        entity.Version = Guid.NewGuid();
        database.DataSharingAuditEvents.Add(CreateAudit(
            entity, actorId.Value, approve ? "approved" : "denied",
            approve ? "sharing_request_approved" : "sharing_request_denied",
            request.Reason, entity.PolicyId, correlationId, now));

        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Failure<DataSharingRequestDto>(StatusCodes.Status409Conflict, "data_sharing_request_changed");
        }
        catch (DbUpdateException)
        {
            return Failure<DataSharingRequestDto>(StatusCodes.Status409Conflict, "data_sharing_review_conflict");
        }

        return Success(ToDto(entity), StatusCodes.Status200OK);
    }

    public async Task<DataSharingOperationResult<DataSharingPolicyDto>> RevokePolicyAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        Guid policyId,
        RevokeDataSharingPolicyRequest request,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        var actorId = GetActorId(actor);
        if (actorId is null) return Failure<DataSharingPolicyDto>(StatusCodes.Status401Unauthorized, "unauthenticated");
        if (institutionId == Guid.Empty || !TenantMatches(actor, institutionId))
            return Failure<DataSharingPolicyDto>(StatusCodes.Status404NotFound, "tenant_context_mismatch");
        if (policyId == Guid.Empty || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 256)
            return Failure<DataSharingPolicyDto>(StatusCodes.Status400BadRequest, "revocation_reason_required");
        if (!await IsAuthorizedAsync(actor, institutionId, policyId, "revoke", 0, correlationId, cancellationToken))
            return Failure<DataSharingPolicyDto>(StatusCodes.Status403Forbidden, "data_sharing_revoke_forbidden");

        var policy = await database.InstitutionDataSharingPolicies
            .SingleOrDefaultAsync(item => item.Id == policyId && item.OwnerInstitutionId == institutionId, cancellationToken);
        if (policy is null) return Failure<DataSharingPolicyDto>(StatusCodes.Status404NotFound, "data_sharing_policy_not_found");
        if (policy.Status != DataSharingPolicyStatus.Active)
            return Failure<DataSharingPolicyDto>(StatusCodes.Status409Conflict, "data_sharing_policy_not_active");

        var now = DateTimeOffset.UtcNow;
        policy.Status = DataSharingPolicyStatus.Revoked;
        policy.RevokedAt = now;
        policy.RevokedByUserId = actorId.Value;
        policy.RevocationReason = request.Reason.Trim();
        policy.Version = Guid.NewGuid();
        database.DataSharingAuditEvents.Add(new DataSharingAuditEvent
        {
            Id = Guid.NewGuid(),
            OwnerInstitutionId = policy.OwnerInstitutionId,
            RecipientInstitutionId = policy.RecipientInstitutionId,
            Scope = policy.Scope,
            PolicyId = policy.Id,
            ActorUserId = actorId.Value,
            Action = "revoked",
            ReasonCode = "sharing_policy_revoked",
            Reason = request.Reason.Trim(),
            CorrelationId = Limit(correlationId, 64),
            OccurredAt = now
        });
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Failure<DataSharingPolicyDto>(StatusCodes.Status409Conflict, "data_sharing_policy_changed");
        }

        return Success(ToDto(policy), StatusCodes.Status200OK);
    }

    public async Task<DataSharingOperationResult<DataSharingDecisionDto>> EvaluateAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        EvaluateDataSharingRequest request,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        var actorId = GetActorId(actor);
        if (actorId is null) return Failure<DataSharingDecisionDto>(StatusCodes.Status401Unauthorized, "unauthenticated");
        if (institutionId == Guid.Empty || !TenantMatches(actor, institutionId))
            return Failure<DataSharingDecisionDto>(StatusCodes.Status404NotFound, "tenant_context_mismatch");
        if (!ValidEvaluation(request))
            return Failure<DataSharingDecisionDto>(StatusCodes.Status400BadRequest, "invalid_data_sharing_evaluation");
        if (!await IsAuthorizedAsync(actor, institutionId, null, "evaluate", (int)request.Classification, correlationId, cancellationToken))
            return Failure<DataSharingDecisionDto>(StatusCodes.Status403Forbidden, "data_sharing_evaluation_forbidden");

        var ownerId = request.Scope == DataSharingScope.NationalAggregation
            ? institutionId
            : request.OwnerInstitutionId!.Value;
        var recipientId = request.Scope == DataSharingScope.InstitutionToInstitution
            ? institutionId
            : (Guid?)null;
        if (request.Scope == DataSharingScope.InstitutionToInstitution && ownerId == institutionId)
            return Failure<DataSharingDecisionDto>(StatusCodes.Status400BadRequest, "owner_and_recipient_must_differ");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var query = database.InstitutionDataSharingPolicies.AsNoTracking()
            .Where(policy => policy.OwnerInstitutionId == ownerId
                && policy.RecipientInstitutionId == recipientId
                && policy.Scope == request.Scope
                && policy.DataDomain == request.DataDomain.Trim().ToLowerInvariant()
                && policy.Purpose == request.Purpose.Trim().ToLowerInvariant()
                && policy.Status == DataSharingPolicyStatus.Active
                && policy.ValidFrom <= today
                && (policy.ValidTo == null || policy.ValidTo >= today)
                && (int)policy.MaximumClassification >= (int)request.Classification
                && policy.RetentionDays >= request.RetentionDays);

        if (request.Scope == DataSharingScope.NationalAggregation)
        {
            query = query.Where(policy => policy.MinimumAggregationGroupSize != null
                && policy.MinimumAggregationGroupSize <= request.AggregationGroupSize);
        }

        var ownerIsActive = await IsActiveInstitutionAsync(ownerId, cancellationToken);
        var policy = ownerIsActive
            ? await query.OrderByDescending(item => item.ApprovedAt).FirstOrDefaultAsync(cancellationToken)
            : null;
        var allowed = policy is not null;
        var reasonCode = allowed
            ? "active_policy_match"
            : ownerIsActive ? "no_active_sharing_policy" : "owner_institution_not_active";
        var now = DateTimeOffset.UtcNow;
        database.DataSharingAuditEvents.Add(new DataSharingAuditEvent
        {
            Id = Guid.NewGuid(),
            OwnerInstitutionId = ownerId,
            RecipientInstitutionId = recipientId,
            Scope = request.Scope,
            PolicyId = policy?.Id,
            ActorUserId = actorId.Value,
            Action = "evaluated",
            ReasonCode = allowed ? "sharing_allowed" : "sharing_denied",
            Reason = reasonCode,
            CorrelationId = Limit(correlationId, 64),
            OccurredAt = now
        });
        await database.SaveChangesAsync(cancellationToken);

        return Success(new DataSharingDecisionDto(
            allowed, reasonCode, policy?.Id, policy?.RetentionDays), StatusCodes.Status200OK);
    }

    private async Task<bool> IsAuthorizedAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        Guid? resourceId,
        string action,
        int classification,
        string? correlationId,
        CancellationToken cancellationToken)
    {
        var decision = await authorizationService.EvaluateAsync(
            actor,
            new InstitutionAuthorizationResource(institutionId, resourceId, null, null, classification, correlationId),
            "data-sharing",
            action,
            cancellationToken);
        return decision.Allowed;
    }

    private async Task<bool> IsActiveInstitutionAsync(Guid institutionId, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return await database.EducationalInstitutions.AsNoTracking().AnyAsync(institution =>
            institution.Id == institutionId
            && institution.Status == RegistryStatus.Active
            && institution.ValidFrom <= today
            && (institution.ValidTo == null || institution.ValidTo >= today), cancellationToken);
    }

    private bool TenantMatches(ClaimsPrincipal principal, Guid institutionId)
    {
        if (httpContextAccessor.HttpContext is null) return true;
        var actorId = GetActorId(principal);
        return actorId is not null && tenantContext.IsResolved
            && tenantContext.InstitutionId == institutionId && tenantContext.UserId == actorId;
    }

    private static bool ValidRequest(CreateDataSharingRequest request)
    {
        if (!Enum.IsDefined(request.Scope) || !Enum.IsDefined(request.Classification)
            || !KeyPattern.IsMatch(request.DataDomain?.Trim().ToLowerInvariant() ?? string.Empty)
            || !KeyPattern.IsMatch(request.Purpose?.Trim().ToLowerInvariant() ?? string.Empty)
            || request.RetentionDays is < 1 or > 3650
            || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 256)
            return false;

        return request.Scope switch
        {
            DataSharingScope.InstitutionToInstitution => request.OwnerInstitutionId.HasValue
                && request.OwnerInstitutionId != Guid.Empty && request.AggregationGroupSize is null,
            DataSharingScope.NationalAggregation => request.AggregationGroupSize is >= 10
                && IsValidAggregation(request.DataDomain, request.Purpose, request.Classification, request.AggregationGroupSize),
            _ => false
        };
    }

    private static bool ValidEvaluation(EvaluateDataSharingRequest request)
    {
        if (!Enum.IsDefined(request.Scope) || !Enum.IsDefined(request.Classification)
            || !KeyPattern.IsMatch(request.DataDomain?.Trim().ToLowerInvariant() ?? string.Empty)
            || !KeyPattern.IsMatch(request.Purpose?.Trim().ToLowerInvariant() ?? string.Empty)
            || request.RetentionDays is < 1 or > 3650)
            return false;

        return request.Scope switch
        {
            DataSharingScope.InstitutionToInstitution => request.OwnerInstitutionId.HasValue
                && request.OwnerInstitutionId != Guid.Empty && request.AggregationGroupSize is null,
            DataSharingScope.NationalAggregation => request.OwnerInstitutionId is null
                && request.AggregationGroupSize is >= 10
                && IsValidAggregation(request.DataDomain, request.Purpose, request.Classification, request.AggregationGroupSize),
            _ => false
        };
    }

    private static bool IsValidAggregation(
        string? domain, string? purpose, DataClassification classification, int? groupSize)
    {
        if (string.IsNullOrWhiteSpace(domain) || string.IsNullOrWhiteSpace(purpose)) return false;
        return domain.Trim().StartsWith("national-aggregate.", StringComparison.OrdinalIgnoreCase)
            && purpose.Trim().ToLowerInvariant() is "national-reporting" or "quality-assurance"
            && classification <= DataClassification.Internal
            && groupSize is >= 10;
    }

    private static DataSharingAuditEvent CreateAudit(
        DataSharingRequest request,
        Guid actorId,
        string action,
        string reasonCode,
        string reason,
        Guid? policyId,
        string? correlationId,
        DateTimeOffset occurredAt) => new()
    {
        Id = Guid.NewGuid(),
        RequestId = request.Id,
        PolicyId = policyId,
        OwnerInstitutionId = request.OwnerInstitutionId,
        RecipientInstitutionId = request.RecipientInstitutionId,
        Scope = request.Scope,
        ActorUserId = actorId,
        Action = action,
        ReasonCode = reasonCode,
        Reason = reason.Trim(),
        CorrelationId = Limit(correlationId, 64),
        OccurredAt = occurredAt
    };

    private static DataSharingRequestDto ToDto(DataSharingRequest request) => new(
        request.Id, request.RequesterInstitutionId, request.OwnerInstitutionId,
        request.RecipientInstitutionId, request.Scope, request.DataDomain, request.Purpose,
        request.RequestedClassification, request.RequestedRetentionDays, request.AggregationGroupSize,
        request.Status, request.PolicyId, request.CreatedAt, request.Reason);

    private static DataSharingPolicyDto ToDto(InstitutionDataSharingPolicy policy) => new(
        policy.Id, policy.OwnerInstitutionId, policy.RecipientInstitutionId, policy.Scope,
        policy.DataDomain, policy.Purpose, policy.MaximumClassification, policy.RetentionDays,
        policy.MinimumAggregationGroupSize, policy.Status, policy.ValidFrom, policy.ValidTo, policy.Version);

    private static Guid? GetActorId(ClaimsPrincipal actor) =>
        actor.Identity?.IsAuthenticated == true
        && Guid.TryParse(actor.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private static string? Limit(string? value, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : value[..Math.Min(value.Length, maxLength)];

    private static DataSharingOperationResult<T> Success<T>(T data, int statusCode) =>
        new(statusCode, data);

    private static DataSharingOperationResult<T> Failure<T>(int statusCode, string errorCode) =>
        new(statusCode, default, errorCode);

    [GeneratedRegex("^[a-z][a-z0-9.-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyRegex();
}
