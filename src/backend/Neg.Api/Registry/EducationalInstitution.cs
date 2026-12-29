namespace Neg.Api.Registry;

public sealed class EducationalInstitution
{
    public Guid Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string OfficialName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public Guid InstitutionTypeId { get; set; }
    public Guid MinistryAuthorityId { get; set; }
    public Guid? AdministrativeUnitId { get; set; }
    public InstitutionOwnershipType OwnershipType { get; set; }
    public string OwnerName { get; set; } = string.Empty;
    public RegistryStatus Status { get; set; } = RegistryStatus.Active;
    public DateOnly ValidFrom { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);
    public DateOnly? ValidTo { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid Version { get; set; } = Guid.NewGuid();
    public Guid? MergedIntoId { get; set; }
}
