namespace Neg.Api.Authorization;

public sealed class RolePermission
{
    public Guid RoleId { get; set; }
    public Guid InstitutionId { get; set; }
    public string Permission { get; set; } = string.Empty;
}
