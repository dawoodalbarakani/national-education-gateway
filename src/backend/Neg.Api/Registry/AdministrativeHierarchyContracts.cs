namespace Neg.Api.Registry;

public sealed record AdministrativeUnitTypeRequest(
    string Key,
    string Name,
    int LevelOrder,
    Guid? ParentTypeId = null);

public sealed record AdministrativeUnitRequest(
    Guid TypeId,
    Guid? ParentId,
    string Code,
    string Name,
    DateOnly? ValidFrom = null,
    DateOnly? ValidTo = null);

public sealed record AdministrativeUnitUpdateRequest(
    string Name,
    RegistryStatus Status,
    DateOnly? ValidTo = null);

public sealed record AdministrativeUnitMoveRequest(Guid? ParentId, string Reason);
