namespace Neg.Api.Authorization;

public interface IInstitutionTenantContext
{
    Guid? InstitutionId { get; }
    Guid? UserId { get; }
    bool IsResolved { get; }
}
