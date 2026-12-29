namespace Neg.Api.Federation;

public interface IFederationPartnerService
{
    Task<FederationOperationResult<FederationPartnerSecretDto>> CreatePartnerAsync(
        CreateFederationPartnerRequest request, CancellationToken cancellationToken = default);
    Task<FederationOperationResult<IReadOnlyList<FederationPartnerDto>>> ListPartnersAsync(
        CancellationToken cancellationToken = default);
    Task<FederationOperationResult<FederationPartnerDto>> SuspendPartnerAsync(
        Guid partnerId, CancellationToken cancellationToken = default);
    Task<FederationOperationResult<FederationPartnerDto>> ActivatePartnerAsync(
        Guid partnerId, CancellationToken cancellationToken = default);
    Task<FederationOperationResult<FederationPartnerSecretDto>> RotateSecretAsync(
        Guid partnerId, CancellationToken cancellationToken = default);
    Task<FederationOperationResult<FederationTokenResponse>> IssueTokenAsync(
        FederationTokenRequest request, CancellationToken cancellationToken = default);
}
