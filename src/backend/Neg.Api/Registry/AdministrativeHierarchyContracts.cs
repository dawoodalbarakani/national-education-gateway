namespace Neg.Api.Registry;

public sealed record AdministrativeUnitTypeRequest(
    string Code,
    string Name,
    Guid? ParentTypeId = null);

public sealed record AdministrativeUnitRequest(
    Guid TypeId,
    Guid? ParentId,
    string Code,
    string Name,
    DateOnly? ValidFrom = null,
    DateOnly? ValidTo = null);
