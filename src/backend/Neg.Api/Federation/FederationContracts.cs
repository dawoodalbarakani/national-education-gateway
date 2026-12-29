using System.Text.Json;

namespace Neg.Api.Federation;

public sealed record CreateFederationPartnerRequest(
    Guid InstitutionId,
    string PartnerCode,
    string DisplayName,
    string[] Scopes);

public sealed record FederationPartnerDto(
    Guid Id,
    Guid InstitutionId,
    string PartnerCode,
    string DisplayName,
    string ClientId,
    string[] Scopes,
    FederationPartnerStatus Status,
    DateTimeOffset CreatedAt);

public sealed record FederationPartnerSecretDto(
    FederationPartnerDto Partner,
    string ClientSecret);

public sealed record FederationTokenRequest(string ClientId, string ClientSecret);

public sealed record FederationTokenResponse(
    string AccessToken,
    string TokenType,
    int ExpiresIn,
    string[] Scopes);

public sealed record FederationExchangeRequest(
    Guid SourceInstitutionId,
    string DataDomain,
    string Purpose,
    int Classification,
    int RetentionDays,
    string PayloadSchemaVersion,
    string IdempotencyKey,
    JsonElement Payload);

public sealed record FederationExchangeReceipt(
    Guid ExchangeId,
    string Status,
    DateTimeOffset ReceivedAt,
    string PayloadHash,
    string ContractVersion);

public sealed record FederationExchangeDto(
    Guid ExchangeId,
    string Status,
    string ContractVersion,
    Guid SourceInstitutionId,
    Guid DestinationInstitutionId,
    string DataDomain,
    string Purpose,
    int Classification,
    int RetentionDays,
    string PayloadSchemaVersion,
    string PayloadHash,
    JsonElement Payload,
    DateTimeOffset ReceivedAt);

public sealed record FederationContractCatalog(
    string CurrentVersion,
    string[] SupportedVersions,
    string DeprecationPolicy,
    FederationPayloadContract[] PayloadContracts);

public sealed record FederationPayloadContract(
    string DataDomain,
    string SchemaVersion,
    string ClassificationRequirement,
    string Description);

public sealed record FederationOperationResult<T>(int StatusCode, T? Data = default, string? ErrorCode = null);
