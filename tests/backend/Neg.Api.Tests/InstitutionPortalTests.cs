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
public sealed class InstitutionPortalTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;

    public InstitutionPortalTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Institution_portal_rejects_anonymous_requests()
    {
        await EnsureDatabaseAsync();
        using var client = CreateClient();

        var response = await client.GetAsync("/api/v1/portal/institutions/SCH-ANON/summary");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Institution_portal_returns_only_the_authenticated_members_tenant_summary()
    {
        await EnsureDatabaseAsync();
        const string password = "Correct-Horse-Battery-42!";
        var username = $"institution-member-{Guid.NewGuid():N}";
        var institutionId = Guid.NewGuid();
        var otherInstitutionId = Guid.NewGuid();

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();
            var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
            var user = new NegUser { Id = Guid.NewGuid(), UserName = username, Email = null };
            Assert.True((await users.CreateAsync(user, password)).Succeeded);

            var ministryId = Guid.NewGuid();
            var institutionTypeId = Guid.NewGuid();
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            database.MinistryAuthorities.Add(new MinistryAuthority
            {
                Id = ministryId, Code = $"MIN-{Guid.NewGuid():N}"[..12], Name = "Test Ministry",
                Status = RegistryStatus.Active, ValidFrom = today
            });
            database.EducationalInstitutionTypes.Add(new EducationalInstitutionType
            {
                Id = institutionTypeId, Key = $"T{Guid.NewGuid():N}"[..8].ToUpperInvariant(), Name = "School"
            });
            database.EducationalInstitutions.AddRange(
                new EducationalInstitution
                {
                    Id = institutionId, Code = "SCH-PORTAL-01", OfficialName = "Portal Test School",
                    DisplayName = "مدرسة الاختبار", InstitutionTypeId = institutionTypeId,
                    MinistryAuthorityId = ministryId, OwnershipType = InstitutionOwnershipType.Public,
                    OwnerName = "Public", Status = RegistryStatus.Active, ValidFrom = today
                },
                new EducationalInstitution
                {
                    Id = otherInstitutionId, Code = "SCH-PORTAL-02", OfficialName = "Other Test School",
                    DisplayName = "مدرسة أخرى", InstitutionTypeId = institutionTypeId,
                    MinistryAuthorityId = ministryId, OwnershipType = InstitutionOwnershipType.Public,
                    OwnerName = "Public", Status = RegistryStatus.Active, ValidFrom = today
                });
            database.InstitutionMemberships.Add(new InstitutionMembership
            {
                Id = Guid.NewGuid(), UserId = user.Id, InstitutionId = institutionId,
                Status = InstitutionMembershipStatus.Active, ClearanceLevel = 2,
                ValidFrom = DateTimeOffset.UtcNow.AddMinutes(-5)
            });
            await database.SaveChangesAsync();
        }

        using var client = CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);

        var ownTenant = await client.GetAsync("/api/v1/portal/institutions/SCH-PORTAL-01/summary");
        Assert.Equal(HttpStatusCode.OK, ownTenant.StatusCode);
        var summary = await ownTenant.Content.ReadFromJsonAsync<InstitutionPortalSummary>();
        Assert.NotNull(summary);
        Assert.Equal(institutionId, summary.Institution.Id);
        Assert.Equal("SCH-PORTAL-01", summary.Institution.Code);
        Assert.Equal(2, summary.Membership.ClearanceLevel);
        Assert.Equal(1, summary.Workforce.ActiveMemberships);

        var otherTenant = await client.GetAsync("/api/v1/portal/institutions/SCH-PORTAL-02/summary");
        Assert.Equal(HttpStatusCode.NotFound, otherTenant.StatusCode);
    }

    private HttpClient CreateClient() => _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
    {
        HandleCookies = true,
        BaseAddress = new Uri("https://localhost")
    });

    private async Task EnsureDatabaseAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        await database.Database.MigrateAsync();
    }

    private sealed record InstitutionPortalSummary(
        InstitutionSummary Institution,
        MembershipSummary Membership,
        WorkforceSummary Workforce);
    private sealed record InstitutionSummary(Guid Id, string Code, string DisplayName, string OfficialName, string Status);
    private sealed record MembershipSummary(Guid Id, int ClearanceLevel, Guid? DepartmentId, DateTimeOffset ValidFrom, DateTimeOffset? ExpiresAt);
    private sealed record WorkforceSummary(int ActiveMemberships);
}
