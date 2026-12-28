using System.Text.RegularExpressions;

namespace Neg.Api.Identity;

public sealed record OidcProvider(
    string Name,
    string Scheme,
    string Authority,
    string ClientId,
    string ClientSecret,
    string CallbackPath);

public sealed class OidcProviderRegistry
{
    private static readonly Regex ValidName = new("^[a-z0-9][a-z0-9-]{0,31}$", RegexOptions.CultureInvariant);
    private readonly IReadOnlyDictionary<string, OidcProvider> _providers;

    public OidcProviderRegistry(IConfiguration configuration)
    {
        var providers = new Dictionary<string, OidcProvider>(StringComparer.OrdinalIgnoreCase);
        foreach (var section in configuration.GetSection("Authentication:OidcProviders").GetChildren())
        {
            if (!section.GetValue("Enabled", true))
            {
                continue;
            }

            var name = section.Key;
            if (!ValidName.IsMatch(name))
            {
                throw new InvalidOperationException($"OIDC provider name '{name}' is invalid.");
            }

            var authority = section["Authority"];
            var clientId = section["ClientId"];
            var clientSecret = section["ClientSecret"];
            if (string.IsNullOrWhiteSpace(authority)
                || !Uri.TryCreate(authority, UriKind.Absolute, out var authorityUri)
                || authorityUri.Scheme != Uri.UriSchemeHttps)
            {
                throw new InvalidOperationException($"OIDC provider '{name}' must have an absolute HTTPS Authority.");
            }

            if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
            {
                throw new InvalidOperationException($"OIDC provider '{name}' requires ClientId and ClientSecret.");
            }

            var callbackPath = $"/signin-oidc/{name}";
            providers.Add(name, new OidcProvider(
                name,
                $"neg-oidc-{name}",
                authorityUri.AbsoluteUri.TrimEnd('/'),
                clientId,
                clientSecret,
                callbackPath));
        }

        _providers = providers;
    }

    public IReadOnlyCollection<OidcProvider> Providers => _providers.Values.ToArray();

    public bool TryGet(string name, out OidcProvider provider) =>
        _providers.TryGetValue(name, out provider!);
}
