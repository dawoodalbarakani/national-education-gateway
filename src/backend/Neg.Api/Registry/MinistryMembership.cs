namespace Neg.Api.Registry;

public enum MinistryMembershipStatus { Pending = 0, Active = 1, Suspended = 2, Revoked = 3 }

public enum MinistryPortalRole { MinistryViewer = 1, MinistryDataSteward = 2, MinistryAdministrator = 3 }

public sealed class MinistryMembership
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid MinistryAuthorityId { get; set; }
    public MinistryPortalRole Role { get; set; } = MinistryPortalRole.MinistryViewer;
    public MinistryMembershipStatus Status { get; set; } = MinistryMembershipStatus.Pending;
    public DateTimeOffset ValidFrom { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
