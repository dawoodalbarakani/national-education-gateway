using System.Security.Claims;

namespace Neg.Api.Registry;

public interface IInstitutionDataSharingService
{
    Task<DataSharingOperationResult<DataSharingRequestDto>> CreateRequestAsync(
        ClaimsPrincipal actor, Guid institutionId, CreateDataSharingRequest request,
        string? correlationId, CancellationToken cancellationToken = default);

    Task<DataSharingOperationResult<IReadOnlyList<DataSharingRequestDto>>> ListRequestsAsync(
        ClaimsPrincipal actor, Guid institutionId, string? correlationId,
        CancellationToken cancellationToken = default);

    Task<DataSharingOperationResult<DataSharingRequestDto>> ReviewRequestAsync(
        ClaimsPrincipal actor, Guid institutionId, Guid requestId, bool approve,
        ReviewDataSharingRequest request, string? correlationId,
        CancellationToken cancellationToken = default);

    Task<DataSharingOperationResult<DataSharingPolicyDto>> RevokePolicyAsync(
        ClaimsPrincipal actor, Guid institutionId, Guid policyId,
        RevokeDataSharingPolicyRequest request, string? correlationId,
        CancellationToken cancellationToken = default);

    Task<DataSharingOperationResult<DataSharingDecisionDto>> EvaluateAsync(
        ClaimsPrincipal actor, Guid institutionId, EvaluateDataSharingRequest request,
        string? correlationId, CancellationToken cancellationToken = default);
}
