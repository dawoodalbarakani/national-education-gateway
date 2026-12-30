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
public sealed class MinistryAdministrationTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;
    public MinistryAdministrationTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Ministry_administrator_can_list_scoped_records_and_update_non_admin_membership_with_audit()
    {
        await EnsureDatabaseAsync();
        const string password = "Correct-Horse-Battery-42!";
        var actorName = $"ministry-admin-{Guid.NewGuid():N}";
        var targetName = $"ministry-target-{Guid.NewGuid():N}";
        var ministryId = Guid.NewGuid();
        var targetMembershipId = Guid.NewGuid();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();
            var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
            var actor = new NegUser { Id = Guid.NewGuid(), UserName = actorName };
            var target = new NegUser { Id = Guid.NewGuid(), UserName = targetName };
            Assert.True((await users.CreateAsync(actor, password)).Succeeded);
            Assert.True((await users.CreateAsync(target, password)).Succeeded);
            database.MinistryAuthorities.Add(new MinistryAuthority
            {
                Id = ministryId, Code = $"M{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
                Name = "Administration Test Ministry", ValidFrom = DateOnly.FromDateTime(DateTime.UtcNow)
            });
            await database.SaveChangesAsync();
            await using var transaction = await database.Database.BeginTransactionAsync();
            await database.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT set_config('neg.ministry_id', {ministryId.ToString("D")}, true)");
            database.MinistryMemberships.AddRange(
                new MinistryMembership
                {
                    Id = Guid.NewGuid(), UserId = actor.Id, MinistryAuthorityId = ministryId,
                    Role = MinistryPortalRole.MinistryAdministrator, Status = MinistryMembershipStatus.Active,
                    ValidFrom = DateTimeOffset.UtcNow.AddMinutes(-5), CreatedByUserId = actor.Id
                },
                new MinistryMembership
                {
                    Id = targetMembershipId, UserId = target.Id, MinistryAuthorityId = ministryId,
                    Role = MinistryPortalRole.MinistryViewer, Status = MinistryMembershipStatus.Active,
                    ValidFrom = DateTimeOffset.UtcNow.AddMinutes(-5), CreatedByUserId = actor.Id
                });
            await database.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        using var client = CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { username = actorName, password });
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        var memberships = await client.GetAsync($"/api/v1/portal/ministries/{await GetMinistryCodeAsync(ministryId)}/administration/memberships");
        Assert.Equal(HttpStatusCode.OK, memberships.StatusCode);
        Assert.Contains(targetName, await memberships.Content.ReadAsStringAsync());

        var code = await GetMinistryCodeAsync(ministryId);
        var update = await client.PatchAsJsonAsync($"/api/v1/portal/ministries/{code}/administration/memberships/{targetMembershipId}", new
        {
            role = (int)MinistryPortalRole.MinistryDataSteward,
            status = (int)MinistryMembershipStatus.Suspended,
            reason = "Temporary access review"
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var result = await update.Content.ReadAsStringAsync();
        Assert.Contains("MinistryDataSteward", result);
        Assert.Contains("Suspended", result);

        await using var verifyScope = _factory.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<NegDbContext>();
        await using var verifyTransaction = await verifyDb.Database.BeginTransactionAsync();
        await verifyDb.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT set_config('neg.ministry_id', {ministryId.ToString("D")}, true)");
        var updated = await verifyDb.MinistryMemberships.SingleAsync(item => item.Id == targetMembershipId);
        Assert.Equal(MinistryPortalRole.MinistryDataSteward, updated.Role);
        Assert.Equal(MinistryMembershipStatus.Suspended, updated.Status);
        Assert.True(await verifyDb.RegistryAuditEvents.AnyAsync(item =>
            item.RecordType == "MinistryMembership" && item.RecordId == targetMembershipId.ToString("D")
            && item.ReasonCode == "ministry_membership_administration"));
        await verifyTransaction.CommitAsync();
    }

    [Fact]
    public async Task Ministry_administrator_cannot_escalate_a_member_to_administrator()
    {
        await EnsureDatabaseAsync();
        const string password = "Correct-Horse-Battery-42!";
        var actorName = $"ministry-admin-role-{Guid.NewGuid():N}";
        var targetName = $"ministry-target-role-{Guid.NewGuid():N}";
        var ministryId = Guid.NewGuid();
        var targetMembershipId = Guid.NewGuid();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<NegUser>>();
            var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
            var actor = new NegUser { Id = Guid.NewGuid(), UserName = actorName };
            var target = new NegUser { Id = Guid.NewGuid(), UserName = targetName };
            Assert.True((await users.CreateAsync(actor, password)).Succeeded);
            Assert.True((await users.CreateAsync(target, password)).Succeeded);
            database.MinistryAuthorities.Add(new MinistryAuthority
            {
                Id = ministryId, Code = $"M{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
                Name = "Role Boundary Ministry", ValidFrom = DateOnly.FromDateTime(DateTime.UtcNow)
            });
            await database.SaveChangesAsync();
            await using var transaction = await database.Database.BeginTransactionAsync();
            await database.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT set_config('neg.ministry_id', {ministryId.ToString("D")}, true)");
            database.MinistryMemberships.AddRange(
                new MinistryMembership
                {
                    Id = Guid.NewGuid(), UserId = actor.Id, MinistryAuthorityId = ministryId,
                    Role = MinistryPortalRole.MinistryAdministrator, Status = MinistryMembershipStatus.Active,
                    ValidFrom = DateTimeOffset.UtcNow.AddMinutes(-5), CreatedByUserId = actor.Id
                },
                new MinistryMembership
                {
                    Id = targetMembershipId, UserId = target.Id, MinistryAuthorityId = ministryId,
                    Role = MinistryPortalRole.MinistryViewer, Status = MinistryMembershipStatus.Active,
                    ValidFrom = DateTimeOffset.UtcNow.AddMinutes(-5), CreatedByUserId = actor.Id
                });
            await database.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        using var client = CreateClient();
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync("/api/v1/auth/login", new { username = actorName, password })).StatusCode);
        var code = await GetMinistryCodeAsync(ministryId);
        var response = await client.PatchAsJsonAsync($"/api/v1/portal/ministries/{code}/administration/memberships/{targetMembershipId}", new
        {
            role = (int)MinistryPortalRole.MinistryAdministrator,
            reason = "Unauthorized privilege escalation"
        });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private HttpClient CreateClient() => _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
    { HandleCookies = true, BaseAddress = new Uri("https://localhost") });

    private async Task<string> GetMinistryCodeAsync(Guid ministryId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<NegDbContext>().MinistryAuthorities
            .Where(item => item.Id == ministryId).Select(item => item.Code).SingleAsync();
    }

    private async Task EnsureDatabaseAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<NegDbContext>().Database.MigrateAsync();
    }
}
