using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Neg.Api.Authorization;
using Neg.Api.Identity;
using Neg.Api.Persistence;
using Neg.Api.Registry;

namespace Neg.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class TenantContextTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;

    public TenantContextTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Tenant_context_uses_authenticated_membership_and_ignores_spoofed_headers()
    {
        await EnsureDatabaseAsync();
        const string password = "Correct-Horse-Battery-42!";
        var username = $"tenant-user-{Guid.NewGuid():N}";
        var userId = Guid.NewGuid();
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();
            var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
            var user = new NegUser { Id = userId, UserName = username, Email = null };
            Assert.True((await users.CreateAsync(user, password)).Succeeded);
            AddActiveInstitution(database, tenantA);
            database.InstitutionMemberships.Add(new InstitutionMembership
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                InstitutionId = tenantA,
                Status = InstitutionMembershipStatus.Active,
                ClearanceLevel = 2,
                ValidFrom = DateTimeOffset.UtcNow.AddMinutes(-1),
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            });
            await database.SaveChangesAsync();
        }

        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);

        using var sameTenantRequest = new HttpRequestMessage(
            HttpMethod.Get, $"/api/v1/institutions/{tenantA:D}/memberships");
        sameTenantRequest.Headers.Add("X-Institution-Id", tenantB.ToString("D"));
        var sameTenantResponse = await client.SendAsync(sameTenantRequest);
        Assert.Equal(HttpStatusCode.OK, sameTenantResponse.StatusCode);
        Assert.Equal("[]", await sameTenantResponse.Content.ReadAsStringAsync());

        using var crossTenantRequest = new HttpRequestMessage(
            HttpMethod.Get, $"/api/v1/institutions/{tenantB:D}/memberships");
        crossTenantRequest.Headers.Add("X-Institution-Id", tenantA.ToString("D"));
        var crossTenantResponse = await client.SendAsync(crossTenantRequest);
        Assert.Equal(HttpStatusCode.NotFound, crossTenantResponse.StatusCode);
    }

    [Fact]
    public async Task Tenant_context_rejects_memberships_that_are_expired_or_not_active()
    {
        await EnsureDatabaseAsync();
        const string password = "Correct-Horse-Battery-42!";
        var username = $"tenant-expired-{Guid.NewGuid():N}";
        var userId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();
            var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
            var user = new NegUser { Id = userId, UserName = username, Email = null };
            Assert.True((await users.CreateAsync(user, password)).Succeeded);
            AddActiveInstitution(database, tenantId);
            database.InstitutionMemberships.Add(new InstitutionMembership
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                InstitutionId = tenantId,
                Status = InstitutionMembershipStatus.Active,
                ClearanceLevel = 1,
                ValidFrom = DateTimeOffset.UtcNow.AddHours(-1),
                ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1),
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            });
            await database.SaveChangesAsync();
        }

        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        var response = await client.GetAsync($"/api/v1/institutions/{tenantId:D}/memberships");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static void AddActiveInstitution(NegDbContext database, Guid institutionId)
    {
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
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
        database.EducationalInstitutions.Add(new EducationalInstitution
        {
            Id = institutionId,
            Code = $"SCH-{Guid.NewGuid():N}"[..16],
            OfficialName = "Tenant Context Test School",
            DisplayName = "Tenant Test School",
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
        database.MinistryAuthorities.Add(ministry);
        database.EducationalInstitutionTypes.Add(type);
    }

    private async Task EnsureDatabaseAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        await database.Database.MigrateAsync();
    }
}
