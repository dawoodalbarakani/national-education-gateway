namespace Neg.Api.Federation;

public interface IFederationContext
{
    bool IsAuthenticated { get; }
    Guid? PartnerId { get; }
    Guid? InstitutionId { get; }
    IReadOnlySet<string> Scopes { get; }
    bool HasScope(string scope);
}
