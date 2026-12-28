namespace Neg.Api.Authorization;

public sealed class MembershipRole
{
    public Guid MembershipId { get; set; }
    public Guid RoleId { get; set; }
    public Guid InstitutionId { get; set; }
}
