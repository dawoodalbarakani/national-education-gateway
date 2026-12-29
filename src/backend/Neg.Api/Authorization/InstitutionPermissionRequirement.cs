using Microsoft.AspNetCore.Authorization;

namespace Neg.Api.Authorization;

public sealed record InstitutionPermissionRequirement(
    string ResourceType,
    string Action) : IAuthorizationRequirement;
