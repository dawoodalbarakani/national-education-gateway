using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Neg.Api.Authorization;
using Neg.Api.Connectors;
using Neg.Api.Identity;
using Neg.Api.Persistence;
using Neg.Api.Registry;

namespace Neg.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class ConnectorLifecycleTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;

    public ConnectorLifecycleTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Connector_lifecycle_requires_safe_configuration_fresh_health_and_valid_transitions()
    {
        await EnsureDatabaseAsync();
        var seed = await SeedInstitutionAdminAsync();
        var actor = CreatePrincipal(seed.UserId);
        await using var scope = _factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IConnectorService>();

        var created = await service.CreateAsync(actor, seed.InstitutionId,
            new CreateConnectorRequest(
                "SIS_MAIN", "Primary Student Information System",
                ConnectorType.StudentInformationSystem, "openemis", "1.0", "2.4.1"),
            "neg019-create");
        Assert.Equal(201, created.StatusCode);
        Assert.Equal(ConnectorStatus.Draft, created.Data!.Status);

        var invalidVersion = await service.CreateAsync(actor, seed.InstitutionId,
            new CreateConnectorRequest(
                "SIS_INVALID", "Unsupported Connector",
                ConnectorType.StudentInformationSystem, "openemis", "2.0", "2.4.1"),
            "neg019-invalid-version");
        Assert.Equal(400, invalidVersion.StatusCode);
        await using (var auditScope = _factory.Services.CreateAsyncScope())
        {
            var auditDatabase = auditScope.ServiceProvider.GetRequiredService<NegDbContext>();
            Assert.True(await auditDatabase.AuthorizationDecisionAudits.AnyAsync(item =>
                item.CorrelationId == "neg019-invalid-version" && item.Allowed));
        }
        var invalidProviderVersion = await service.CreateAsync(actor, seed.InstitutionId,
            new CreateConnectorRequest(
                "SIS_BAD_PROVIDER", "Invalid Provider Version",
                ConnectorType.StudentInformationSystem, "openemis", "1.0", "latest"),
            "neg019-invalid-provider-version");
        Assert.Equal(400, invalidProviderVersion.StatusCode);

        var connectorId = created.Data.Id;
        var beforeHealth = await service.EnableAsync(actor, seed.InstitutionId, connectorId,
            new ConnectorTransitionRequest("Enable before a successful health check"),
            "neg019-enable-before-health");
        Assert.Equal(409, beforeHealth.StatusCode);

        using var invalidConfig = System.Text.Json.JsonDocument.Parse(
            """{"baseUrl":"https://sis.example.test","clientSecret":"do-not-store"}""");
        var secretConfig = await service.ConfigureAsync(actor, seed.InstitutionId, connectorId,
            new ConfigureConnectorRequest(invalidConfig.RootElement.Clone(),
                "vault://neg/connectors/sis-main", "Configure connector"),
            "neg019-secret-config");
        Assert.Equal(400, secretConfig.StatusCode);

        using var validConfig = System.Text.Json.JsonDocument.Parse(
            """{"baseUrl":"https://sis.example.test/api","tenantCode":"YEM-EDU","syncMode":"incremental"}""");
        var badReference = await service.ConfigureAsync(actor, seed.InstitutionId, connectorId,
            new ConfigureConnectorRequest(validConfig.RootElement.Clone(),
                "https://example.test/secrets/sis", "Configure connector"),
            "neg019-bad-secret-reference");
        Assert.Equal(400, badReference.StatusCode);

        var configured = await service.ConfigureAsync(actor, seed.InstitutionId, connectorId,
            new ConfigureConnectorRequest(validConfig.RootElement.Clone(),
                "vault://neg/connectors/sis-main", "Configure the SIS adapter"),
            "neg019-configure");
        Assert.Equal(200, configured.StatusCode);
        Assert.Equal(ConnectorStatus.Configured, configured.Data!.Status);
        Assert.Equal("vault://neg/connectors/sis-main", configured.Data.CredentialsReference);

        var enabledWithoutHealth = await service.EnableAsync(actor, seed.InstitutionId, connectorId,
            new ConnectorTransitionRequest("Enable requires a current healthy report"),
            "neg019-enable-without-health");
        Assert.Equal(409, enabledWithoutHealth.StatusCode);

        var healthy = await service.RecordHealthAsync(actor, seed.InstitutionId, connectorId,
            new RecordConnectorHealthRequest(ConnectorHealthStatus.Healthy, 120, "connectivity_ok", "Adapter ping successful"),
            "neg019-health-healthy");
        Assert.Equal(201, healthy.StatusCode);
        await using (var staleScope = _factory.Services.CreateAsyncScope())
        {
            var database = staleScope.ServiceProvider.GetRequiredService<NegDbContext>();
            var healthEvent = await database.ConnectorHealthEvents.SingleAsync(item => item.Id == healthy.Data!.Id);
            healthEvent.CheckedAt = DateTimeOffset.UtcNow.AddMinutes(-30);
            await database.SaveChangesAsync();
        }
        var staleHealthEnable = await service.EnableAsync(actor, seed.InstitutionId, connectorId,
            new ConnectorTransitionRequest("Stale health data must not enable a connector"),
            "neg019-enable-stale-health");
        Assert.Equal(409, staleHealthEnable.StatusCode);
        var refreshedHealthy = await service.RecordHealthAsync(actor, seed.InstitutionId, connectorId,
            new RecordConnectorHealthRequest(ConnectorHealthStatus.Healthy, 110, "connectivity_ok", "Fresh health report"),
            "neg019-health-refreshed");
        Assert.Equal(201, refreshedHealthy.StatusCode);

        var enabled = await service.EnableAsync(actor, seed.InstitutionId, connectorId,
            new ConnectorTransitionRequest("Health check passed"),
            "neg019-enable");
        Assert.Equal(200, enabled.StatusCode);
        Assert.Equal(ConnectorStatus.Enabled, enabled.Data!.Status);

        var configureWhileEnabled = await service.ConfigureAsync(actor, seed.InstitutionId, connectorId,
            new ConfigureConnectorRequest(validConfig.RootElement.Clone(),
                "vault://neg/connectors/sis-main", "Configuration changes require disable"),
            "neg019-configure-enabled");
        Assert.Equal(409, configureWhileEnabled.StatusCode);
        var retireWhileEnabled = await service.RetireAsync(actor, seed.InstitutionId, connectorId,
            new ConnectorTransitionRequest("Disable before retirement"),
            "neg019-retire-enabled");
        Assert.Equal(409, retireWhileEnabled.StatusCode);
        var unhealthyWithoutReason = await service.RecordHealthAsync(actor, seed.InstitutionId, connectorId,
            new RecordConnectorHealthRequest(ConnectorHealthStatus.Unhealthy, null, null, "Missing reason code"),
            "neg019-health-invalid");
        Assert.Equal(400, unhealthyWithoutReason.StatusCode);
        await using (var auditScope = _factory.Services.CreateAsyncScope())
        {
            var auditDatabase = auditScope.ServiceProvider.GetRequiredService<NegDbContext>();
            Assert.True(await auditDatabase.AuthorizationDecisionAudits.AnyAsync(item =>
                item.CorrelationId == "neg019-health-invalid" && item.Allowed));
        }

        var degraded = await service.RecordHealthAsync(actor, seed.InstitutionId, connectorId,
            new RecordConnectorHealthRequest(ConnectorHealthStatus.Degraded, 2400, "slow_response", "Provider response is slow"),
            "neg019-health-degraded");
        Assert.Equal(201, degraded.StatusCode);
        var stillEnabled = await service.GetAsync(actor, seed.InstitutionId, connectorId, "neg019-get-after-degraded");
        Assert.Equal(ConnectorStatus.Enabled, stillEnabled.Data!.Status);

        var unhealthy = await service.RecordHealthAsync(actor, seed.InstitutionId, connectorId,
            new RecordConnectorHealthRequest(ConnectorHealthStatus.Unhealthy, null, "upstream_timeout", "Provider endpoint timed out"),
            "neg019-health-unhealthy");
        Assert.Equal(201, unhealthy.StatusCode);
        var autoDisabled = await service.GetAsync(actor, seed.InstitutionId, connectorId, "neg019-get-after-unhealthy");
        Assert.Equal(ConnectorStatus.Disabled, autoDisabled.Data!.Status);
        Assert.Equal(ConnectorHealthStatus.Unhealthy, autoDisabled.Data.LatestHealthStatus);

        var cannotEnable = await service.EnableAsync(actor, seed.InstitutionId, connectorId,
            new ConnectorTransitionRequest("A fresh healthy report is required"),
            "neg019-enable-after-unhealthy");
        Assert.Equal(409, cannotEnable.StatusCode);

        var recovered = await service.RecordHealthAsync(actor, seed.InstitutionId, connectorId,
            new RecordConnectorHealthRequest(ConnectorHealthStatus.Healthy, 95, "connectivity_ok", "Provider recovered"),
            "neg019-health-recovered");
        Assert.Equal(201, recovered.StatusCode);
        var reenabled = await service.EnableAsync(actor, seed.InstitutionId, connectorId,
            new ConnectorTransitionRequest("Provider recovered"),
            "neg019-reenable");
        Assert.Equal(200, reenabled.StatusCode);

        var disabled = await service.DisableAsync(actor, seed.InstitutionId, connectorId,
            new ConnectorTransitionRequest("Planned maintenance"),
            "neg019-disable");
        Assert.Equal(200, disabled.StatusCode);
        Assert.Equal(ConnectorStatus.Disabled, disabled.Data!.Status);

        var reconfigured = await service.ConfigureAsync(actor, seed.InstitutionId, connectorId,
            new ConfigureConnectorRequest(validConfig.RootElement.Clone(),
                "vault://neg/connectors/sis-main", "Update adapter settings after maintenance"),
            "neg019-reconfigure");
        Assert.Equal(200, reconfigured.StatusCode);
        var cannotEnableOldHealth = await service.EnableAsync(actor, seed.InstitutionId, connectorId,
            new ConnectorTransitionRequest("Configuration changed; previous health is stale"),
            "neg019-enable-after-config-change");
        Assert.Equal(409, cannotEnableOldHealth.StatusCode);
        var postConfigHealth = await service.RecordHealthAsync(actor, seed.InstitutionId, connectorId,
            new RecordConnectorHealthRequest(ConnectorHealthStatus.Healthy, 105, "connectivity_ok", "Post-configuration check passed"),
            "neg019-health-after-config");
        Assert.Equal(201, postConfigHealth.StatusCode);
        var enabledAfterConfig = await service.EnableAsync(actor, seed.InstitutionId, connectorId,
            new ConnectorTransitionRequest("Post-configuration health check passed"),
            "neg019-enable-after-config");
        Assert.Equal(200, enabledAfterConfig.StatusCode);
        var disabledAfterConfig = await service.DisableAsync(actor, seed.InstitutionId, connectorId,
            new ConnectorTransitionRequest("Final shutdown before retirement"),
            "neg019-final-disable");
        Assert.Equal(200, disabledAfterConfig.StatusCode);

        var retired = await service.RetireAsync(actor, seed.InstitutionId, connectorId,
            new ConnectorTransitionRequest("Integration replaced by a new provider"),
            "neg019-retire");
        Assert.Equal(200, retired.StatusCode);
        Assert.Equal(ConnectorStatus.Retired, retired.Data!.Status);

        var cannotReenable = await service.EnableAsync(actor, seed.InstitutionId, connectorId,
            new ConnectorTransitionRequest("Retired connector cannot be enabled"),
            "neg019-enable-retired");
        Assert.Equal(409, cannotReenable.StatusCode);

        var cannotReconfigure = await service.ConfigureAsync(actor, seed.InstitutionId, connectorId,
            new ConfigureConnectorRequest(validConfig.RootElement.Clone(),
                "vault://neg/connectors/sis-main", "Attempt to edit retired connector"),
            "neg019-configure-retired");
        Assert.Equal(409, cannotReconfigure.StatusCode);

        var history = await service.ListHealthAsync(actor, seed.InstitutionId, connectorId, "neg019-health-history");
        Assert.Equal(6, history.Data!.Count);

        var list = await service.ListAsync(actor, seed.InstitutionId, "neg019-list");
        Assert.Contains(list.Data!, item => item.Id == connectorId && item.Status == ConnectorStatus.Retired);
        var audit = await service.ListAuditAsync(actor, seed.InstitutionId, connectorId, "neg019-audit");
        Assert.True(audit.Data!.Count >= 10);
        Assert.Contains(audit.Data, item => item.Action == "auto-disabled");
        Assert.Contains(audit.Data, item => item.Action == "retired");

        var catalog = service.GetContractCatalog();
        Assert.Equal("1.0", catalog.CurrentContractVersion);
        Assert.Contains("vault", catalog.SupportedSecretReferenceSchemes);
    }

    [Fact]
    public async Task Connector_permissions_are_institution_scoped()
    {
        await EnsureDatabaseAsync();
        var seed = await SeedInstitutionAdminAsync();
        var actor = CreatePrincipal(seed.UserId);
        await using var scope = _factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IConnectorService>();

        var forbidden = await service.CreateAsync(actor, Guid.NewGuid(),
            new CreateConnectorRequest(
                "LMS_MAIN", "Learning Management System",
                ConnectorType.LearningManagementSystem, "moodle", "1.0", "4.3.0"),
            "neg019-cross-tenant");
        Assert.Equal(403, forbidden.StatusCode);
    }

    private async Task<SeedData> SeedInstitutionAdminAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var userId = Guid.NewGuid();
        var institutionId = Guid.NewGuid();
        var ministry = new MinistryAuthority
        {
            Id = Guid.NewGuid(), Code = $"MOE-{Guid.NewGuid():N}"[..16],
            Name = "Ministry of Education", Status = RegistryStatus.Active,
            ValidFrom = today, CreatedAt = now, UpdatedAt = now, Version = Guid.NewGuid()
        };
        var type = new EducationalInstitutionType
        {
            Id = Guid.NewGuid(), Key = $"SCHOOL_{Guid.NewGuid():N}"[..16],
            Name = "School", CreatedAt = now
        };
        database.MinistryAuthorities.Add(ministry);
        database.EducationalInstitutionTypes.Add(type);
        database.EducationalInstitutions.Add(new EducationalInstitution
        {
            Id = institutionId,
            Code = $"SCH-{Guid.NewGuid():N}"[..16],
            OfficialName = "Connector Test Institution",
            DisplayName = "Connector Test Institution",
            InstitutionTypeId = type.Id,
            MinistryAuthorityId = ministry.Id,
            OwnershipType = InstitutionOwnershipType.Public,
            OwnerName = "Ministry of Education",
            Status = RegistryStatus.Active,
            ValidFrom = today,
            CreatedAt = now,
            UpdatedAt = now,
            Version = Guid.NewGuid()
        });
        var userName = $"connector-admin-{Guid.NewGuid():N}";
        database.Users.Add(new NegUser
        {
            Id = userId,
            UserName = userName,
            NormalizedUserName = userName.ToUpperInvariant(),
            Email = null,
            CreatedAt = now
        });

        var membershipId = Guid.NewGuid();
        var roleId = Guid.NewGuid();
        database.InstitutionMemberships.Add(new InstitutionMembership
        {
            Id = membershipId,
            UserId = userId,
            InstitutionId = institutionId,
            Status = InstitutionMembershipStatus.Active,
            ClearanceLevel = 4,
            ValidFrom = now.AddMinutes(-1),
            CreatedAt = now,
            UpdatedAt = now
        });
        database.InstitutionRoles.Add(new InstitutionRole
        {
            Id = roleId,
            InstitutionId = institutionId,
            Key = "connector-admin",
            Name = "Connector Administrator",
            CreatedAt = now
        });
        database.MembershipRoles.Add(new MembershipRole
        {
            MembershipId = membershipId,
            RoleId = roleId,
            InstitutionId = institutionId
        });
        foreach (var permission in new[]
        {
            "connectors:manage:any",
            "connectors:read:any",
            "connectors:health:any"
        })
        {
            database.RolePermissions.Add(new RolePermission
            {
                RoleId = roleId,
                InstitutionId = institutionId,
                Permission = permission
            });
        }
        await database.SaveChangesAsync();
        return new SeedData(userId, institutionId);
    }

    private static ClaimsPrincipal CreatePrincipal(Guid userId) =>
        new(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId.ToString("D"))],
            authenticationType: "integration-test"));

    private async Task EnsureDatabaseAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        await database.Database.MigrateAsync();
    }

    private sealed record SeedData(Guid UserId, Guid InstitutionId);
}
