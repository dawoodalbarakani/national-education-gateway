namespace Neg.Api.Registry;

public sealed record OrganizationLifecycleRequest(
    string Action,
    string Reason,
    Guid? TargetId = null);
