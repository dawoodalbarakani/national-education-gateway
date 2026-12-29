using System.Security.Claims;

namespace Neg.Api.Authorization;

public interface IInstitutionAuthorizationService
{
    Task<InstitutionAuthorizationDecision> EvaluateAsync(
        ClaimsPrincipal principal,
        InstitutionAuthorizationResource resource,
        string resourceType,
        string action,
        CancellationToken cancellationToken = default);
}
