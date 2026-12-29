using System.Text.Json;

namespace Neg.Api.Connectors;

public sealed record CreateConnectorRequest(
    string Key,
    string DisplayName,
    ConnectorType Type,
    string Provider,
    string ContractVersion,
    string ProviderVersion);

public sealed record ConfigureConnectorRequest(
    JsonElement Configuration,
    string CredentialsReference,
    string Reason);

public sealed record ConnectorTransitionRequest(string Reason);

public sealed record RecordConnectorHealthRequest(
    ConnectorHealthStatus Status,
    int? LatencyMs,
    string? ReasonCode,
    string? Details);

public sealed record ConnectorDto(
    Guid Id,
    Guid InstitutionId,
    string Key,
    string DisplayName,
    ConnectorType Type,
    string Provider,
    string ContractVersion,
    string ProviderVersion,
    JsonElement Configuration,
    string? CredentialsReference,
    ConnectorStatus Status,
    ConnectorHealthStatus LatestHealthStatus,
    DateTimeOffset? LatestHealthAt,
    Guid Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record ConnectorHealthDto(
    Guid Id,
    Guid ConnectorId,
    ConnectorHealthStatus Status,
    int? LatencyMs,
    string? ReasonCode,
    string? Details,
    DateTimeOffset CheckedAt);

public sealed record ConnectorAuditDto(
    Guid Id,
    Guid ConnectorId,
    Guid ActorUserId,
    string Action,
    string ReasonCode,
    string? Reason,
    DateTimeOffset OccurredAt);

public sealed record ConnectorOperationResult<T>(int StatusCode, T? Data = default, string? ErrorCode = null);

public sealed record ConnectorContractCatalog(
    string CurrentContractVersion,
    string[] SupportedContractVersions,
    string[] SupportedSecretReferenceSchemes,
    int MaximumConfigurationBytes,
    int HealthFreshnessMinutes);
