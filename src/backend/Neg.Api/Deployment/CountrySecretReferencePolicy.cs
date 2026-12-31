namespace Neg.Api.Deployment;

public static class CountrySecretReferencePolicy
{
    private static readonly HashSet<string> SupportedSchemes =
        ["vault", "aws-secretsmanager", "azure-keyvault", "gcp-secretmanager"];

    public static bool IsAllowed(string? reference, CountryDeploymentOptions deployment)
    {
        if (string.IsNullOrWhiteSpace(reference)) return false;
        if (!Uri.TryCreate(reference.Trim(), UriKind.Absolute, out var uri)
            || !SupportedSchemes.Contains(uri.Scheme)
            || string.IsNullOrWhiteSpace(uri.Host)
            || uri.AbsolutePath.Length <= 1
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
            return false;

        if (!deployment.Enabled) return true;
        if (string.IsNullOrWhiteSpace(deployment.SecretNamespace)) return false;
        var namespaceSegments = deployment.SecretNamespace.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (namespaceSegments.Length != 3 || !string.Equals(namespaceSegments[0], "neg", StringComparison.Ordinal))
            return false;

        var pathSegments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var namespacePathMatches = ContainsSegments(pathSegments, namespaceSegments);
        var namespaceSlug = string.Join("-", namespaceSegments);
        var namespaceSlugMatches = pathSegments.Any(segment =>
            string.Equals(segment, namespaceSlug, StringComparison.OrdinalIgnoreCase)
            || segment.StartsWith(namespaceSlug + "-", StringComparison.OrdinalIgnoreCase));

        return uri.Scheme switch
        {
            "vault" => string.Equals(uri.Host, "neg", StringComparison.OrdinalIgnoreCase)
                && pathSegments.Length >= 2
                && string.Equals(pathSegments[0], namespaceSegments[1], StringComparison.OrdinalIgnoreCase)
                && string.Equals(pathSegments[1], namespaceSegments[2], StringComparison.OrdinalIgnoreCase),
            "aws-secretsmanager" => namespacePathMatches,
            "azure-keyvault" or "gcp-secretmanager" => namespacePathMatches || namespaceSlugMatches,
            _ => false
        };
    }

    private static bool ContainsSegments(string[] source, string[] expected)
    {
        if (expected.Length > source.Length) return false;
        for (var start = 0; start <= source.Length - expected.Length; start++)
        {
            var matches = true;
            for (var index = 0; index < expected.Length; index++)
            {
                if (!string.Equals(source[start + index], expected[index], StringComparison.OrdinalIgnoreCase))
                {
                    matches = false;
                    break;
                }
            }
            if (matches) return true;
        }
        return false;
    }
}
