namespace Neg.Api.Registry;

public enum DataClassification
{
    Public = 1,
    Internal = 2,
    Confidential = 3,
    Restricted = 4
}

public enum DataSharingScope
{
    InstitutionToInstitution = 1,
    NationalAggregation = 2
}

public enum DataSharingRequestStatus
{
    PendingApproval = 1,
    Approved = 2,
    Denied = 3,
    Expired = 4
}

public enum DataSharingPolicyStatus
{
    Active = 1,
    Revoked = 2,
    Expired = 3
}

public sealed class InstitutionDataSharingPolicy
{
    public Guid Id { get; set; }
    public Guid OwnerInstitutionId { get; set; }
    public Guid? RecipientInstitutionId { get; set; }
    public DataSharingScope Scope { get; set; }
    public string DataDomain { get; set; } = string.Empty;
    public string Purpose { get; set; } = string.Empty;
    public DataClassification MaximumClassification { get; set; }
    public int RetentionDays { get; set; }
    public int? MinimumAggregationGroupSize { get; set; }
    public DataSharingPolicyStatus Status { get; set; } = DataSharingPolicyStatus.Active;
    public DateOnly ValidFrom { get; set; }
    public DateOnly? ValidTo { get; set; }
    public Guid ApprovedByUserId { get; set; }
    public DateTimeOffset ApprovedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public Guid? RevokedByUserId { get; set; }
    public string? RevocationReason { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}

public sealed class DataSharingRequest
{
    public Guid Id { get; set; }
    public Guid RequesterInstitutionId { get; set; }
    public Guid OwnerInstitutionId { get; set; }
    public Guid? RecipientInstitutionId { get; set; }
    public DataSharingScope Scope { get; set; }
    public string DataDomain { get; set; } = string.Empty;
    public string Purpose { get; set; } = string.Empty;
    public DataClassification RequestedClassification { get; set; }
    public int RequestedRetentionDays { get; set; }
    public int? AggregationGroupSize { get; set; }
    public DataSharingRequestStatus Status { get; set; } = DataSharingRequestStatus.PendingApproval;
    public string Reason { get; set; } = string.Empty;
    public Guid RequestedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? DecisionReason { get; set; }
    public Guid? PolicyId { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}

public sealed class DataSharingAuditEvent
{
    public Guid Id { get; set; }
    public Guid? RequestId { get; set; }
    public Guid? PolicyId { get; set; }
    public Guid OwnerInstitutionId { get; set; }
    public Guid? RecipientInstitutionId { get; set; }
    public DataSharingScope Scope { get; set; }
    public Guid ActorUserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string ReasonCode { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public string? CorrelationId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
}
