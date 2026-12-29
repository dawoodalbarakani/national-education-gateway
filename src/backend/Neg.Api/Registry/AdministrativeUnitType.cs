namespace Neg.Api.Registry;

public sealed class AdministrativeUnitType
{
    public Guid Id { get; set; }
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int LevelOrder { get; set; }
    public Guid? ParentTypeId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
