using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Persistence;
using Neg.Api.Registry;

namespace Neg.Api.Federation;

public sealed partial class FederationPartnerService(
    NegDbContext database,
    IPasswordHasher<FederationPartner> passwordHasher) : IFederationPartnerService
{
    private static readonly HashSet<string> AllowedScopeValues =
        ["exchange:submit", "exchange:read", "contracts:read"];

    public async Task<FederationOperationResult<FederationPartnerSecretDto>> CreatePartnerAsync(
        CreateFederationPartnerRequest request,
        CancellationToken cancellationToken = default)
    {
        var code = request.PartnerCode?.Trim().ToUpperInvariant();
        var displayName = request.DisplayName?.Trim();
        var scopes = (request.Scopes ?? [])
            .Where(scope => !string.IsNullOrWhiteSpace(scope))
            .Select(scope => scope.Trim())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(scope => scope, StringComparer.Ordinal)
            .ToArray();

        if (request.InstitutionId == Guid.Empty || code is null || !PartnerCodeRegex().IsMatch(code)
            || string.IsNullOrWhiteSpace(displayName) || displayName.Length > 160
            || scopes.Length == 0 || scopes.Any(scope => !AllowedScopeValues.Contains(scope)))
            return Failure<FederationPartnerSecretDto>(400, "invalid_federation_partner");

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var institutionIsActive = await database.EducationalInstitutions.AsNoTracking().AnyAsync(institution =>
            institution.Id == request.InstitutionId
            && institution.Status == RegistryStatus.Active
            && institution.ValidFrom <= today
            && (institution.ValidTo == null || institution.ValidTo >= today), cancellationToken);
        if (!institutionIsActive)
            return Failure<FederationPartnerSecretDto>(404, "institution_not_found_or_active");
        if (await database.FederationPartners.AnyAsync(partner => partner.PartnerCode == code, cancellationToken))
            return Failure<FederationPartnerSecretDto>(409, "federation_partner_code_exists");

        var now = DateTimeOffset.UtcNow;
        var clientId = $"neg_{WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(18))}";
        var clientSecret = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var partner = new FederationPartner
        {
            Id = Guid.NewGuid(),
            InstitutionId = request.InstitutionId,
            PartnerCode = code,
            DisplayName = displayName,
            ClientId = clientId,
            AllowedScopes = string.Join(' ', scopes),
            Status = FederationPartnerStatus.Active,
            CreatedAt = now,
            UpdatedAt = now,
            Version = Guid.NewGuid()
        };
        partner.ClientSecretHash = passwordHasher.HashPassword(partner, clientSecret);
        database.FederationPartners.Add(partner);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return Failure<FederationPartnerSecretDto>(409, "federation_partner_conflict");
        }

        return Success(new FederationPartnerSecretDto(ToDto(partner), clientSecret), 201);
    }

    public async Task<FederationOperationResult<IReadOnlyList<FederationPartnerDto>>> ListPartnersAsync(
        CancellationToken cancellationToken = default)
    {
        var partners = await database.FederationPartners.AsNoTracking()
            .OrderBy(partner => partner.PartnerCode)
            .ToListAsync(cancellationToken);
        return Success<IReadOnlyList<FederationPartnerDto>>(partners.Select(ToDto).ToArray(), 200);
    }

    public async Task<FederationOperationResult<FederationPartnerDto>> SuspendPartnerAsync(
        Guid partnerId,
        CancellationToken cancellationToken = default)
    {
        var partner = await database.FederationPartners
            .SingleOrDefaultAsync(item => item.Id == partnerId, cancellationToken);
        if (partner is null) return Failure<FederationPartnerDto>(404, "federation_partner_not_found");
        if (partner.Status == FederationPartnerStatus.Suspended)
            return Failure<FederationPartnerDto>(409, "federation_partner_already_suspended");

        var now = DateTimeOffset.UtcNow;
        partner.Status = FederationPartnerStatus.Suspended;
        partner.UpdatedAt = now;
        partner.Version = Guid.NewGuid();
        var tokens = await database.FederationAccessTokens
            .Where(token => token.PartnerId == partnerId && token.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var token in tokens) token.RevokedAt = now;
        await database.SaveChangesAsync(cancellationToken);
        return Success(ToDto(partner), 200);
    }

    public async Task<FederationOperationResult<FederationPartnerDto>> ActivatePartnerAsync(
        Guid partnerId,
        CancellationToken cancellationToken = default)
    {
        var partner = await database.FederationPartners
            .SingleOrDefaultAsync(item => item.Id == partnerId, cancellationToken);
        if (partner is null) return Failure<FederationPartnerDto>(404, "federation_partner_not_found");
        if (partner.Status == FederationPartnerStatus.Active)
            return Failure<FederationPartnerDto>(409, "federation_partner_already_active");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var institutionIsActive = await database.EducationalInstitutions.AsNoTracking().AnyAsync(institution =>
            institution.Id == partner.InstitutionId
            && institution.Status == RegistryStatus.Active
            && institution.ValidFrom <= today
            && (institution.ValidTo == null || institution.ValidTo >= today), cancellationToken);
        if (!institutionIsActive)
            return Failure<FederationPartnerDto>(409, "partner_institution_not_active");
        partner.Status = FederationPartnerStatus.Active;
        partner.UpdatedAt = DateTimeOffset.UtcNow;
        partner.Version = Guid.NewGuid();
        await database.SaveChangesAsync(cancellationToken);
        return Success(ToDto(partner), 200);
    }

    public async Task<FederationOperationResult<FederationPartnerSecretDto>> RotateSecretAsync(
        Guid partnerId,
        CancellationToken cancellationToken = default)
    {
        var partner = await database.FederationPartners
            .SingleOrDefaultAsync(item => item.Id == partnerId, cancellationToken);
        if (partner is null) return Failure<FederationPartnerSecretDto>(404, "federation_partner_not_found");

        var clientSecret = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        partner.ClientSecretHash = passwordHasher.HashPassword(partner, clientSecret);
        partner.UpdatedAt = DateTimeOffset.UtcNow;
        partner.Version = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var tokens = await database.FederationAccessTokens
            .Where(token => token.PartnerId == partnerId && token.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var token in tokens) token.RevokedAt = now;
        await database.SaveChangesAsync(cancellationToken);
        return Success(new FederationPartnerSecretDto(ToDto(partner), clientSecret), 200);
    }

    public async Task<FederationOperationResult<FederationTokenResponse>> IssueTokenAsync(
        FederationTokenRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.ClientId) || string.IsNullOrWhiteSpace(request.ClientSecret))
            return Failure<FederationTokenResponse>(400, "client_credentials_required");

        var partner = await database.FederationPartners
            .SingleOrDefaultAsync(item => item.ClientId == request.ClientId, cancellationToken);
        if (partner is null || partner.Status != FederationPartnerStatus.Active)
            return Failure<FederationTokenResponse>(401, "invalid_client_credentials");

        var verification = passwordHasher.VerifyHashedPassword(partner, partner.ClientSecretHash, request.ClientSecret);
        if (verification == PasswordVerificationResult.Failed)
            return Failure<FederationTokenResponse>(401, "invalid_client_credentials");

        var tokenValue = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var scopes = partner.AllowedScopes.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var now = DateTimeOffset.UtcNow;
        const int lifetimeSeconds = 900;
        database.FederationAccessTokens.Add(new FederationAccessToken
        {
            Id = Guid.NewGuid(),
            PartnerId = partner.Id,
            TokenHash = HashToken(tokenValue),
            Scopes = string.Join(' ', scopes),
            CreatedAt = now,
            ExpiresAt = now.AddSeconds(lifetimeSeconds)
        });
        await database.SaveChangesAsync(cancellationToken);
        return Success(new FederationTokenResponse(tokenValue, "Bearer", lifetimeSeconds, scopes), 200);
    }

    internal static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static FederationPartnerDto ToDto(FederationPartner partner) => new(
        partner.Id, partner.InstitutionId, partner.PartnerCode, partner.DisplayName,
        partner.ClientId,
        partner.AllowedScopes.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        partner.Status, partner.CreatedAt);

    private static FederationOperationResult<T> Success<T>(T data, int statusCode) => new(statusCode, data);
    private static FederationOperationResult<T> Failure<T>(int statusCode, string errorCode) => new(statusCode, default, errorCode);

    [GeneratedRegex("^[A-Z][A-Z0-9_-]{2,31}$", RegexOptions.CultureInvariant)]
    private static partial Regex PartnerCodeRegex();
}
