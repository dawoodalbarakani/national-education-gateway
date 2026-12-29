namespace Neg.Api.Connectors;

public enum ConnectorType
{
    StudentInformationSystem = 1,
    LearningManagementSystem = 2,
    EnterpriseResourcePlanning = 3,
    HumanResources = 4,
    IdentityProvider = 5,
    Finance = 6,
    Other = 7
}

public enum ConnectorStatus
{
    Draft = 1,
    Configured = 2,
    Enabled = 3,
    Disabled = 4,
    Retired = 5
}

public enum ConnectorHealthStatus
{
    Unknown = 0,
    Healthy = 1,
    Degraded = 2,
    Unhealthy = 3
}

public sealed class IntegrationConnector
{
    public Guid Id { get; set; }
    public Guid InstitutionId { get; set; }
    public string Key { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public ConnectorType Type { get; set; }
    public string Provider { get; set; } = string.Empty;
    public string ContractVersion { get; set; } = string.Empty;
    public string ProviderVersion { get; set; } = string.Empty;
    public string ConfigurationJson { get; set; } = "{}";
    public string? CredentialsReference { get; set; }
    public ConnectorStatus Status { get; set; } = ConnectorStatus.Draft;
    public Guid CreatedByUserId { get; set; }
    public Guid UpdatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}

public sealed class ConnectorHealthEvent
{
    public Guid Id { get; set; }
    public Guid ConnectorId { get; set; }
    public Guid InstitutionId { get; set; }
    public ConnectorHealthStatus Status { get; set; }
    public int? LatencyMs { get; set; }
    public string? ReasonCode { get; set; }
    public string? Details { get; set; }
    public Guid CheckedByUserId { get; set; }
    public DateTimeOffset CheckedAt { get; set; }
    public string? CorrelationId { get; set; }
}

public sealed class ConnectorAuditEvent
{
    public Guid Id { get; set; }
    public Guid ConnectorId { get; set; }
    public Guid InstitutionId { get; set; }
    public Guid ActorUserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string ReasonCode { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public string? CorrelationId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
}
