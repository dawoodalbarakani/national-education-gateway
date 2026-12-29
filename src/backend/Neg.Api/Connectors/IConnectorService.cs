using System.Security.Claims;

namespace Neg.Api.Connectors;

public interface IConnectorService
{
    Task<ConnectorOperationResult<ConnectorDto>> CreateAsync(
        ClaimsPrincipal actor, Guid institutionId, CreateConnectorRequest request,
        string? correlationId, CancellationToken cancellationToken = default);
    Task<ConnectorOperationResult<ConnectorDto>> ConfigureAsync(
        ClaimsPrincipal actor, Guid institutionId, Guid connectorId, ConfigureConnectorRequest request,
        string? correlationId, CancellationToken cancellationToken = default);
    Task<ConnectorOperationResult<IReadOnlyList<ConnectorDto>>> ListAsync(
        ClaimsPrincipal actor, Guid institutionId, string? correlationId,
        CancellationToken cancellationToken = default);
    Task<ConnectorOperationResult<ConnectorDto>> GetAsync(
        ClaimsPrincipal actor, Guid institutionId, Guid connectorId, string? correlationId,
        CancellationToken cancellationToken = default);
    Task<ConnectorOperationResult<ConnectorHealthDto>> RecordHealthAsync(
        ClaimsPrincipal actor, Guid institutionId, Guid connectorId, RecordConnectorHealthRequest request,
        string? correlationId, CancellationToken cancellationToken = default);
    Task<ConnectorOperationResult<IReadOnlyList<ConnectorAuditDto>>> ListAuditAsync(
        ClaimsPrincipal actor, Guid institutionId, Guid connectorId, string? correlationId,
        CancellationToken cancellationToken = default);
    Task<ConnectorOperationResult<IReadOnlyList<ConnectorHealthDto>>> ListHealthAsync(
        ClaimsPrincipal actor, Guid institutionId, Guid connectorId, string? correlationId,
        CancellationToken cancellationToken = default);
    Task<ConnectorOperationResult<ConnectorDto>> EnableAsync(
        ClaimsPrincipal actor, Guid institutionId, Guid connectorId, ConnectorTransitionRequest request,
        string? correlationId, CancellationToken cancellationToken = default);
    Task<ConnectorOperationResult<ConnectorDto>> DisableAsync(
        ClaimsPrincipal actor, Guid institutionId, Guid connectorId, ConnectorTransitionRequest request,
        string? correlationId, CancellationToken cancellationToken = default);
    Task<ConnectorOperationResult<ConnectorDto>> RetireAsync(
        ClaimsPrincipal actor, Guid institutionId, Guid connectorId, ConnectorTransitionRequest request,
        string? correlationId, CancellationToken cancellationToken = default);
    ConnectorContractCatalog GetContractCatalog();
}
