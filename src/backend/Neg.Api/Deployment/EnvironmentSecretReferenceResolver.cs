namespace Neg.Api.Deployment;

public sealed class EnvironmentSecretReferenceResolver : ISecretReferenceResolver
{
    private const string EnvironmentPrefix = "env://";

    public string? Resolve(string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference)
            || !reference.StartsWith(EnvironmentPrefix, StringComparison.Ordinal))
            return null;

        var key = reference[EnvironmentPrefix.Length..];
        if (string.IsNullOrWhiteSpace(key)
            || key.Contains('/') || key.Contains('\\') || key.Contains(':'))
            return null;

        // Resolve only process environment variables. Appsettings and database records
        // must never become an alternate place to store deployment secret values.
        return Environment.GetEnvironmentVariable(key);
    }
}
