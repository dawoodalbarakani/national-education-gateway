namespace Neg.Api.Authorization;

public enum InstitutionMembershipStatus
{
    Pending = 0,
    Active = 1,
    Suspended = 2,
    Revoked = 3
}

public sealed class InstitutionMembership
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid InstitutionId { get; set; }
    public InstitutionMembershipStatus Status { get; set; } = InstitutionMembershipStatus.Pending;
    public Guid? DepartmentId { get; set; }
    public int ClearanceLevel { get; set; }
    public DateTimeOffset ValidFrom { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public Guid? RevokedByUserId { get; set; }
}
