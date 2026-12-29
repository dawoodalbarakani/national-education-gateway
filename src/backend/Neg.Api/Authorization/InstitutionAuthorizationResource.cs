namespace Neg.Api.Authorization;

public sealed record InstitutionAuthorizationResource(
    Guid InstitutionId,
    Guid? ResourceId,
    Guid? OwnerUserId,
    Guid? DepartmentId,
    int ClassificationLevel,
    string? CorrelationId = null);

public sealed record InstitutionAuthorizationDecision(
    bool Allowed,
    string ReasonCode,
    string? PermissionKey,
    DateTimeOffset EvaluatedAt);
