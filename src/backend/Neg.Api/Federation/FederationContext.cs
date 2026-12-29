namespace Neg.Api.Federation;

public sealed class FederationContext : IFederationContext
{
    private HashSet<string> _scopes = new(StringComparer.Ordinal);
    public bool IsAuthenticated => PartnerId.HasValue && InstitutionId.HasValue;
    public Guid? PartnerId { get; private set; }
    public Guid? InstitutionId { get; private set; }
    public IReadOnlySet<string> Scopes => _scopes;

    internal void Bind(Guid partnerId, Guid institutionId, IEnumerable<string> scopes)
    {
        if (partnerId == Guid.Empty || institutionId == Guid.Empty)
            throw new ArgumentException("Federation identity identifiers must be non-empty.");
        if (IsAuthenticated && (PartnerId != partnerId || InstitutionId != institutionId))
            throw new InvalidOperationException("Federation context cannot be rebound within a request.");
        PartnerId = partnerId;
        InstitutionId = institutionId;
        _scopes = scopes.ToHashSet(StringComparer.Ordinal);
    }

    public bool HasScope(string scope) => IsAuthenticated && _scopes.Contains(scope);
}
