namespace Neg.Api.Authorization;

public sealed class AuthorizationDecisionAudit
{
    public Guid Id { get; set; }
    public Guid? UserId { get; set; }
    public Guid? InstitutionId { get; set; }
    public Guid? ResourceId { get; set; }
    public string ResourceType { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string? PermissionKey { get; set; }
    public bool Allowed { get; set; }
    public string ReasonCode { get; set; } = string.Empty;
    public string? CorrelationId { get; set; }
    public DateTimeOffset EvaluatedAt { get; set; } = DateTimeOffset.UtcNow;
}
