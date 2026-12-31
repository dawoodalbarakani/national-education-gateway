using Neg.Api.Deployment;

namespace Neg.Api.Tests.Deployment;

public sealed class CountrySecretReferencePolicyTests
{
    [Theory]
    [InlineData("vault://neg/ye/production/connectors/sis")]
    [InlineData("aws-secretsmanager://region/neg/ye/production/connectors/sis")]
    [InlineData("azure-keyvault://vault-name/secrets/neg-ye-production-sis")]
    [InlineData("gcp-secretmanager://project/secrets/neg-ye-production-sis/versions/latest")]
    public void Accepts_connector_credentials_references_inside_the_country_namespace(string reference)
    {
        Assert.True(CountrySecretReferencePolicy.IsAllowed(reference, EnabledDeployment()));
    }

    [Theory]
    [InlineData("vault://neg/sa/sa-production/connectors/sis")]
    [InlineData("vault://neg/ye/staging/connectors/sis")]
    [InlineData("aws-secretsmanager://region/shared/connectors/sis")]
    [InlineData("azure-keyvault://vault-name/secrets/xneg-ye-production-sis")]
    [InlineData("https://secrets.example.test/neg/ye/production/sis")]
    [InlineData("vault://neg/ye/production/connectors/sis?token=inline")]
    public void Rejects_connector_credentials_references_outside_the_country_namespace(string reference)
    {
        Assert.False(CountrySecretReferencePolicy.IsAllowed(reference, EnabledDeployment()));
    }

    [Fact]
    public void Legacy_mode_keeps_supported_secret_reference_schemes_compatible()
    {
        Assert.True(CountrySecretReferencePolicy.IsAllowed(
            "vault://shared/legacy/connectors/sis", new CountryDeploymentOptions()));
    }

    private static CountryDeploymentOptions EnabledDeployment() => new()
    {
        Enabled = true,
        SecretNamespace = "neg/ye/production"
    };
}
