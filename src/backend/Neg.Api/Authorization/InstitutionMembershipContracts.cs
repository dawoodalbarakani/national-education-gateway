namespace Neg.Api.Authorization;

public sealed record CreateInstitutionMembershipRequest(
    Guid UserId,
    Guid? DepartmentId,
    int ClearanceLevel,
    DateTimeOffset? ValidFrom,
    DateTimeOffset? ExpiresAt);

public sealed record InstitutionMembershipTransitionRequest(string? Reason);

public sealed record InstitutionMembershipDto(
    Guid Id,
    Guid UserId,
    Guid InstitutionId,
    InstitutionMembershipStatus Status,
    Guid? DepartmentId,
    int ClearanceLevel,
    DateTimeOffset ValidFrom,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? RevokedAt);

public sealed record MembershipOperationResult<T>(
    int StatusCode,
    T? Data = default,
    string? ErrorCode = null)
{
    public bool Succeeded => StatusCode is >= 200 and < 300;
}
