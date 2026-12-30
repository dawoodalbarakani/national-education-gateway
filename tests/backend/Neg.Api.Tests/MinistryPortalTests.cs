using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Neg.Api.Identity;
using Neg.Api.Persistence;
using Neg.Api.Registry;

namespace Neg.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class MinistryPortalTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;
    public MinistryPortalTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Ministry_portal_rejects_anonymous_requests()
    {
        await EnsureDatabaseAsync();
        using var client = CreateClient();
        var response = await client.GetAsync("/api/v1/portal/ministries/MIN-ANON/summary");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Ministry_portal_requires_an_active_membership_and_scopes_institution_aggregates()
    {
        await EnsureDatabaseAsync();
        const string password = "Correct-Horse-Battery-42!";
        var username = $"ministry-member-{Guid.NewGuid():N}";
        var ministryId = Guid.NewGuid();
        var otherMinistryId = Guid.NewGuid();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();
            var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
            var user = new NegUser { Id = Guid.NewGuid(), UserName = username };
            Assert.True((await users.CreateAsync(user, password)).Succeeded);
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            database.MinistryAuthorities.AddRange(
                new MinistryAuthority { Id = ministryId, Code = "MIN-PORTAL-01", Name = "Test Ministry", ValidFrom = today },
                new MinistryAuthority { Id = otherMinistryId, Code = "MIN-PORTAL-02", Name = "Other Ministry", ValidFrom = today });
            await using var transaction = await database.Database.BeginTransactionAsync();
            await database.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT set_config('neg.ministry_id', {ministryId.ToString("D")}, true)");
            database.MinistryMemberships.Add(new MinistryMembership
            {
                Id = Guid.NewGuid(), UserId = user.Id, MinistryAuthorityId = ministryId,
                Role = MinistryPortalRole.MinistryAdministrator, Status = MinistryMembershipStatus.Active,
                ValidFrom = DateTimeOffset.UtcNow.AddMinutes(-5), CreatedByUserId = user.Id
            });
            await database.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        using var client = CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        var own = await client.GetAsync("/api/v1/portal/ministries/MIN-PORTAL-01/summary");
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        var summary = await own.Content.ReadFromJsonAsync<MinistrySummary>();
        Assert.NotNull(summary);
        Assert.Equal(ministryId, summary.Ministry.Id);
        Assert.Equal("MinistryAdministrator", summary.Membership.Role);
        Assert.Equal(0, summary.Institutions.Total);
        var other = await client.GetAsync("/api/v1/portal/ministries/MIN-PORTAL-02/summary");
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
    }

    [Fact]
    public async Task Ordinary_authenticated_users_cannot_grant_ministry_memberships()
    {
        await EnsureDatabaseAsync();
        const string password = "Correct-Horse-Battery-42!";
        var username = $"ordinary-ministry-user-{Guid.NewGuid():N}";
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();
            Assert.True((await users.CreateAsync(new NegUser { UserName = username }, password)).Succeeded);
        }
        using var client = CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        var response = await client.PostAsJsonAsync($"/api/v1/admin/ministries/{Guid.NewGuid()}/memberships", new
        {
            userId = Guid.NewGuid(), role = MinistryPortalRole.MinistryViewer, expiresAt = (DateTimeOffset?)null
        });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private HttpClient CreateClient() => _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
    { HandleCookies = true, BaseAddress = new Uri("https://localhost") });

    private async Task EnsureDatabaseAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<NegDbContext>().Database.MigrateAsync();
    }

    private sealed record MinistrySummary(MinistryInfo Ministry, MembershipInfo Membership, InstitutionInfo Institutions);
    private sealed record MinistryInfo(Guid Id, string Code, string Name, string Status);
    private sealed record MembershipInfo(string Role, string Status, DateTimeOffset ValidFrom, DateTimeOffset? ExpiresAt);
    private sealed record InstitutionInfo(int Total, int Active);
}
