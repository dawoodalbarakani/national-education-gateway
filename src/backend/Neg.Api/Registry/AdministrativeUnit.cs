namespace Neg.Api.Registry;

public sealed class AdministrativeUnit
{
    public Guid Id { get; set; }
    public Guid TypeId { get; set; }
    public Guid? ParentId { get; set; }
    public Guid? ParentTypeId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public RegistryStatus Status { get; set; } = RegistryStatus.Active;
    public DateOnly ValidFrom { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);
    public DateOnly? ValidTo { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid Version { get; set; } = Guid.NewGuid();
}
