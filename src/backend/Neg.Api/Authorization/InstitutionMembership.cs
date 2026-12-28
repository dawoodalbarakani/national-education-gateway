namespace Neg.Api.Authorization;

public enum InstitutionMembershipStatus
{
    Active = 1,
    Suspended = 2,
    Revoked = 3
}

public sealed class InstitutionMembership
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid InstitutionId { get; set; }
    public InstitutionMembershipStatus Status { get; set; } = InstitutionMembershipStatus.Active;
    public Guid? DepartmentId { get; set; }
    public int ClearanceLevel { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExpiresAt { get; set; }
}
