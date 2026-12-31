namespace Neg.Api.Deployment;

public sealed class CountryDeploymentOptions
{
    public const string SectionName = "CountryDeployment";

    public bool Enabled { get; set; }
    public string DeploymentId { get; set; } = string.Empty;
    public string CountryCode { get; set; } = string.Empty;
    public string CountryName { get; set; } = string.Empty;
    public string PublicOrigin { get; set; } = string.Empty;
    public string ApiOrigin { get; set; } = string.Empty;
    public string[] AllowedOrigins { get; set; } = [];
    public string DefaultCulture { get; set; } = "ar";
    public string[] SupportedCultures { get; set; } = [];
    public string TimeZoneId { get; set; } = "UTC";
    public string DatabaseIdentity { get; set; } = string.Empty;
    public string DatabaseUserIdentity { get; set; } = string.Empty;
    public string DatabaseSecretReference { get; set; } = string.Empty;
    public string SecretNamespace { get; set; } = string.Empty;
    public string EncryptionKeyReference { get; set; } = string.Empty;
    public string DataProtectionKeyRingPath { get; set; } = string.Empty;
    public string DataProtectionCertificatePathReference { get; set; } = string.Empty;
    public string DataProtectionCertificatePasswordReference { get; set; } = string.Empty;
    public string InfrastructureRegion { get; set; } = string.Empty;
    public string StorageNamespace { get; set; } = string.Empty;
    public string DeploymentEnvironment { get; set; } = string.Empty;
    public Dictionary<string, CountryIntegrationProfile> Integrations { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class CountryIntegrationProfile
{
    public bool Enabled { get; set; }
    public string Endpoint { get; set; } = string.Empty;
    public string CredentialSecretReference { get; set; } = string.Empty;
}
