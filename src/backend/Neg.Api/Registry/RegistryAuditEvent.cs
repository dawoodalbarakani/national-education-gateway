namespace Neg.Api.Registry;

public sealed class RegistryAuditEvent
{
    public Guid Id { get; set; }
    public string RecordType { get; set; } = string.Empty;
    public string RecordId { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public Guid ActorUserId { get; set; }
    public Guid? PreviousParentId { get; set; }
    public Guid? NewParentId { get; set; }
    public string? RelatedRecordId { get; set; }
    public RegistryStatus? PreviousStatus { get; set; }
    public RegistryStatus? NewStatus { get; set; }
    public string ReasonCode { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public string? CorrelationId { get; set; }
    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
}
