using System.Security.Claims;

namespace Neg.Api.Authorization;

public interface IInstitutionMembershipService
{
    Task<MembershipOperationResult<InstitutionMembershipDto>> CreateAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        CreateInstitutionMembershipRequest request,
        string? correlationId,
        CancellationToken cancellationToken = default);

    Task<MembershipOperationResult<IReadOnlyList<InstitutionMembershipDto>>> ListAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        string? correlationId,
        CancellationToken cancellationToken = default);

    Task<MembershipOperationResult<InstitutionMembershipDto>> GetAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        Guid membershipId,
        string? correlationId,
        CancellationToken cancellationToken = default);

    Task<MembershipOperationResult<InstitutionMembershipDto>> TransitionAsync(
        ClaimsPrincipal actor,
        Guid institutionId,
        Guid membershipId,
        InstitutionMembershipStatus targetStatus,
        string? reason,
        string? correlationId,
        CancellationToken cancellationToken = default);
}
