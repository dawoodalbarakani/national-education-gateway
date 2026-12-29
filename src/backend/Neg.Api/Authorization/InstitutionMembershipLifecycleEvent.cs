namespace Neg.Api.Authorization;

public sealed class InstitutionMembershipLifecycleEvent
{
    public Guid Id { get; set; }
    public Guid MembershipId { get; set; }
    public Guid InstitutionId { get; set; }
    public Guid ActorUserId { get; set; }
    public InstitutionMembershipStatus? PreviousStatus { get; set; }
    public InstitutionMembershipStatus NewStatus { get; set; }
    public string EventType { get; set; } = string.Empty;
    public string ReasonCode { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public string? CorrelationId { get; set; }
    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
}
