namespace Neg.Api.Authorization;

public sealed class InstitutionTenantContext : IInstitutionTenantContext
{
    public Guid? InstitutionId { get; private set; }
    public Guid? UserId { get; private set; }
    public bool IsResolved => InstitutionId.HasValue && UserId.HasValue;

    internal void Bind(Guid institutionId, Guid userId)
    {
        if (institutionId == Guid.Empty || userId == Guid.Empty)
            throw new ArgumentException("Tenant context identifiers must be non-empty.");
        if (IsResolved && (InstitutionId != institutionId || UserId != userId))
            throw new InvalidOperationException("Tenant context cannot be rebound within a request.");
        InstitutionId = institutionId;
        UserId = userId;
    }
}
