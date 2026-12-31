using System.Globalization;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Neg.Api.Deployment;

public static class CountryDeploymentRegistration
{
    public static WebApplicationBuilder AddCountryDeployment(this WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton<ISecretReferenceResolver, EnvironmentSecretReferenceResolver>();
        builder.Services.AddSingleton<IValidateOptions<CountryDeploymentOptions>, CountryDeploymentOptionsValidator>();
        builder.Services.AddOptions<CountryDeploymentOptions>()
            .BindConfiguration(CountryDeploymentOptions.SectionName)
            .ValidateOnStart();
        builder.Services.AddHealthChecks()
            .AddCheck<CountryDeploymentProfileHealthCheck>("country-deployment-profile", tags: ["ready"]);

        var deployment = builder.Configuration.GetSection(CountryDeploymentOptions.SectionName)
            .Get<CountryDeploymentOptions>() ?? new CountryDeploymentOptions();
        if (!deployment.Enabled) return builder;

        var secretResolver = new EnvironmentSecretReferenceResolver();
        var validation = new CountryDeploymentOptionsValidator(builder.Configuration, secretResolver)
            .Validate(Options.DefaultName, deployment);
        if (validation.Failed)
            throw new OptionsValidationException(Options.DefaultName, typeof(CountryDeploymentOptions), validation.Failures ?? []);

        var configuredCultures = deployment.SupportedCultures ?? [];
        var cultureNames = configuredCultures.Length == 0 ? [deployment.DefaultCulture] : configuredCultures;
        var cultures = cultureNames.Select(CultureInfo.GetCultureInfo).ToList();
        builder.Services.Configure<RequestLocalizationOptions>(options =>
        {
            options.DefaultRequestCulture = new RequestCulture(deployment.DefaultCulture);
            options.SupportedCultures = cultures;
            options.SupportedUICultures = cultures;
            options.ApplyCurrentCultureToResponseHeaders = true;
        });

        var certificatePath = secretResolver.Resolve(deployment.DataProtectionCertificatePathReference);
        var certificatePassword = secretResolver.Resolve(deployment.DataProtectionCertificatePasswordReference);
        if (string.IsNullOrWhiteSpace(certificatePath) || !Path.IsPathRooted(certificatePath) || !File.Exists(certificatePath))
            throw new InvalidOperationException("The country deployment data-protection certificate must be mounted at the configured secret path.");
        if (string.IsNullOrWhiteSpace(certificatePassword))
            throw new InvalidOperationException("The country deployment data-protection certificate password must be injected through its secret reference.");

        var certificate = X509CertificateLoader.LoadPkcs12FromFile(
            certificatePath, certificatePassword, X509KeyStorageFlags.EphemeralKeySet);
        if (!certificate.HasPrivateKey)
            throw new InvalidOperationException("The country deployment data-protection certificate must include a private key.");
        if (certificate.NotBefore.ToUniversalTime() > DateTime.UtcNow
            || certificate.NotAfter.ToUniversalTime() <= DateTime.UtcNow)
            throw new InvalidOperationException("The country deployment data-protection certificate is not currently valid.");
        using (var publicKey = certificate.GetRSAPublicKey())
        {
            if (publicKey is null)
                throw new InvalidOperationException("The country deployment data-protection certificate must contain an RSA key pair.");
        }

        Directory.CreateDirectory(deployment.DataProtectionKeyRingPath);
        builder.Services.AddDataProtection()
            .SetApplicationName($"neg:{deployment.CountryCode}:{deployment.DeploymentId}")
            .PersistKeysToFileSystem(new DirectoryInfo(deployment.DataProtectionKeyRingPath))
            .ProtectKeysWithCertificate(certificate);

        return builder;
    }
}
