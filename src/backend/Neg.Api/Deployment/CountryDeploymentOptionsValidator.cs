using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Neg.Api.Deployment;

public sealed class CountryDeploymentOptionsValidator(
    IConfiguration configuration,
    ISecretReferenceResolver secretResolver)
    : IValidateOptions<CountryDeploymentOptions>
{
    private static readonly Regex DeploymentIdPattern = new("^[a-z0-9][a-z0-9-]{1,31}$", RegexOptions.CultureInvariant);
    private static readonly Regex CountryCodePattern = new("^[A-Z]{2}$", RegexOptions.CultureInvariant);
    private static readonly Regex SecretEnvironmentKeyPattern = new("^[A-Z][A-Z0-9_]{2,127}$", RegexOptions.CultureInvariant);
    private static readonly Regex DatabaseIdentityPattern = new("^[a-z0-9][a-z0-9_]{2,62}$", RegexOptions.CultureInvariant);

    public ValidateOptionsResult Validate(string? name, CountryDeploymentOptions options)
    {
        if (!options.Enabled) return ValidateOptionsResult.Success;

        var failures = new List<string>();
        var deploymentId = options.DeploymentId ?? string.Empty;
        var countryCode = options.CountryCode ?? string.Empty;
        var secretNamespace = options.SecretNamespace ?? string.Empty;
        if (!DeploymentIdPattern.IsMatch(deploymentId))
            failures.Add("CountryDeployment:DeploymentId must be a lowercase deployment slug.");
        if (!CountryCodePattern.IsMatch(countryCode))
            failures.Add("CountryDeployment:CountryCode must be an uppercase ISO alpha-2 code.");
        else
        {
            try
            {
                if (!string.Equals(new RegionInfo(countryCode).TwoLetterISORegionName, countryCode, StringComparison.Ordinal))
                    failures.Add("CountryDeployment:CountryCode must be a recognized ISO alpha-2 region code.");
            }
            catch (ArgumentException)
            {
                failures.Add("CountryDeployment:CountryCode must be a recognized ISO alpha-2 region code.");
            }
        }
        if (string.IsNullOrWhiteSpace(options.CountryName)
            || options.CountryName.Trim().Length > 160
            || !string.Equals(options.CountryName, options.CountryName.Trim(), StringComparison.Ordinal))
            failures.Add("CountryDeployment:CountryName is required, trimmed, and must not exceed 160 characters.");

        ValidateHttpsOrigin(options.PublicOrigin, "CountryDeployment:PublicOrigin", failures);
        ValidateHttpsOrigin(options.ApiOrigin, "CountryDeployment:ApiOrigin", failures);
        var allowedOrigins = options.AllowedOrigins ?? [];
        if (allowedOrigins.Length == 0)
            failures.Add("CountryDeployment:AllowedOrigins must contain the country's trusted browser origins.");
        else
        {
            foreach (var origin in allowedOrigins)
                ValidateHttpsOrigin(origin, "CountryDeployment:AllowedOrigins", failures);
            if (!allowedOrigins.Any(origin => SameOrigin(origin, options.PublicOrigin)))
                failures.Add("CountryDeployment:AllowedOrigins must include PublicOrigin.");
        }

        try
        {
            if (string.IsNullOrWhiteSpace(options.DefaultCulture)) throw new CultureNotFoundException();
            _ = CultureInfo.GetCultureInfo(options.DefaultCulture);
        }
        catch (CultureNotFoundException) { failures.Add("CountryDeployment:DefaultCulture must be a supported culture name."); }
        var supportedCultures = options.SupportedCultures ?? [];
        foreach (var supportedCulture in supportedCultures)
        {
            try { _ = CultureInfo.GetCultureInfo(supportedCulture); }
            catch (CultureNotFoundException) { failures.Add("CountryDeployment:SupportedCultures contains an unsupported culture name."); }
        }
        if (supportedCultures.Length > 0
            && !supportedCultures.Contains(options.DefaultCulture, StringComparer.OrdinalIgnoreCase))
            failures.Add("CountryDeployment:SupportedCultures must include DefaultCulture.");
        try
        {
            if (string.IsNullOrWhiteSpace(options.TimeZoneId)) throw new TimeZoneNotFoundException();
            _ = TimeZoneInfo.FindSystemTimeZoneById(options.TimeZoneId);
        }
        catch (TimeZoneNotFoundException) { failures.Add("CountryDeployment:TimeZoneId must be a supported IANA or platform time-zone identifier."); }
        catch (InvalidTimeZoneException) { failures.Add("CountryDeployment:TimeZoneId contains invalid time-zone data."); }

        var databaseSuffix = $"{countryCode.ToLowerInvariant()}_{deploymentId.Replace('-', '_')}";
        var expectedDatabaseIdentity = $"neg_{databaseSuffix}";
        var expectedDatabaseUserIdentity = $"neg_{databaseSuffix}_app";
        if (string.IsNullOrWhiteSpace(options.DatabaseIdentity)
            || !DatabaseIdentityPattern.IsMatch(options.DatabaseIdentity)
            || !string.Equals(options.DatabaseIdentity, expectedDatabaseIdentity, StringComparison.Ordinal))
            failures.Add("CountryDeployment:DatabaseIdentity must be unique to this country and deployment ID.");
        if (string.IsNullOrWhiteSpace(options.DatabaseUserIdentity)
            || !DatabaseIdentityPattern.IsMatch(options.DatabaseUserIdentity)
            || !string.Equals(options.DatabaseUserIdentity, expectedDatabaseUserIdentity, StringComparison.Ordinal))
            failures.Add("CountryDeployment:DatabaseUserIdentity must be unique to this country and deployment ID.");

        var expectedSecretNamespace = $"neg/{countryCode.ToLowerInvariant()}/{deploymentId}";
        if (!string.Equals(secretNamespace, expectedSecretNamespace, StringComparison.Ordinal))
            failures.Add("CountryDeployment:SecretNamespace must be unique to this country and deployment.");

        if (!IsCountryEnvironmentReference(options.DatabaseSecretReference, countryCode, deploymentId))
            failures.Add("CountryDeployment:DatabaseSecretReference must use this country's deployment-specific env://NEG_{COUNTRY}_{DEPLOYMENT}_ prefix.");
        else
        {
            var referencedConnection = secretResolver.Resolve(options.DatabaseSecretReference);
            var runtimeConnection = configuration.GetConnectionString("NegDatabase");
            if (string.IsNullOrWhiteSpace(referencedConnection)
                || string.IsNullOrWhiteSpace(runtimeConnection)
                || !string.Equals(referencedConnection, runtimeConnection, StringComparison.Ordinal))
                failures.Add("CountryDeployment:DatabaseSecretReference must resolve to the runtime NegDatabase connection string.");
            else
            {
                try
                {
                    var databaseConnection = new NpgsqlConnectionStringBuilder(runtimeConnection);
                    if (!string.Equals(databaseConnection.Database, options.DatabaseIdentity, StringComparison.Ordinal))
                        failures.Add("CountryDeployment:DatabaseIdentity must match the database name in NegDatabase.");
                    if (!string.Equals(databaseConnection.Username, options.DatabaseUserIdentity, StringComparison.Ordinal))
                        failures.Add("CountryDeployment:DatabaseUserIdentity must match the database role in NegDatabase.");
                }
                catch (ArgumentException)
                {
                    failures.Add("ConnectionStrings:NegDatabase must be a valid PostgreSQL connection string.");
                }
            }
        }

        if (!IsValidEncryptionKeyReference(options.EncryptionKeyReference, secretNamespace))
            failures.Add("CountryDeployment:EncryptionKeyReference must point to a key inside the country deployment's vault namespace without embedded credentials or query data.");
        var keyRingPathIsIsolated = false;
        try
        {
            if (!string.IsNullOrWhiteSpace(options.DataProtectionKeyRingPath) && Path.IsPathRooted(options.DataProtectionKeyRingPath))
            {
                var pathSegments = Path.GetFullPath(options.DataProtectionKeyRingPath)
                    .Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
                keyRingPathIsIsolated = pathSegments.Contains(countryCode.ToLowerInvariant(), StringComparer.Ordinal)
                    && pathSegments.Contains(deploymentId, StringComparer.Ordinal);
            }
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            keyRingPathIsIsolated = false;
        }
        if (!keyRingPathIsIsolated)
            failures.Add("CountryDeployment:DataProtectionKeyRingPath must be an absolute, deployment-specific persistent volume path with country and deployment path segments.");
        if (!IsCountryEnvironmentReference(options.DataProtectionCertificatePathReference, countryCode, deploymentId))
            failures.Add("CountryDeployment:DataProtectionCertificatePathReference must use this country's deployment-specific environment secret prefix.");
        else
        {
            var certificatePath = secretResolver.Resolve(options.DataProtectionCertificatePathReference);
            if (string.IsNullOrWhiteSpace(certificatePath) || !Path.IsPathRooted(certificatePath))
                failures.Add("CountryDeployment:DataProtectionCertificatePathReference must resolve to an absolute mounted PFX certificate path.");
            else
            {
                var certificateFileName = Path.GetFileName(certificatePath).ToLowerInvariant();
                if (!certificateFileName.Contains(countryCode.ToLowerInvariant(), StringComparison.Ordinal)
                    || !certificateFileName.Contains(deploymentId, StringComparison.Ordinal))
                    failures.Add("CountryDeployment:DataProtectionCertificatePathReference must resolve to a country-and-deployment-specific PFX file.");
            }
        }
        if (!IsCountryEnvironmentReference(options.DataProtectionCertificatePasswordReference, countryCode, deploymentId))
            failures.Add("CountryDeployment:DataProtectionCertificatePasswordReference must use this country's deployment-specific environment secret prefix.");
        else if (string.IsNullOrWhiteSpace(secretResolver.Resolve(options.DataProtectionCertificatePasswordReference)))
            failures.Add("CountryDeployment:DataProtectionCertificatePasswordReference does not resolve to an injected certificate password.");

        if (string.IsNullOrWhiteSpace(options.InfrastructureRegion)
            || !DeploymentIdPattern.IsMatch(options.InfrastructureRegion.ToLowerInvariant()))
            failures.Add("CountryDeployment:InfrastructureRegion must be a lowercase infrastructure-region identifier.");
        var expectedStorageNamespace = $"neg-{countryCode.ToLowerInvariant()}-{deploymentId}-storage";
        if (!string.Equals(options.StorageNamespace, expectedStorageNamespace, StringComparison.Ordinal))
            failures.Add("CountryDeployment:StorageNamespace must be unique to this country and deployment.");
        if (options.DeploymentEnvironment is not ("Development" or "Staging" or "Production"))
            failures.Add("CountryDeployment:DeploymentEnvironment must be Development, Staging, or Production.");

        ValidateIdentityProviderSecrets(countryCode, deploymentId, failures);
        ValidateIntegrations(options, failures, countryCode, deploymentId);
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private void ValidateIdentityProviderSecrets(string countryCode, string deploymentId, ICollection<string> failures)
    {
        foreach (var provider in configuration.GetSection("Authentication:OidcProviders").GetChildren())
        {
            if (!provider.GetValue("Enabled", true)) continue;
            var secretReference = provider["ClientSecretReference"];
            if (!string.IsNullOrWhiteSpace(provider["ClientSecret"]))
                failures.Add($"Authentication:OidcProviders:{provider.Key}:ClientSecret must not contain inline secret material in country deployment mode.");
            if (!IsCountryEnvironmentReference(secretReference, countryCode, deploymentId))
            {
                failures.Add($"Authentication:OidcProviders:{provider.Key}:ClientSecretReference must use this country's deployment-specific environment secret prefix; direct ClientSecret values are not allowed.");
                continue;
            }
            if (string.IsNullOrWhiteSpace(secretResolver.Resolve(secretReference)))
                failures.Add($"Authentication:OidcProviders:{provider.Key}:ClientSecretReference does not resolve to an injected secret.");
        }
    }

    private void ValidateIntegrations(CountryDeploymentOptions options, ICollection<string> failures, string countryCode, string deploymentId)
    {
        foreach (var (name, integration) in options.Integrations ?? new Dictionary<string, CountryIntegrationProfile>())
        {
            if (!integration.Enabled) continue;
            if (!DeploymentIdPattern.IsMatch(name.ToLowerInvariant()))
                failures.Add($"CountryDeployment:Integrations:{name} has an invalid integration key.");
            ValidateHttpsOrigin(integration.Endpoint, $"CountryDeployment:Integrations:{name}:Endpoint", failures, allowPath: true);
            if (!IsCountryEnvironmentReference(integration.CredentialSecretReference, countryCode, deploymentId))
            {
                failures.Add($"CountryDeployment:Integrations:{name}:CredentialSecretReference must use this country's deployment-specific environment secret prefix.");
                continue;
            }
            if (string.IsNullOrWhiteSpace(secretResolver.Resolve(integration.CredentialSecretReference)))
                failures.Add($"CountryDeployment:Integrations:{name}:CredentialSecretReference does not resolve to an injected secret.");
        }
    }


    private static bool IsValidEncryptionKeyReference(string? reference, string secretNamespace)
    {
        if (string.IsNullOrWhiteSpace(secretNamespace)
            || !Uri.TryCreate(reference, UriKind.Absolute, out var uri)
            || uri.Scheme != "vault"
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
            return false;

        var expectedPrefix = $"/{secretNamespace[(secretNamespace.IndexOf('/') + 1)..]}/keys/";
        return string.Equals(uri.Host, "neg", StringComparison.OrdinalIgnoreCase)
            && uri.AbsolutePath.StartsWith(expectedPrefix, StringComparison.Ordinal)
            && uri.AbsolutePath.Length > expectedPrefix.Length;
    }

    private static bool IsCountryEnvironmentReference(string? reference, string countryCode, string deploymentId)
    {
        if (string.IsNullOrWhiteSpace(reference) || !reference.StartsWith("env://", StringComparison.Ordinal)) return false;
        var key = reference["env://".Length..];
        var deploymentPrefix = deploymentId.Replace('-', '_').ToUpperInvariant();
        return SecretEnvironmentKeyPattern.IsMatch(key)
            && key.StartsWith($"NEG_{countryCode}_{deploymentPrefix}_", StringComparison.Ordinal);
    }

    private static void ValidateHttpsOrigin(string? value, string key, ICollection<string> failures, bool allowPath = false)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment)
            || (!allowPath && uri.AbsolutePath != "/"))
            failures.Add($"{key} must be an absolute HTTPS origin without credentials, query, or fragment.");
    }

    private static bool SameOrigin(string first, string second) =>
        Uri.TryCreate(first, UriKind.Absolute, out var firstUri)
        && Uri.TryCreate(second, UriKind.Absolute, out var secondUri)
        && string.Equals(firstUri.GetLeftPart(UriPartial.Authority), secondUri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase);
}
