namespace Neg.Api.Authorization;

public sealed class InstitutionRole
{
    public Guid Id { get; set; }
    public Guid InstitutionId { get; set; }
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsSystemRole { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
