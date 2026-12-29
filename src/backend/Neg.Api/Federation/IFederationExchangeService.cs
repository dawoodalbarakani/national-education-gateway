namespace Neg.Api.Federation;

public interface IFederationExchangeService
{
    Task<FederationOperationResult<FederationExchangeReceipt>> SubmitAsync(
        FederationExchangeRequest request, string contractVersion, string? correlationId,
        CancellationToken cancellationToken = default);
    Task<FederationOperationResult<FederationExchangeDto>> GetAsync(
        Guid exchangeId, CancellationToken cancellationToken = default);
    FederationContractCatalog GetContractCatalog();
}
