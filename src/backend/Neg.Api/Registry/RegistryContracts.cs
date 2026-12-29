namespace Neg.Api.Registry;

public sealed record CountryDeploymentProfileRequest(
    string CountryCode,
    string CountryName,
    string TimeZoneId);

public sealed record MinistryAuthorityRequest(
    string Code,
    string Name,
    DateOnly? ValidFrom = null,
    DateOnly? ValidTo = null);

public sealed record RegistryTransitionRequest(string Reason);
