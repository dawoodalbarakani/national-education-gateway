using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Authorization;
using Neg.Api.Persistence;

namespace Neg.Api.Connectors;

public sealed partial class ConnectorService(
    NegDbContext database,
    IInstitutionAuthorizationService authorizationService,
    IHttpContextAccessor httpContextAccessor,
    IInstitutionTenantContext tenantContext) : IConnectorService
{
    private const string CurrentContractVersion = "1.0";
    private const int MaximumConfigurationBytes = 65_536;
    private const int HealthFreshnessMinutes = 15;
    private static readonly HashSet<string> SecretReferenceSchemes =
        ["vault", "aws-secretsmanager", "azure-keyvault", "gcp-secretmanager"];

    public async Task<ConnectorOperationResult<ConnectorDto>> CreateAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        CreateConnectorRequest request,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        var actorId = ActorId(actor);
        if (actorId is null) return Failure<ConnectorDto>(401, "unauthenticated");
        if (!TenantMatches(actor, institutionId))
            return Failure<ConnectorDto>(404, "tenant_context_mismatch");
        if (!ValidCreateRequest(request))
            return Failure<ConnectorDto>(400, "invalid_connector_registration");
        if (!await IsAuthorizedAsync(actor, institutionId, null, "manage", correlationId, cancellationToken))
            return Failure<ConnectorDto>(403, "connector_management_forbidden");

        var key = request.Key.Trim().ToUpperInvariant();
        if (await database.IntegrationConnectors.AnyAsync(item =>
            item.InstitutionId == institutionId && item.Key == key, cancellationToken))
            return Failure<ConnectorDto>(409, "connector_key_exists");

        var now = DateTimeOffset.UtcNow;
        var connector = new IntegrationConnector
        {
            Id = Guid.NewGuid(),
            InstitutionId = institutionId,
            Key = key,
            DisplayName = request.DisplayName.Trim(),
            Type = request.Type,
            Provider = request.Provider.Trim().ToLowerInvariant(),
            ContractVersion = request.ContractVersion,
            ProviderVersion = request.ProviderVersion.Trim(),
            ConfigurationJson = "{}",
            CredentialsReference = null,
            Status = ConnectorStatus.Draft,
            CreatedByUserId = actorId.Value,
            UpdatedByUserId = actorId.Value,
            CreatedAt = now,
            UpdatedAt = now,
            Version = Guid.NewGuid()
        };
        database.IntegrationConnectors.Add(connector);
        AddAudit(connector, actorId.Value, "created", "connector_registered",
            "Connector registered in Draft state.", correlationId, now);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return Failure<ConnectorDto>(409, "connector_registration_conflict");
        }
        return Success(ToDto(connector, null), 201);
    }

    public async Task<ConnectorOperationResult<ConnectorDto>> ConfigureAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        Guid connectorId,
        ConfigureConnectorRequest request,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        var actorId = ActorId(actor);
        if (actorId is null) return Failure<ConnectorDto>(401, "unauthenticated");
        if (!TenantMatches(actor, institutionId))
            return Failure<ConnectorDto>(404, "tenant_context_mismatch");
        if (!ValidConfiguration(request))
            return Failure<ConnectorDto>(400, "invalid_connector_configuration");
        if (!await IsAuthorizedAsync(actor, institutionId, connectorId, "manage", correlationId, cancellationToken))
            return Failure<ConnectorDto>(403, "connector_management_forbidden");

        var connector = await database.IntegrationConnectors
            .SingleOrDefaultAsync(item => item.Id == connectorId && item.InstitutionId == institutionId, cancellationToken);
        if (connector is null) return Failure<ConnectorDto>(404, "connector_not_found");
        if (connector.Status is ConnectorStatus.Enabled or ConnectorStatus.Retired)
            return Failure<ConnectorDto>(409, "connector_configuration_locked");

        var now = DateTimeOffset.UtcNow;
        connector.ConfigurationJson = request.Configuration.GetRawText();
        connector.CredentialsReference = request.CredentialsReference.Trim();
        connector.Status = ConnectorStatus.Configured;
        connector.UpdatedByUserId = actorId.Value;
        connector.UpdatedAt = now;
        connector.Version = Guid.NewGuid();
        AddAudit(connector, actorId.Value, "configured", "connector_configuration_updated",
            request.Reason.Trim(), correlationId, now);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Failure<ConnectorDto>(409, "connector_record_changed");
        }
        return Success(ToDto(connector, await LatestHealthAsync(connector.Id, cancellationToken)), 200);
    }

    public async Task<ConnectorOperationResult<IReadOnlyList<ConnectorDto>>> ListAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        if (ActorId(actor) is null)
            return Failure<IReadOnlyList<ConnectorDto>>(401, "unauthenticated");
        if (!TenantMatches(actor, institutionId))
            return Failure<IReadOnlyList<ConnectorDto>>(404, "tenant_context_mismatch");
        if (!await IsAuthorizedAsync(actor, institutionId, null, "read", correlationId, cancellationToken))
            return Failure<IReadOnlyList<ConnectorDto>>(403, "connector_read_forbidden");

        var connectors = await database.IntegrationConnectors.AsNoTracking()
            .Where(item => item.InstitutionId == institutionId)
            .OrderBy(item => item.Key)
            .Take(500)
            .ToListAsync(cancellationToken);
        var ids = connectors.Select(item => item.Id).ToArray();
        var latestHealthEvents = await database.ConnectorHealthEvents.AsNoTracking()
            .Where(item => ids.Contains(item.ConnectorId))
            .GroupBy(item => item.ConnectorId)
            .Select(group => group.OrderByDescending(item => item.CheckedAt).First())
            .ToListAsync(cancellationToken);
        var latest = latestHealthEvents.ToDictionary(item => item.ConnectorId);
        return Success<IReadOnlyList<ConnectorDto>>(
            connectors.Select(item => ToDto(item, latest.GetValueOrDefault(item.Id))).ToArray(), 200);
    }

    public async Task<ConnectorOperationResult<ConnectorDto>> GetAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        Guid connectorId,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        if (ActorId(actor) is null) return Failure<ConnectorDto>(401, "unauthenticated");
        if (!TenantMatches(actor, institutionId))
            return Failure<ConnectorDto>(404, "tenant_context_mismatch");
        if (!await IsAuthorizedAsync(actor, institutionId, connectorId, "read", correlationId, cancellationToken))
            return Failure<ConnectorDto>(403, "connector_read_forbidden");

        var connector = await database.IntegrationConnectors.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == connectorId && item.InstitutionId == institutionId, cancellationToken);
        if (connector is null) return Failure<ConnectorDto>(404, "connector_not_found");
        return Success(ToDto(connector, await LatestHealthAsync(connector.Id, cancellationToken)), 200);
    }

    public async Task<ConnectorOperationResult<ConnectorHealthDto>> RecordHealthAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        Guid connectorId,
        RecordConnectorHealthRequest request,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        var actorId = ActorId(actor);
        if (actorId is null) return Failure<ConnectorHealthDto>(401, "unauthenticated");
        if (!TenantMatches(actor, institutionId))
            return Failure<ConnectorHealthDto>(404, "tenant_context_mismatch");
        if (!ValidHealthRequest(request))
            return Failure<ConnectorHealthDto>(400, "invalid_connector_health_report");
        if (!await IsAuthorizedAsync(actor, institutionId, connectorId, "health", correlationId, cancellationToken))
            return Failure<ConnectorHealthDto>(403, "connector_health_forbidden");

        var connector = await database.IntegrationConnectors
            .SingleOrDefaultAsync(item => item.Id == connectorId && item.InstitutionId == institutionId, cancellationToken);
        if (connector is null) return Failure<ConnectorHealthDto>(404, "connector_not_found");
        if (connector.Status is ConnectorStatus.Draft or ConnectorStatus.Retired)
            return Failure<ConnectorHealthDto>(409, "connector_not_configured_for_health_checks");

        var now = DateTimeOffset.UtcNow;
        var health = new ConnectorHealthEvent
        {
            Id = Guid.NewGuid(),
            ConnectorId = connector.Id,
            InstitutionId = institutionId,
            Status = request.Status,
            LatencyMs = request.LatencyMs,
            ReasonCode = request.ReasonCode?.Trim().ToLowerInvariant(),
            Details = request.Details?.Trim(),
            CheckedByUserId = actorId.Value,
            CheckedAt = now,
            CorrelationId = Limit(correlationId, 64)
        };
        database.ConnectorHealthEvents.Add(health);
        AddAudit(connector, actorId.Value, "health-recorded", "connector_health_recorded",
            request.ReasonCode ?? request.Status.ToString().ToLowerInvariant(), correlationId, now);

        if (connector.Status == ConnectorStatus.Enabled && request.Status == ConnectorHealthStatus.Unhealthy)
        {
            connector.Status = ConnectorStatus.Disabled;
            connector.UpdatedByUserId = actorId.Value;
            connector.UpdatedAt = now;
            connector.Version = Guid.NewGuid();
            AddAudit(connector, actorId.Value, "auto-disabled", "connector_health_unhealthy",
                "Connector automatically disabled after an unhealthy health report.", correlationId, now);
        }

        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Failure<ConnectorHealthDto>(409, "connector_record_changed");
        }
        return Success(ToHealthDto(health), 201);
    }

    public async Task<ConnectorOperationResult<IReadOnlyList<ConnectorAuditDto>>> ListAuditAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        Guid connectorId,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        if (ActorId(actor) is null)
            return Failure<IReadOnlyList<ConnectorAuditDto>>(401, "unauthenticated");
        if (!TenantMatches(actor, institutionId))
            return Failure<IReadOnlyList<ConnectorAuditDto>>(404, "tenant_context_mismatch");
        if (!await IsAuthorizedAsync(actor, institutionId, connectorId, "read", correlationId, cancellationToken))
            return Failure<IReadOnlyList<ConnectorAuditDto>>(403, "connector_read_forbidden");
        if (!await database.IntegrationConnectors.AsNoTracking().AnyAsync(item =>
            item.Id == connectorId && item.InstitutionId == institutionId, cancellationToken))
            return Failure<IReadOnlyList<ConnectorAuditDto>>(404, "connector_not_found");

        var events = await database.ConnectorAuditEvents.AsNoTracking()
            .Where(item => item.ConnectorId == connectorId && item.InstitutionId == institutionId)
            .OrderByDescending(item => item.OccurredAt)
            .Take(100)
            .ToListAsync(cancellationToken);
        return Success<IReadOnlyList<ConnectorAuditDto>>(events.Select(item => new ConnectorAuditDto(
            item.Id, item.ConnectorId, item.ActorUserId, item.Action, item.ReasonCode, item.Reason, item.OccurredAt))
            .ToArray(), 200);
    }

    public async Task<ConnectorOperationResult<IReadOnlyList<ConnectorHealthDto>>> ListHealthAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        Guid connectorId,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        if (ActorId(actor) is null)
            return Failure<IReadOnlyList<ConnectorHealthDto>>(401, "unauthenticated");
        if (!TenantMatches(actor, institutionId))
            return Failure<IReadOnlyList<ConnectorHealthDto>>(404, "tenant_context_mismatch");
        if (!await IsAuthorizedAsync(actor, institutionId, connectorId, "read", correlationId, cancellationToken))
            return Failure<IReadOnlyList<ConnectorHealthDto>>(403, "connector_read_forbidden");
        if (!await database.IntegrationConnectors.AsNoTracking().AnyAsync(item =>
            item.Id == connectorId && item.InstitutionId == institutionId, cancellationToken))
            return Failure<IReadOnlyList<ConnectorHealthDto>>(404, "connector_not_found");

        var events = await database.ConnectorHealthEvents.AsNoTracking()
            .Where(item => item.ConnectorId == connectorId && item.InstitutionId == institutionId)
            .OrderByDescending(item => item.CheckedAt)
            .Take(50)
            .ToListAsync(cancellationToken);
        return Success<IReadOnlyList<ConnectorHealthDto>>(events.Select(ToHealthDto).ToArray(), 200);
    }

    public Task<ConnectorOperationResult<ConnectorDto>> EnableAsync(
        ClaimsPrincipal actor, Guid institutionId, Guid connectorId,
        ConnectorTransitionRequest request, string? correlationId,
        CancellationToken cancellationToken = default) =>
        TransitionAsync(actor, institutionId, connectorId, request, correlationId,
            "enable", ConnectorStatus.Enabled, cancellationToken);

    public Task<ConnectorOperationResult<ConnectorDto>> DisableAsync(
        ClaimsPrincipal actor, Guid institutionId, Guid connectorId,
        ConnectorTransitionRequest request, string? correlationId,
        CancellationToken cancellationToken = default) =>
        TransitionAsync(actor, institutionId, connectorId, request, correlationId,
            "disable", ConnectorStatus.Disabled, cancellationToken);

    public Task<ConnectorOperationResult<ConnectorDto>> RetireAsync(
        ClaimsPrincipal actor, Guid institutionId, Guid connectorId,
        ConnectorTransitionRequest request, string? correlationId,
        CancellationToken cancellationToken = default) =>
        TransitionAsync(actor, institutionId, connectorId, request, correlationId,
            "retire", ConnectorStatus.Retired, cancellationToken);

    public ConnectorContractCatalog GetContractCatalog() => new(
        CurrentContractVersion,
        [CurrentContractVersion],
        ["vault", "aws-secretsmanager", "azure-keyvault", "gcp-secretmanager"],
        MaximumConfigurationBytes,
        HealthFreshnessMinutes);

    private async Task<ConnectorOperationResult<ConnectorDto>> TransitionAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        Guid connectorId,
        ConnectorTransitionRequest request,
        string? correlationId,
        string action,
        ConnectorStatus targetStatus,
        CancellationToken cancellationToken)
    {
        var actorId = ActorId(actor);
        if (actorId is null) return Failure<ConnectorDto>(401, "unauthenticated");
        if (!TenantMatches(actor, institutionId))
            return Failure<ConnectorDto>(404, "tenant_context_mismatch");
        if (connectorId == Guid.Empty || string.IsNullOrWhiteSpace(request.Reason)
            || request.Reason.Trim().Length > 256
            || CredentialLiteralRegex().IsMatch(request.Reason))
            return Failure<ConnectorDto>(400, "connector_transition_reason_required");
        if (!await IsAuthorizedAsync(actor, institutionId, connectorId, "manage", correlationId, cancellationToken))
            return Failure<ConnectorDto>(403, "connector_management_forbidden");

        var connector = await database.IntegrationConnectors
            .SingleOrDefaultAsync(item => item.Id == connectorId && item.InstitutionId == institutionId, cancellationToken);
        if (connector is null) return Failure<ConnectorDto>(404, "connector_not_found");

        var allowed = action switch
        {
            "enable" => connector.Status is ConnectorStatus.Configured or ConnectorStatus.Disabled,
            "disable" => connector.Status == ConnectorStatus.Enabled,
            "retire" => connector.Status is ConnectorStatus.Draft or ConnectorStatus.Configured or ConnectorStatus.Disabled,
            _ => false
        };
        if (!allowed) return Failure<ConnectorDto>(409, "invalid_connector_state_transition");

        if (action == "enable")
        {
            if (connector.ContractVersion != CurrentContractVersion
                || string.IsNullOrWhiteSpace(connector.CredentialsReference)
                || connector.ConfigurationJson == "{}")
                return Failure<ConnectorDto>(409, "connector_configuration_incomplete");
            var latest = await LatestHealthAsync(connectorId, cancellationToken);
            if (latest is null || latest.Status != ConnectorHealthStatus.Healthy
                || latest.CheckedAt < connector.UpdatedAt
                || latest.CheckedAt < DateTimeOffset.UtcNow.AddMinutes(-HealthFreshnessMinutes))
                return Failure<ConnectorDto>(409, "fresh_healthy_connector_check_required");
        }

        var now = DateTimeOffset.UtcNow;
        connector.Status = targetStatus;
        connector.UpdatedByUserId = actorId.Value;
        connector.UpdatedAt = now;
        connector.Version = Guid.NewGuid();
        var reasonCode = action switch
        {
            "enable" => "connector_enabled",
            "disable" => "connector_disabled",
            _ => "connector_retired"
        };
        AddAudit(connector, actorId.Value, action + "d", reasonCode, request.Reason.Trim(), correlationId, now);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Failure<ConnectorDto>(409, "connector_record_changed");
        }
        return Success(ToDto(connector, await LatestHealthAsync(connectorId, cancellationToken)), 200);
    }

    private async Task<ConnectorHealthEvent?> LatestHealthAsync(Guid connectorId, CancellationToken cancellationToken) =>
        await database.ConnectorHealthEvents.AsNoTracking()
            .Where(item => item.ConnectorId == connectorId)
            .OrderByDescending(item => item.CheckedAt)
            .FirstOrDefaultAsync(cancellationToken);

    private async Task<bool> IsAuthorizedAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        Guid? connectorId,
        string action,
        string? correlationId,
        CancellationToken cancellationToken)
    {
        var decision = await authorizationService.EvaluateAsync(
            actor,
            new InstitutionAuthorizationResource(institutionId, connectorId, null, null, 0, correlationId),
            "connectors",
            action,
            cancellationToken);
        return decision.Allowed;
    }

    private bool TenantMatches(ClaimsPrincipal principal, Guid institutionId)
    {
        if (httpContextAccessor.HttpContext is null) return true;
        var actorId = ActorId(principal);
        return actorId is not null && tenantContext.IsResolved
            && tenantContext.InstitutionId == institutionId && tenantContext.UserId == actorId;
    }

    private static bool ValidCreateRequest(CreateConnectorRequest request) =>
        KeyRegex().IsMatch(request.Key?.Trim().ToUpperInvariant() ?? string.Empty)
        && !string.IsNullOrWhiteSpace(request.DisplayName)
        && request.DisplayName.Trim().Length is >= 2 and <= 160
        && Enum.IsDefined(request.Type)
        && ProviderRegex().IsMatch(request.Provider?.Trim().ToLowerInvariant() ?? string.Empty)
        && request.ContractVersion == CurrentContractVersion
        && ProviderVersionRegex().IsMatch(request.ProviderVersion?.Trim() ?? string.Empty);

    private static bool ValidConfiguration(ConfigureConnectorRequest request) =>
        request.Configuration.ValueKind == JsonValueKind.Object
        && Encoding.UTF8.GetByteCount(request.Configuration.GetRawText()) <= MaximumConfigurationBytes
        && HasSafeConfiguration(request.Configuration)
        && ValidCredentialsReference(request.CredentialsReference)
        && !string.IsNullOrWhiteSpace(request.Reason)
        && request.Reason.Trim().Length <= 256
        && !CredentialLiteralRegex().IsMatch(request.Reason);

    private static bool HasSafeConfiguration(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var properties = element.EnumerateObject().ToArray();
            if (properties.Select(property => property.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != properties.Length)
                return false;
            foreach (var property in properties)
            {
                if (SensitivePropertyRegex().IsMatch(property.Name) || !HasSafeConfiguration(property.Value))
                    return false;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            return element.EnumerateArray().All(HasSafeConfiguration);
        }
        else if (element.ValueKind == JsonValueKind.String)
        {
            var value = element.GetString() ?? string.Empty;
            if (CredentialLiteralRegex().IsMatch(value)) return false;
            if (Uri.TryCreate(value, UriKind.Absolute, out var uri)
                && !string.IsNullOrEmpty(uri.UserInfo)) return false;
        }
        return true;
    }

    private static bool ValidCredentialsReference(string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference)
            || !Uri.TryCreate(reference.Trim(), UriKind.Absolute, out var uri)
            || !SecretReferenceSchemes.Contains(uri.Scheme)
            || string.IsNullOrWhiteSpace(uri.Host)
            || uri.AbsolutePath.Length <= 1
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
            return false;
        return true;
    }

    private static bool ValidHealthRequest(RecordConnectorHealthRequest request) =>
        Enum.IsDefined(request.Status)
        && (request.LatencyMs is null or >= 0 and <= 120_000)
        && (request.ReasonCode is null || ReasonCodeRegex().IsMatch(request.ReasonCode.Trim().ToLowerInvariant()))
        && (request.Status != ConnectorHealthStatus.Unhealthy || !string.IsNullOrWhiteSpace(request.ReasonCode))
        && (request.Details is null || request.Details.Trim().Length <= 256)
        && (request.Details is null || !CredentialLiteralRegex().IsMatch(request.Details));

    private void AddAudit(
        IntegrationConnector connector,
        Guid actorId,
        string action,
        string reasonCode,
        string? reason,
        string? correlationId,
        DateTimeOffset occurredAt) =>
        database.ConnectorAuditEvents.Add(new ConnectorAuditEvent
        {
            Id = Guid.NewGuid(),
            ConnectorId = connector.Id,
            InstitutionId = connector.InstitutionId,
            ActorUserId = actorId,
            Action = action,
            ReasonCode = reasonCode,
            Reason = reason,
            CorrelationId = Limit(correlationId, 64),
            OccurredAt = occurredAt
        });

    private static ConnectorDto ToDto(IntegrationConnector connector, ConnectorHealthEvent? health)
    {
        using var document = JsonDocument.Parse(connector.ConfigurationJson);
        return new ConnectorDto(
            connector.Id, connector.InstitutionId, connector.Key, connector.DisplayName,
            connector.Type, connector.Provider, connector.ContractVersion, connector.ProviderVersion,
            document.RootElement.Clone(), connector.CredentialsReference, connector.Status,
            health?.Status ?? ConnectorHealthStatus.Unknown, health?.CheckedAt,
            connector.Version, connector.CreatedAt, connector.UpdatedAt);
    }

    private static ConnectorHealthDto ToHealthDto(ConnectorHealthEvent health) => new(
        health.Id, health.ConnectorId, health.Status, health.LatencyMs,
        health.ReasonCode, health.Details, health.CheckedAt);

    private static Guid? ActorId(ClaimsPrincipal actor) =>
        actor.Identity?.IsAuthenticated == true
        && Guid.TryParse(actor.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private static string? Limit(string? value, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : value[..Math.Min(value.Length, maxLength)];

    private static ConnectorOperationResult<T> Success<T>(T data, int statusCode) => new(statusCode, data);
    private static ConnectorOperationResult<T> Failure<T>(int statusCode, string errorCode) => new(statusCode, default, errorCode);

    [GeneratedRegex("^[A-Z][A-Z0-9_-]{1,47}$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyRegex();

    [GeneratedRegex("^[a-z][a-z0-9._-]{1,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex ProviderRegex();

    [GeneratedRegex("^\\d+\\.\\d+(\\.\\d+)?([+-][A-Za-z0-9.-]+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex ProviderVersionRegex();

    [GeneratedRegex("^[a-z][a-z0-9._-]{1,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex ReasonCodeRegex();

    [GeneratedRegex("(?i)(password|secret|token|api[_-]?key|private[_-]?key|client[_-]?secret|credential)", RegexOptions.CultureInvariant)]
    private static partial Regex SensitivePropertyRegex();

    [GeneratedRegex("(?i)(password|secret|token|api[_-]?key)\\s*[:=]", RegexOptions.CultureInvariant)]
    private static partial Regex CredentialLiteralRegex();
}
