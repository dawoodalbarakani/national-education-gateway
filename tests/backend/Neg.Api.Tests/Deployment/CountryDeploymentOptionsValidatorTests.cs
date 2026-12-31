using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Neg.Api.Deployment;
using Neg.Api.Identity;

namespace Neg.Api.Tests.Deployment;

public sealed class CountryDeploymentOptionsValidatorTests
{
    [Fact]
    public void Disabled_profile_keeps_existing_single_country_deployments_compatible()
    {
        var validator = CreateValidator(new ConfigurationBuilder().Build());
        var result = validator.Validate(Options.DefaultName, new CountryDeploymentOptions());
        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Enabled_profile_requires_complete_country_isolation_metadata()
    {
        var validator = CreateValidator(new ConfigurationBuilder().Build());
        var result = validator.Validate(Options.DefaultName, new CountryDeploymentOptions { Enabled = true });
        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, failure => failure.Contains("CountryCode", StringComparison.Ordinal));
        Assert.Contains(result.Failures!, failure => failure.Contains("DatabaseIdentity", StringComparison.Ordinal));
        Assert.Contains(result.Failures!, failure => failure.Contains("EncryptionKeyReference", StringComparison.Ordinal));
    }

    [Fact]
    public void Valid_country_profile_accepts_country_scoped_database_and_secret_references()
    {
        var configuration = CreateConfiguration();
        var validator = CreateValidator(configuration);
        var result = validator.Validate(Options.DefaultName, CreateValidOptions());
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Failures ?? []));
    }

    [Fact]
    public void Supported_cultures_must_be_valid_and_include_the_default_culture()
    {
        var configuration = CreateConfiguration();
        var options = CreateValidOptions();
        options.SupportedCultures = ["en", "not-a-culture"];
        var result = CreateValidator(configuration).Validate(Options.DefaultName, options);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, failure => failure.Contains("SupportedCultures", StringComparison.Ordinal));
    }

    [Fact]
    public void Rejects_database_secret_reference_from_another_country()
    {
        var configuration = CreateConfiguration();
        var options = CreateValidOptions();
        options.DatabaseSecretReference = "env://NEG_SA_PRODUCTION_DATABASE_URL";
        var result = CreateValidator(configuration).Validate(Options.DefaultName, options);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, failure => failure.Contains("DatabaseSecretReference", StringComparison.Ordinal));
    }

    [Fact]
    public void Rejects_secret_reference_from_another_deployment_of_the_same_country()
    {
        var configuration = CreateConfiguration();
        var options = CreateValidOptions();
        options.DatabaseSecretReference = "env://NEG_YE_STAGING_DATABASE_URL";
        var result = CreateValidator(configuration).Validate(Options.DefaultName, options);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, failure => failure.Contains("DatabaseSecretReference", StringComparison.Ordinal));
    }

    [Fact]
    public void Rejects_runtime_database_that_does_not_match_the_country_database_reference()
    {
        var values = CreateConfigurationValues();
        var sharedDatabase = "Host=localhost;Database=neg_shared;Username=neg;Password=test-only";
        values["ConnectionStrings:NegDatabase"] = sharedDatabase;
        values["NEG_YE_PRODUCTION_DATABASE_URL"] = sharedDatabase;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var result = CreateValidator(configuration).Validate(Options.DefaultName, CreateValidOptions());
        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, failure => failure.Contains("DatabaseIdentity", StringComparison.Ordinal));
    }

    [Fact]
    public void Rejects_database_role_shared_with_another_country_or_deployment()
    {
        var values = CreateConfigurationValues();
        var sharedRoleConnection = "Host=db.example.test;Port=5432;Database=neg_ye_production;Username=neg_shared_app;Password=test-only";
        values["ConnectionStrings:NegDatabase"] = sharedRoleConnection;
        values["NEG_YE_PRODUCTION_DATABASE_URL"] = sharedRoleConnection;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var result = CreateValidator(configuration).Validate(Options.DefaultName, CreateValidOptions());
        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, failure => failure.Contains("DatabaseUserIdentity", StringComparison.Ordinal));
    }

    [Fact]
    public void Rejects_encryption_key_references_with_query_or_embedded_credentials()
    {
        var configuration = CreateConfiguration();
        var options = CreateValidOptions();
        options.EncryptionKeyReference = "vault://user@neg/ye/production/keys/data-protection?token=inline";
        var result = CreateValidator(configuration).Validate(Options.DefaultName, options);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, failure => failure.Contains("EncryptionKeyReference", StringComparison.Ordinal));
    }

    [Fact]
    public void Rejects_non_https_country_origins_and_cross_country_integration_secrets()
    {
        var configuration = CreateConfiguration();
        var options = CreateValidOptions();
        options.ApiOrigin = "http://api.example.test";
        options.Integrations["sis"].CredentialSecretReference = "env://NEG_SA_PRODUCTION_SIS_SECRET";
        var result = CreateValidator(configuration).Validate(Options.DefaultName, options);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, failure => failure.Contains("ApiOrigin", StringComparison.Ordinal));
        Assert.Contains(result.Failures!, failure => failure.Contains("CredentialSecretReference", StringComparison.Ordinal));
    }

    [Fact]
    public void Oidc_registry_resolves_country_scoped_client_secret_references()
    {
        var configuration = CreateConfiguration();
        var resolver = new ConfigurationSecretReferenceResolver(configuration);
        var registry = new OidcProviderRegistry(configuration, resolver, requireSecretReferences: true);
        var provider = Assert.Single(registry.Providers);
        Assert.Equal("neg-oidc-entra", provider.Scheme);
        Assert.Equal("not-a-real-secret", provider.ClientSecret);
    }

    [Fact]
    public void Rejects_inline_oidc_secret_even_when_a_secret_reference_is_configured()
    {
        var values = CreateConfigurationValues();
        values["Authentication:OidcProviders:entra:ClientSecret"] = "not-a-real-secret";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var result = CreateValidator(configuration).Validate(Options.DefaultName, CreateValidOptions());
        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, failure => failure.Contains("inline secret material", StringComparison.Ordinal));
    }

    [Fact]
    public void Environment_secret_resolver_rejects_non_environment_reference_schemes()
    {
        var resolver = new EnvironmentSecretReferenceResolver();
        var key = $"NEG_TEST_{Guid.NewGuid():N}".ToUpperInvariant();
        Environment.SetEnvironmentVariable(key, "injected-test-value");
        try
        {
            Assert.Equal("injected-test-value", resolver.Resolve($"env://{key}"));
            Assert.Null(resolver.Resolve("vault://neg/ye/production/keys/data-protection"));
            Assert.Null(resolver.Resolve("env://NEG_YE_MISSING_SECRET"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(key, null);
        }
    }

    [Fact]
    public void Environment_secret_resolver_does_not_read_secret_values_from_appsettings_providers()
    {
        var key = $"NEG_TEST_CONFIG_ONLY_{Guid.NewGuid():N}".ToUpperInvariant();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [key] = "config-only-secret" })
            .Build();
        Assert.Null(new EnvironmentSecretReferenceResolver().Resolve($"env://{key}"));
        Assert.Equal("config-only-secret", configuration[key]);
    }

    [Fact]
    public void Rejects_oidc_client_secrets_embedded_in_provider_configuration()
    {
        var values = CreateConfigurationValues();
        values["Authentication:OidcProviders:entra:Enabled"] = "true";
        values["Authentication:OidcProviders:entra:Authority"] = "https://identity.example.test";
        values["Authentication:OidcProviders:entra:ClientId"] = "neg-country-client";
        values.Remove("Authentication:OidcProviders:entra:ClientSecretReference");
        values["Authentication:OidcProviders:entra:ClientSecret"] = "not-a-real-secret";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var result = CreateValidator(configuration).Validate(Options.DefaultName, CreateValidOptions());
        Assert.False(result.Succeeded);
        Assert.Contains(result.Failures!, failure => failure.Contains("ClientSecretReference", StringComparison.Ordinal));
    }


    private static CountryDeploymentOptionsValidator CreateValidator(IConfiguration configuration) =>
        new(configuration, new ConfigurationSecretReferenceResolver(configuration));

    private sealed class ConfigurationSecretReferenceResolver(IConfiguration configuration) : ISecretReferenceResolver
    {
        public string? Resolve(string? reference)
        {
            if (string.IsNullOrWhiteSpace(reference) || !reference.StartsWith("env://", StringComparison.Ordinal)) return null;
            return configuration[reference["env://".Length..]];
        }
    }

    private static CountryDeploymentOptions CreateValidOptions() => new()
    {
        Enabled = true,
        DeploymentId = "production",
        CountryCode = "YE",
        CountryName = "Example Country",
        PublicOrigin = "https://portal.example.test",
        ApiOrigin = "https://api.example.test",
        AllowedOrigins = ["https://portal.example.test"],
        DefaultCulture = "ar-YE",
        SupportedCultures = ["ar-YE", "en"],
        TimeZoneId = "Asia/Aden",
        DatabaseIdentity = "neg_ye_production",
        DatabaseUserIdentity = "neg_ye_production_app",
        DatabaseSecretReference = "env://NEG_YE_PRODUCTION_DATABASE_URL",
        SecretNamespace = "neg/ye/production",
        EncryptionKeyReference = "vault://neg/ye/production/keys/data-protection",
        DataProtectionKeyRingPath = "/var/lib/neg/ye/production/keys",
        DataProtectionCertificatePathReference = "env://NEG_YE_PRODUCTION_DATA_PROTECTION_CERT_PATH",
        DataProtectionCertificatePasswordReference = "env://NEG_YE_PRODUCTION_DATA_PROTECTION_CERT_PASSWORD",
        InfrastructureRegion = "country-region-1",
        StorageNamespace = "neg-ye-production-storage",
        DeploymentEnvironment = "Production",
        Integrations = new Dictionary<string, CountryIntegrationProfile>(StringComparer.OrdinalIgnoreCase)
        {
            ["sis"] = new() { Enabled = true, Endpoint = "https://sis.example.test/api", CredentialSecretReference = "env://NEG_YE_PRODUCTION_SIS_CLIENT_SECRET" }
        }
    };

    private static IConfiguration CreateConfiguration() =>
        new ConfigurationBuilder().AddInMemoryCollection(CreateConfigurationValues()).Build();

    private static Dictionary<string, string?> CreateConfigurationValues() => new()
    {
        ["ConnectionStrings:NegDatabase"] = "Host=db.example.test;Port=5432;Database=neg_ye_production;Username=neg_ye_production_app;Password=test-only",
        ["NEG_YE_PRODUCTION_DATABASE_URL"] = "Host=db.example.test;Port=5432;Database=neg_ye_production;Username=neg_ye_production_app;Password=test-only",
        ["NEG_YE_PRODUCTION_DATA_PROTECTION_CERT_PATH"] = "/run/secrets/neg_ye_production_data_protection.pfx",
        ["NEG_YE_PRODUCTION_DATA_PROTECTION_CERT_PASSWORD"] = "test-only-password",
        ["NEG_YE_PRODUCTION_SIS_CLIENT_SECRET"] = "not-a-real-secret",
        ["NEG_YE_PRODUCTION_OIDC_ENTRA_CLIENT_SECRET"] = "not-a-real-secret",
        ["Authentication:OidcProviders:entra:Enabled"] = "true",
        ["Authentication:OidcProviders:entra:Authority"] = "https://identity.example.test",
        ["Authentication:OidcProviders:entra:ClientId"] = "neg-country-client",
        ["Authentication:OidcProviders:entra:ClientSecretReference"] = "env://NEG_YE_PRODUCTION_OIDC_ENTRA_CLIENT_SECRET"
    };
}
