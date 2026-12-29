using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Authorization;
using Neg.Api.Persistence;
using Neg.Api.Registry;

namespace Neg.Api.Federation;

public sealed class FederationAuthenticationMiddleware(RequestDelegate next)
{
    private const string ContractVersion = "1.0";

    public async Task InvokeAsync(
        HttpContext context,
        FederationContext federationContext,
        InstitutionTenantContext tenantContext,
        IServiceProvider services)
    {
        if (!context.Request.Path.StartsWithSegments("/api/v1/federation"))
        {
            await next(context);
            return;
        }

        context.Response.Headers["X-NEG-Supported-Versions"] = ContractVersion;
        if (!context.Request.Headers.TryGetValue("X-NEG-Contract-Version", out var version)
            || version.Count != 1 || !string.Equals(version[0], ContractVersion, StringComparison.Ordinal))
        {
            context.Response.StatusCode = StatusCodes.Status426UpgradeRequired;
            await context.Response.WriteAsJsonAsync(new
            {
                error = "unsupported_contract_version",
                supportedVersions = new[] { ContractVersion }
            });
            return;
        }
        context.Response.Headers["X-NEG-Contract-Version"] = ContractVersion;

        if (context.Request.Path == "/api/v1/federation/token")
        {
            context.Response.Headers["Cache-Control"] = "no-store";
            context.Response.Headers["Pragma"] = "no-cache";
            await next(context);
            return;
        }

        var authorization = context.Request.Headers["Authorization"].ToString();
        if (!authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { error = "federation_bearer_token_required" });
            return;
        }

        var tokenValue = authorization["Bearer ".Length..].Trim();
        if (string.IsNullOrWhiteSpace(tokenValue))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        var database = services.GetRequiredService<NegDbContext>();
        var tokenHash = FederationPartnerService.HashToken(tokenValue);
        var now = DateTimeOffset.UtcNow;
        var token = await database.FederationAccessTokens.AsNoTracking()
            .SingleOrDefaultAsync(item => item.TokenHash == tokenHash
                && item.RevokedAt == null && item.ExpiresAt > now, context.RequestAborted);
        if (token is null)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { error = "invalid_or_expired_federation_token" });
            return;
        }

        var partner = await database.FederationPartners.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == token.PartnerId
                && item.Status == FederationPartnerStatus.Active, context.RequestAborted);
        if (partner is null)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { error = "federation_partner_inactive" });
            return;
        }

        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var institutionIsActive = await database.EducationalInstitutions.AsNoTracking().AnyAsync(institution =>
            institution.Id == partner.InstitutionId
            && institution.Status == RegistryStatus.Active
            && institution.ValidFrom <= today
            && (institution.ValidTo == null || institution.ValidTo >= today), context.RequestAborted);
        if (!institutionIsActive)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { error = "federation_institution_inactive" });
            return;
        }

        await using var transaction = await database.Database.BeginTransactionAsync(context.RequestAborted);
        await database.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT set_config('neg.tenant_id', {partner.InstitutionId.ToString("D")}, true)",
            context.RequestAborted);
        var scopes = token.Scopes.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        federationContext.Bind(partner.Id, partner.InstitutionId, scopes);
        tenantContext.Bind(partner.InstitutionId, partner.Id);

        try
        {
            await next(context);
            await transaction.CommitAsync(context.RequestAborted);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }
}
