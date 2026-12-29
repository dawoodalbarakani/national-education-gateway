namespace Neg.Api.Federation;

public enum FederationPartnerStatus
{
    Active = 1,
    Suspended = 2
}

public enum FederationExchangeStatus
{
    Accepted = 1,
    Rejected = 2
}

public sealed class FederationPartner
{
    public Guid Id { get; set; }
    public Guid InstitutionId { get; set; }
    public string PartnerCode { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecretHash { get; set; } = string.Empty;
    public string AllowedScopes { get; set; } = string.Empty;
    public FederationPartnerStatus Status { get; set; } = FederationPartnerStatus.Active;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}

public sealed class FederationAccessToken
{
    public Guid Id { get; set; }
    public Guid PartnerId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public string Scopes { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public sealed class FederationExchangeRecord
{
    public Guid Id { get; set; }
    public Guid PartnerId { get; set; }
    public Guid PolicyId { get; set; }
    public Guid SourceInstitutionId { get; set; }
    public Guid DestinationInstitutionId { get; set; }
    public string ContractVersion { get; set; } = string.Empty;
    public string PayloadSchemaVersion { get; set; } = string.Empty;
    public string DataDomain { get; set; } = string.Empty;
    public string Purpose { get; set; } = string.Empty;
    public int Classification { get; set; }
    public int RetentionDays { get; set; }
    public string IdempotencyKey { get; set; } = string.Empty;
    public string PayloadHash { get; set; } = string.Empty;
    public string PayloadJson { get; set; } = "{}";
    public FederationExchangeStatus Status { get; set; } = FederationExchangeStatus.Accepted;
    public DateTimeOffset ReceivedAt { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
}

public sealed class FederationExchangeAuditEvent
{
    public Guid Id { get; set; }
    public Guid? ExchangeId { get; set; }
    public Guid PartnerId { get; set; }
    public Guid SourceInstitutionId { get; set; }
    public Guid DestinationInstitutionId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string ReasonCode { get; set; } = string.Empty;
    public string? CorrelationId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
}
