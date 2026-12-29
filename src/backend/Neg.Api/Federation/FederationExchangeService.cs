using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Authorization;
using Neg.Api.Persistence;
using Neg.Api.Registry;

namespace Neg.Api.Federation;

public sealed partial class FederationExchangeService(
    NegDbContext database,
    IFederationContext federationContext,
    IInstitutionTenantContext tenantContext) : IFederationExchangeService
{
    private const string CurrentContractVersion = "1.0";
    private static readonly Regex DomainPattern = DomainRegex();
    private static readonly Regex IdempotencyPattern = IdempotencyRegex();

    public async Task<FederationOperationResult<FederationExchangeReceipt>> SubmitAsync(
        FederationExchangeRequest request,
        string contractVersion,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        if (!federationContext.IsAuthenticated || !tenantContext.IsResolved
            || federationContext.InstitutionId != tenantContext.InstitutionId
            || federationContext.PartnerId != tenantContext.UserId)
            return Failure<FederationExchangeReceipt>(401, "federation_identity_not_resolved");
        if (!federationContext.HasScope("exchange:submit"))
            return Failure<FederationExchangeReceipt>(403, "federation_scope_missing");
        if (!string.Equals(contractVersion, CurrentContractVersion, StringComparison.Ordinal))
            return Failure<FederationExchangeReceipt>(426, "unsupported_contract_version");
        if (!ValidEnvelope(request))
            return Failure<FederationExchangeReceipt>(400, "invalid_federation_exchange_envelope");

        var destinationId = federationContext.InstitutionId!.Value;
        if (request.SourceInstitutionId == destinationId)
            return Failure<FederationExchangeReceipt>(400, "source_and_destination_must_differ");

        var source = await database.EducationalInstitutions.AsNoTracking()
            .SingleOrDefaultAsync(institution => institution.Id == request.SourceInstitutionId, cancellationToken);
        if (source is null || !IsActive(source))
            return Failure<FederationExchangeReceipt>(404, "source_institution_not_found_or_active");
        var destination = await database.EducationalInstitutions.AsNoTracking()
            .SingleOrDefaultAsync(institution => institution.Id == destinationId, cancellationToken);
        if (destination is null || !IsActive(destination))
            return Failure<FederationExchangeReceipt>(404, "destination_institution_not_found_or_active");

        var schemaError = ValidatePayload(request, source.Code, destination.Code);
        if (schemaError is not null)
            return Failure<FederationExchangeReceipt>(422, schemaError);

        var payloadJson = request.Payload.GetRawText();
        var payloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payloadJson)));
        var existing = await database.FederationExchangeRecords.AsNoTracking()
            .SingleOrDefaultAsync(record => record.PartnerId == federationContext.PartnerId
                && record.IdempotencyKey == request.IdempotencyKey, cancellationToken);
        if (existing is not null)
        {
            if (!string.Equals(existing.PayloadHash, payloadHash, StringComparison.Ordinal)
                || existing.SourceInstitutionId != request.SourceInstitutionId
                || existing.DataDomain != request.DataDomain
                || existing.Purpose != request.Purpose
                || existing.Classification != request.Classification
                || existing.RetentionDays != request.RetentionDays
                || existing.PayloadSchemaVersion != request.PayloadSchemaVersion)
                return Failure<FederationExchangeReceipt>(409, "idempotency_key_reused_with_different_request");
            return Success(ToReceipt(existing), 200);
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var policy = await database.InstitutionDataSharingPolicies.AsNoTracking()
            .Where(item => item.OwnerInstitutionId == request.SourceInstitutionId
                && item.RecipientInstitutionId == destinationId
                && item.Scope == DataSharingScope.InstitutionToInstitution
                && item.DataDomain == request.DataDomain
                && item.Purpose == request.Purpose
                && item.Status == DataSharingPolicyStatus.Active
                && item.ValidFrom <= today
                && (item.ValidTo == null || item.ValidTo >= today)
                && (int)item.MaximumClassification >= request.Classification
                && item.RetentionDays >= request.RetentionDays)
            .OrderByDescending(item => item.ApprovedAt)
            .FirstOrDefaultAsync(cancellationToken);

        var now = DateTimeOffset.UtcNow;
        if (policy is null)
        {
            database.FederationExchangeAuditEvents.Add(new FederationExchangeAuditEvent
            {
                Id = Guid.NewGuid(),
                PartnerId = federationContext.PartnerId!.Value,
                SourceInstitutionId = request.SourceInstitutionId,
                DestinationInstitutionId = destinationId,
                Action = "denied",
                ReasonCode = "no_active_sharing_policy",
                CorrelationId = Limit(correlationId, 64),
                OccurredAt = now
            });
            AddDecisionAudit(request.SourceInstitutionId, destinationId, null,
                "denied", "no_active_sharing_policy", "No active owner-approved policy matched the exchange.", correlationId, now);
            await database.SaveChangesAsync(cancellationToken);
            return Failure<FederationExchangeReceipt>(403, "no_active_sharing_policy");
        }

        var exchange = new FederationExchangeRecord
        {
            Id = Guid.NewGuid(),
            PartnerId = federationContext.PartnerId!.Value,
            PolicyId = policy.Id,
            SourceInstitutionId = request.SourceInstitutionId,
            DestinationInstitutionId = destinationId,
            ContractVersion = CurrentContractVersion,
            PayloadSchemaVersion = request.PayloadSchemaVersion,
            DataDomain = request.DataDomain,
            Purpose = request.Purpose,
            Classification = request.Classification,
            RetentionDays = request.RetentionDays,
            IdempotencyKey = request.IdempotencyKey,
            PayloadHash = payloadHash,
            PayloadJson = payloadJson,
            Status = FederationExchangeStatus.Accepted,
            ReceivedAt = now,
            CorrelationId = Limit(correlationId, 64) ?? Guid.NewGuid().ToString("N")
        };
        database.FederationExchangeRecords.Add(exchange);
        database.FederationExchangeAuditEvents.Add(new FederationExchangeAuditEvent
        {
            Id = Guid.NewGuid(),
            ExchangeId = exchange.Id,
            PartnerId = federationContext.PartnerId.Value,
            SourceInstitutionId = request.SourceInstitutionId,
            DestinationInstitutionId = destinationId,
            Action = "accepted",
            ReasonCode = "approved_policy_and_schema_match",
            CorrelationId = Limit(correlationId, 64),
            OccurredAt = now
        });
        AddDecisionAudit(request.SourceInstitutionId, destinationId, policy.Id,
            "exchange-accepted", "federation_exchange_accepted",
            "Exchange accepted under an active sharing policy and validated payload contract.", correlationId, now);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return Failure<FederationExchangeReceipt>(409, "federation_exchange_conflict");
        }

        return Success(ToReceipt(exchange), 202);
    }

    public async Task<FederationOperationResult<FederationExchangeDto>> GetAsync(
        Guid exchangeId,
        CancellationToken cancellationToken = default)
    {
        if (!federationContext.IsAuthenticated || !tenantContext.IsResolved
            || federationContext.InstitutionId != tenantContext.InstitutionId
            || federationContext.PartnerId != tenantContext.UserId)
            return Failure<FederationExchangeDto>(401, "federation_identity_not_resolved");
        if (!federationContext.HasScope("exchange:read"))
            return Failure<FederationExchangeDto>(403, "federation_scope_missing");

        var exchange = await database.FederationExchangeRecords.AsNoTracking()
            .SingleOrDefaultAsync(record => record.Id == exchangeId
                && record.PartnerId == federationContext.PartnerId
                && record.DestinationInstitutionId == federationContext.InstitutionId,
                cancellationToken);
        if (exchange is null)
            return Failure<FederationExchangeDto>(404, "federation_exchange_not_found");

        var now = DateTimeOffset.UtcNow;
        if (exchange.ReceivedAt.AddDays(exchange.RetentionDays) <= now)
        {
            AddExchangeAudit(exchange, "read-denied", "federation_payload_retention_expired", now);
            AddDecisionAudit(exchange.SourceInstitutionId, exchange.DestinationInstitutionId, exchange.PolicyId,
                "read-denied", "federation_payload_retention_expired", "Approved retention period has elapsed.",
                exchange.CorrelationId, now);
            await database.SaveChangesAsync(cancellationToken);
            return Failure<FederationExchangeDto>(410, "federation_payload_retention_expired");
        }

        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var sourceIsActive = await database.EducationalInstitutions.AsNoTracking().AnyAsync(institution =>
            institution.Id == exchange.SourceInstitutionId
            && institution.Status == RegistryStatus.Active
            && institution.ValidFrom <= today
            && (institution.ValidTo == null || institution.ValidTo >= today), cancellationToken);
        var policyActive = await database.InstitutionDataSharingPolicies.AsNoTracking().AnyAsync(policy =>
            policy.Id == exchange.PolicyId
            && policy.OwnerInstitutionId == exchange.SourceInstitutionId
            && policy.RecipientInstitutionId == exchange.DestinationInstitutionId
            && policy.Scope == DataSharingScope.InstitutionToInstitution
            && policy.DataDomain == exchange.DataDomain
            && policy.Purpose == exchange.Purpose
            && policy.Status == DataSharingPolicyStatus.Active
            && policy.ValidFrom <= today
            && (policy.ValidTo == null || policy.ValidTo >= today)
            && (int)policy.MaximumClassification >= exchange.Classification
            && policy.RetentionDays >= exchange.RetentionDays, cancellationToken);
        if (!sourceIsActive || !policyActive)
        {
            var reasonCode = !sourceIsActive ? "source_institution_inactive" : "sharing_policy_revoked_or_expired";
            AddExchangeAudit(exchange, "read-denied", reasonCode, now);
            AddDecisionAudit(exchange.SourceInstitutionId, exchange.DestinationInstitutionId, exchange.PolicyId,
                "read-denied", reasonCode, "The source institution or owner-approved policy is no longer active.",
                exchange.CorrelationId, now);
            await database.SaveChangesAsync(cancellationToken);
            return Failure<FederationExchangeDto>(403, reasonCode);
        }

        AddExchangeAudit(exchange, "read", "federation_exchange_read", now);
        AddDecisionAudit(exchange.SourceInstitutionId, exchange.DestinationInstitutionId, exchange.PolicyId,
            "exchange-read", "federation_exchange_read", "Destination partner retrieved the exchange payload.",
            exchange.CorrelationId, now);
        await database.SaveChangesAsync(cancellationToken);
        using var payload = JsonDocument.Parse(exchange.PayloadJson);
        return Success(new FederationExchangeDto(
            exchange.Id, exchange.Status.ToString(), exchange.ContractVersion,
            exchange.SourceInstitutionId, exchange.DestinationInstitutionId,
            exchange.DataDomain, exchange.Purpose, exchange.Classification, exchange.RetentionDays,
            exchange.PayloadSchemaVersion, exchange.PayloadHash, payload.RootElement.Clone(),
            exchange.ReceivedAt), 200);
    }

    public FederationContractCatalog GetContractCatalog() => new(
        CurrentContractVersion,
        [CurrentContractVersion],
        "Breaking changes require a new major route version. A supported major version receives at least 12 months notice before sunset. Additive changes remain backward compatible within the same major version.",
        [
            new FederationPayloadContract("student.transfer", "1.0",
                "Confidential or Restricted; studentReference must be pseudonymous.",
                "A minimal student transfer envelope without direct identity fields."),
            new FederationPayloadContract("institution.profile", "1.0",
                "Public or Internal.",
                "A bounded institutional profile synchronization envelope.")
        ]);

    private static bool ValidEnvelope(FederationExchangeRequest request) =>
        request.SourceInstitutionId != Guid.Empty
        && DomainPattern.IsMatch(request.DataDomain ?? string.Empty)
        && DomainPattern.IsMatch(request.Purpose ?? string.Empty)
        && request.Classification is >= 1 and <= 4
        && request.RetentionDays is >= 1 and <= 3650
        && request.PayloadSchemaVersion == "1.0"
        && IdempotencyPattern.IsMatch(request.IdempotencyKey ?? string.Empty)
        && request.Payload.ValueKind == JsonValueKind.Object
        && Encoding.UTF8.GetByteCount(request.Payload.GetRawText()) <= 1_048_576;

    private static string? ValidatePayload(FederationExchangeRequest request, string sourceCode, string destinationCode)
    {
        var payload = request.Payload;
        if (request.DataDomain == "student.transfer" && request.Purpose == "student-transfer")
        {
            if (request.Classification < 3) return "student_transfer_requires_confidential_classification";
            if (!HasOnlyProperties(payload, "studentReference", "sendingInstitutionCode", "receivingInstitutionCode", "transferEffectiveDate"))
                return "student_transfer_payload_schema_invalid";
            if (!ReadString(payload, "studentReference", 8, 64, out var reference)
                || !Regex.IsMatch(reference, "^[A-Za-z0-9_-]+$", RegexOptions.CultureInvariant)
                || !ReadString(payload, "sendingInstitutionCode", 3, 32, out var sender)
                || !ReadString(payload, "receivingInstitutionCode", 3, 32, out var receiver)
                || !ReadString(payload, "transferEffectiveDate", 10, 10, out var effectiveDate)
                || !DateOnly.TryParseExact(effectiveDate, "yyyy-MM-dd", out _)
                || !string.Equals(sender, sourceCode, StringComparison.Ordinal)
                || !string.Equals(receiver, destinationCode, StringComparison.Ordinal))
                return "student_transfer_payload_schema_invalid";
            return null;
        }

        if (request.DataDomain == "institution.profile" && request.Purpose == "institution-registry-sync")
        {
            if (request.Classification > 2) return "institution_profile_requires_public_or_internal_classification";
            if (!HasOnlyProperties(payload, "institutionCode", "officialName", "institutionTypeKey", "administrativeUnitCode", "status"))
                return "institution_profile_payload_schema_invalid";
            if (!ReadString(payload, "institutionCode", 3, 32, out var code)
                || !ReadString(payload, "officialName", 2, 200, out _)
                || !ReadString(payload, "institutionTypeKey", 2, 48, out _)
                || !ReadString(payload, "administrativeUnitCode", 2, 32, out _)
                || !ReadString(payload, "status", 6, 16, out var status)
                || !string.Equals(code, sourceCode, StringComparison.Ordinal)
                || status is not ("active" or "suspended" or "archived"))
                return "institution_profile_payload_schema_invalid";
            return null;
        }

        return "unsupported_data_domain_or_purpose";
    }

    private static bool HasOnlyProperties(JsonElement payload, params string[] names)
    {
        var allowed = names.ToHashSet(StringComparer.Ordinal);
        var properties = payload.EnumerateObject().ToArray();
        return properties.Length == allowed.Count
            && properties.Select(property => property.Name).Distinct(StringComparer.Ordinal).Count() == allowed.Count
            && properties.All(property => allowed.Contains(property.Name));
    }

    private static bool ReadString(JsonElement payload, string name, int minLength, int maxLength, out string value)
    {
        value = string.Empty;
        if (!payload.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.String)
            return false;
        value = element.GetString() ?? string.Empty;
        return value.Length >= minLength && value.Length <= maxLength;
    }

    private void AddExchangeAudit(
        FederationExchangeRecord exchange,
        string action,
        string reasonCode,
        DateTimeOffset occurredAt)
    {
        database.FederationExchangeAuditEvents.Add(new FederationExchangeAuditEvent
        {
            Id = Guid.NewGuid(),
            ExchangeId = exchange.Id,
            PartnerId = federationContext.PartnerId!.Value,
            SourceInstitutionId = exchange.SourceInstitutionId,
            DestinationInstitutionId = exchange.DestinationInstitutionId,
            Action = action,
            ReasonCode = reasonCode,
            CorrelationId = exchange.CorrelationId,
            OccurredAt = occurredAt
        });
    }

    private void AddDecisionAudit(
        Guid sourceId,
        Guid destinationId,
        Guid? policyId,
        string action,
        string reasonCode,
        string reason,
        string? correlationId,
        DateTimeOffset occurredAt)
    {
        database.DataSharingAuditEvents.Add(new DataSharingAuditEvent
        {
            Id = Guid.NewGuid(),
            OwnerInstitutionId = sourceId,
            RecipientInstitutionId = destinationId,
            Scope = DataSharingScope.InstitutionToInstitution,
            PolicyId = policyId,
            ActorUserId = federationContext.PartnerId!.Value,
            Action = action,
            ReasonCode = reasonCode,
            Reason = reason,
            CorrelationId = Limit(correlationId, 64),
            OccurredAt = occurredAt
        });
    }

    private static bool IsActive(EducationalInstitution institution)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return institution.Status == RegistryStatus.Active
            && institution.ValidFrom <= today
            && (institution.ValidTo == null || institution.ValidTo >= today);
    }

    private static FederationExchangeReceipt ToReceipt(FederationExchangeRecord exchange) =>
        new(exchange.Id, exchange.Status.ToString(), exchange.ReceivedAt, exchange.PayloadHash, exchange.ContractVersion);

    private static string? Limit(string? value, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : value[..Math.Min(value.Length, maxLength)];

    private static FederationOperationResult<T> Success<T>(T data, int statusCode) => new(statusCode, data);
    private static FederationOperationResult<T> Failure<T>(int statusCode, string errorCode) => new(statusCode, default, errorCode);

    [GeneratedRegex("^[a-z][a-z0-9.-]{1,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex DomainRegex();

    [GeneratedRegex("^[A-Za-z0-9._-]{8,128}$", RegexOptions.CultureInvariant)]
    private static partial Regex IdempotencyRegex();
}
