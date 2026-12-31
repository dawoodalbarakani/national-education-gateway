using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Neg.Api.Persistence;
using Neg.Api.Registry;

namespace Neg.Api.Deployment;

public sealed class CountryDeploymentProfileHealthCheck(
    NegDbContext database,
    IOptions<CountryDeploymentOptions> deploymentOptions) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var deployment = deploymentOptions.Value;
        if (!deployment.Enabled)
            return HealthCheckResult.Healthy("Country deployment profile enforcement is disabled for legacy mode.");

        var profile = await database.CountryDeploymentProfiles.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == 1, cancellationToken);
        if (profile is null)
            return HealthCheckResult.Unhealthy("The country registry profile has not been initialized.");

        if (profile.Status != RegistryStatus.Active
            || !string.Equals(profile.CountryCode, deployment.CountryCode, StringComparison.Ordinal)
            || !string.Equals(profile.CountryName, deployment.CountryName, StringComparison.Ordinal)
            || !string.Equals(profile.TimeZoneId, deployment.TimeZoneId, StringComparison.Ordinal))
        {
            return HealthCheckResult.Unhealthy("The database country registry profile does not match the deployment profile.");
        }

        return HealthCheckResult.Healthy("The database country profile matches the deployment profile.",
            new Dictionary<string, object> { ["countryCode"] = deployment.CountryCode });
    }
}
