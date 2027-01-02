using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Neg.Api.Federation;
using Neg.Api.Identity;
using Neg.Api.Persistence;
using Neg.Api.Registry;

namespace Neg.Api.Tests;

[Collection("PostgreSQL integration")]
public sealed class FederationHubTests : IClassFixture<NegApiFactory>
{
    private readonly NegApiFactory _factory;

    public FederationHubTests(NegApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Federation_token_issuance_is_rate_limited_per_client_ip()
    {
        await EnsureDatabaseAsync();
        var seed = await SeedFederationPartnerAsync(includePolicy: false);
        const string limitVariable = "Security__RateLimits__FederationToken__PermitLimit";
        var previousLimit = Environment.GetEnvironmentVariable(limitVariable);
        Environment.SetEnvironmentVariable(limitVariable, "10");
        try
        {
            using var isolatedFactory = new NegApiFactory();
            using var client = isolatedFactory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost")
            });
            client.DefaultRequestHeaders.Add("X-NEG-Contract-Version", "1.0");

            HttpResponseMessage? last = null;
            for (var attempt = 0; attempt < 11; attempt++)
            {
                last?.Dispose();
                last = await client.PostAsJsonAsync("/api/v1/federation/token",
                    new FederationTokenRequest(seed.ClientId, seed.ClientSecret));
            }

            Assert.NotNull(last);
            Assert.Equal((HttpStatusCode)429, last.StatusCode);
            Assert.True(last.Headers.Contains("Retry-After"));
            last.Dispose();
        }
        finally
        {
            Environment.SetEnvironmentVariable(limitVariable, previousLimit);
        }
    }

    [Fact]
    public async Task Federation_exchange_requires_token_contract_schema_and_owner_policy()
    {
        await EnsureDatabaseAsync();
        var seed = await SeedFederationPartnerAsync(includePolicy: true);
        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });
        client.DefaultRequestHeaders.Add("X-NEG-Contract-Version", "1.0");

        var tokenResponse = await client.PostAsJsonAsync("/api/v1/federation/token",
            new FederationTokenRequest(seed.ClientId, seed.ClientSecret));
        Assert.Equal(HttpStatusCode.OK, tokenResponse.StatusCode);
        var token = await tokenResponse.Content.ReadFromJsonAsync<FederationTokenResponse>();
        Assert.NotNull(token);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        var catalogResponse = await client.GetAsync("/api/v1/federation/contracts");
        Assert.Equal(HttpStatusCode.OK, catalogResponse.StatusCode);
        var catalog = await catalogResponse.Content.ReadFromJsonAsync<FederationContractCatalog>();
        Assert.Equal("1.0", catalog!.CurrentVersion);
        Assert.Contains(catalog.PayloadContracts, item => item.DataDomain == "student.transfer");

        var request = CreateExchangeRequest(seed.SourceId, seed.SourceCode, seed.DestinationCode, "federation-idempotency-001");
        var submitted = await client.PostAsJsonAsync("/api/v1/federation/exchanges", request);
        Assert.Equal(HttpStatusCode.Accepted, submitted.StatusCode);
        var receipt = await submitted.Content.ReadFromJsonAsync<FederationExchangeReceipt>();
        Assert.NotNull(receipt);
        Assert.Equal("Accepted", receipt.Status);
        Assert.Equal("1.0", receipt.ContractVersion);

        var replay = await client.PostAsJsonAsync("/api/v1/federation/exchanges", request);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        var replayReceipt = await replay.Content.ReadFromJsonAsync<FederationExchangeReceipt>();
        Assert.Equal(receipt.ExchangeId, replayReceipt!.ExchangeId);

        var conflictingReplay = CreateExchangeRequest(
            seed.SourceId, seed.SourceCode, seed.DestinationCode, "federation-idempotency-001",
            studentReference: "PSEUDO999999");
        var idempotencyConflict = await client.PostAsJsonAsync("/api/v1/federation/exchanges", conflictingReplay);
        Assert.Equal(HttpStatusCode.Conflict, idempotencyConflict.StatusCode);

        var get = await client.GetAsync($"/api/v1/federation/exchanges/{receipt.ExchangeId:D}");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        var exchange = await get.Content.ReadFromJsonAsync<FederationExchangeDto>();
        Assert.Equal(seed.SourceId, exchange!.SourceInstitutionId);
        Assert.Equal(seed.DestinationId, exchange.DestinationInstitutionId);
        Assert.Equal("student.transfer", exchange.DataDomain);

        var invalidPayload = CreateExchangeRequest(
            seed.SourceId, seed.SourceCode, seed.DestinationCode, "federation-idempotency-002",
            includeForbiddenField: true);
        var invalid = await client.PostAsJsonAsync("/api/v1/federation/exchanges", invalidPayload);
        Assert.Equal((HttpStatusCode)422, invalid.StatusCode);

        var noPolicyRequest = CreateExchangeRequest(
            seed.UnapprovedSourceId, seed.UnapprovedSourceCode, seed.DestinationCode, "federation-idempotency-003");
        var noPolicy = await client.PostAsJsonAsync("/api/v1/federation/exchanges", noPolicyRequest);
        Assert.Equal(HttpStatusCode.Forbidden, noPolicy.StatusCode);

        using var wrongVersionClient = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        wrongVersionClient.DefaultRequestHeaders.Add("X-NEG-Contract-Version", "2.0");
        var unsupported = await wrongVersionClient.GetAsync("/api/v1/federation/contracts");
        Assert.Equal((HttpStatusCode)426, unsupported.StatusCode);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
            var policy = await database.InstitutionDataSharingPolicies.SingleAsync(item => item.Id == seed.PolicyId);
            policy.Status = DataSharingPolicyStatus.Revoked;
            policy.RevokedAt = DateTimeOffset.UtcNow;
            policy.RevocationReason = "Test revocation";
            await database.SaveChangesAsync();
        }

        var revokedRead = await client.GetAsync($"/api/v1/federation/exchanges/{receipt.ExchangeId:D}");
        Assert.Equal(HttpStatusCode.Forbidden, revokedRead.StatusCode);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IFederationPartnerService>();
            var suspended = await service.SuspendPartnerAsync(seed.PartnerId);
            Assert.Equal(200, suspended.StatusCode);
        }
        var suspendedToken = await client.GetAsync("/api/v1/federation/contracts");
        Assert.Equal(HttpStatusCode.Unauthorized, suspendedToken.StatusCode);
    }

    [Fact]
    public async Task Federation_partner_secret_rotation_revokes_old_tokens_and_suspension_blocks_new_tokens()
    {
        await EnsureDatabaseAsync();
        var institutionId = await SeedInstitutionAsync("FED-ADMIN");
        await using var scope = _factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IFederationPartnerService>();

        var created = await service.CreatePartnerAsync(new CreateFederationPartnerRequest(
            institutionId, "FED-PARTNER-02", "Federation Partner Two",
            ["exchange:submit", "exchange:read"]));
        Assert.Equal(201, created.StatusCode);
        Assert.NotNull(created.Data);
        Assert.False(string.IsNullOrWhiteSpace(created.Data.ClientSecret));

        var originalToken = await service.IssueTokenAsync(new FederationTokenRequest(
            created.Data.Partner.ClientId, created.Data.ClientSecret));
        Assert.Equal(200, originalToken.StatusCode);

        var rotated = await service.RotateSecretAsync(created.Data.Partner.Id);
        Assert.Equal(200, rotated.StatusCode);
        Assert.NotNull(rotated.Data);
        Assert.NotEqual(created.Data.ClientSecret, rotated.Data.ClientSecret);

        var oldSecret = await service.IssueTokenAsync(new FederationTokenRequest(
            created.Data.Partner.ClientId, created.Data.ClientSecret));
        Assert.Equal(401, oldSecret.StatusCode);

        var newToken = await service.IssueTokenAsync(new FederationTokenRequest(
            rotated.Data.Partner.ClientId, rotated.Data.ClientSecret));
        Assert.Equal(200, newToken.StatusCode);

        var suspended = await service.SuspendPartnerAsync(rotated.Data.Partner.Id);
        Assert.Equal(200, suspended.StatusCode);
        var afterSuspension = await service.IssueTokenAsync(new FederationTokenRequest(
            rotated.Data.Partner.ClientId, rotated.Data.ClientSecret));
        Assert.Equal(401, afterSuspension.StatusCode);

        var reactivated = await service.ActivatePartnerAsync(rotated.Data.Partner.Id);
        Assert.Equal(200, reactivated.StatusCode);
        var afterReactivation = await service.IssueTokenAsync(new FederationTokenRequest(
            rotated.Data.Partner.ClientId, rotated.Data.ClientSecret));
        Assert.Equal(200, afterReactivation.StatusCode);
    }

    private async Task<SeedData> SeedFederationPartnerAsync(bool includePolicy)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var sourceId = Guid.NewGuid();
        var destinationId = Guid.NewGuid();
        var unapprovedSourceId = Guid.NewGuid();
        var sourceCode = "SRC-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var destinationCode = "DST-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var unapprovedSourceCode = "SRC-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        await AddInstitutionAsync(database, sourceId, sourceCode, now, today);
        await AddInstitutionAsync(database, destinationId, destinationCode, now, today);
        await AddInstitutionAsync(database, unapprovedSourceId, unapprovedSourceCode, now, today);

        var partner = new FederationPartner
        {
            Id = Guid.NewGuid(),
            InstitutionId = destinationId,
            PartnerCode = $"FED-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            DisplayName = "Federation Integration Test Partner",
            ClientId = $"neg_test_{Guid.NewGuid():N}"[..24],
            AllowedScopes = "exchange:submit exchange:read contracts:read",
            Status = FederationPartnerStatus.Active,
            CreatedAt = now,
            UpdatedAt = now,
            Version = Guid.NewGuid()
        };
        const string secret = "federation-test-client-secret-very-long";
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<FederationPartner>>();
        partner.ClientSecretHash = hasher.HashPassword(partner, secret);
        database.FederationPartners.Add(partner);

        var policyId = Guid.NewGuid();
        if (includePolicy)
        {
            database.InstitutionDataSharingPolicies.Add(new InstitutionDataSharingPolicy
            {
                Id = policyId,
                OwnerInstitutionId = sourceId,
                RecipientInstitutionId = destinationId,
                Scope = DataSharingScope.InstitutionToInstitution,
                DataDomain = "student.transfer",
                Purpose = "student-transfer",
                MaximumClassification = DataClassification.Restricted,
                RetentionDays = 30,
                Status = DataSharingPolicyStatus.Active,
                ValidFrom = today,
                ApprovedByUserId = Guid.NewGuid(),
                ApprovedAt = now,
                CreatedAt = now,
                Version = Guid.NewGuid()
            });
        }
        await database.SaveChangesAsync();
        return new SeedData(partner.Id, partner.ClientId, secret, sourceId, sourceCode,
            destinationId, destinationCode, unapprovedSourceId, unapprovedSourceCode, policyId);
    }

    private async Task<Guid> SeedInstitutionAsync(string prefix)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        await AddInstitutionAsync(database, id, prefix + "-" + Guid.NewGuid().ToString("N")[..8], now, today);
        await database.SaveChangesAsync();
        return id;
    }

    private static async Task AddInstitutionAsync(
        NegDbContext database, Guid id, string code, DateTimeOffset now, DateOnly today)
    {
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
            Id = id,
            Code = code,
            OfficialName = "Federation Test Institution",
            DisplayName = "Federation Test Institution",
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
        await Task.CompletedTask;
    }

    private static FederationExchangeRequest CreateExchangeRequest(
        Guid sourceId, string sourceCode, string destinationCode, string idempotencyKey,
        bool includeForbiddenField = false,
        string studentReference = "PSEUDO123456")
    {
        var payloadFields = new Dictionary<string, object>
        {
            ["studentReference"] = studentReference,
            ["sendingInstitutionCode"] = sourceCode,
            ["receivingInstitutionCode"] = destinationCode,
            ["transferEffectiveDate"] = "2026-12-29"
        };
        if (includeForbiddenField) payloadFields["nationalId"] = "123456789";
        using var payload = System.Text.Json.JsonDocument.Parse(
            System.Text.Json.JsonSerializer.Serialize(payloadFields));
        return new FederationExchangeRequest(
            sourceId, "student.transfer", "student-transfer",
            (int)DataClassification.Confidential, 30, "1.0", idempotencyKey, payload.RootElement.Clone());
    }

    private async Task EnsureDatabaseAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<NegDbContext>();
        await database.Database.MigrateAsync();
    }

    private sealed record SeedData(
        Guid PartnerId, string ClientId, string ClientSecret,
        Guid SourceId, string SourceCode, Guid DestinationId, string DestinationCode,
        Guid UnapprovedSourceId, string UnapprovedSourceCode, Guid PolicyId);
}
