namespace Neg.Api.Registry;

public sealed record EducationalInstitutionTypeRequest(string Key, string Name);

public sealed record EducationalInstitutionRequest(
    string Code,
    string OfficialName,
    string DisplayName,
    Guid InstitutionTypeId,
    Guid MinistryAuthorityId,
    Guid? AdministrativeUnitId,
    InstitutionOwnershipType OwnershipType,
    string OwnerName,
    DateOnly? ValidFrom = null,
    DateOnly? ValidTo = null);

public sealed record EducationalInstitutionUpdateRequest(
    string OfficialName,
    string DisplayName,
    Guid InstitutionTypeId,
    Guid MinistryAuthorityId,
    Guid? AdministrativeUnitId,
    InstitutionOwnershipType OwnershipType,
    string OwnerName,
    string Reason);

public sealed record EducationalInstitutionTransitionRequest(string Reason);
