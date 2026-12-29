using Microsoft.AspNetCore.Authorization;

namespace Neg.Api.Authorization;

public sealed class InstitutionPermissionHandler(
    IInstitutionAuthorizationService authorizationService)
    : AuthorizationHandler<InstitutionPermissionRequirement, InstitutionAuthorizationResource>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        InstitutionPermissionRequirement requirement,
        InstitutionAuthorizationResource resource)
    {
        var decision = await authorizationService.EvaluateAsync(
            context.User,
            resource,
            requirement.ResourceType,
            requirement.Action);

        if (decision.Allowed)
        {
            context.Succeed(requirement);
        }
    }
}
