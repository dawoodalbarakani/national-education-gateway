using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Neg.Api.Persistence;

namespace Neg.Api.Registry;

public static partial class CountryRegistryEndpoints
{
    private static readonly Regex CountryCodePattern = CountryCodeRegex();
    private static readonly Regex MinistryCodePattern = MinistryCodeRegex();

    public static IEndpointRouteBuilder MapCountryRegistryEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/registry")
            .WithTags("Country and Ministry Registry")
            .RequireAuthorization(policy => policy.RequireRole("PlatformAdministrator", "CountryAdministrator"));

        group.MapGet("/country", async (NegDbContext database, CancellationToken cancellationToken) =>
        {
            var profile = await database.CountryDeploymentProfiles
                .AsNoTracking()
                .SingleOrDefaultAsync(entry => entry.Id == 1, cancellationToken);
            return profile is null ? Results.NotFound() : Results.Ok(profile);
        }).WithName("GetCountryDeploymentProfile");

        group.MapPut("/country", async (
            CountryDeploymentProfileRequest request,
            ClaimsPrincipal principal,
            HttpContext httpContext,
            NegDbContext database,
            CancellationToken cancellationToken) =>
        {
            var actorId = GetActorId(principal);
            if (actorId is null) return Results.Unauthorized();

            var code = request.CountryCode?.Trim().ToUpperInvariant();
            var name = request.CountryName?.Trim();
            var timeZone = request.TimeZoneId?.Trim();
            if (code is null || !CountryCodePattern.IsMatch(code)
                || string.IsNullOrWhiteSpace(name) || name.Length > 160
                || string.IsNullOrWhiteSpace(timeZone) || timeZone.Length > 64)
                return Results.BadRequest(new { error = "invalid_country_profile" });

            try { _ = TimeZoneInfo.FindSystemTimeZoneById(timeZone); }
            catch (TimeZoneNotFoundException) { return Results.BadRequest(new { error = "unknown_time_zone" }); }
            catch (InvalidTimeZoneException) { return Results.BadRequest(new { error = "invalid_time_zone" }); }

            if (await database.CountryDeploymentProfiles.AnyAsync(cancellationToken))
                return Results.Conflict(new { error = "country_profile_already_initialized" });

            var now = DateTimeOffset.UtcNow;
            var profile = new CountryDeploymentProfile
            {
                Id = 1,
                CountryCode = code,
                CountryName = name,
                TimeZoneId = timeZone,
                Status = RegistryStatus.Active,
                CreatedAt = now,
                UpdatedAt = now,
                Version = Guid.NewGuid()
            };
            database.CountryDeploymentProfiles.Add(profile);
            database.RegistryAuditEvents.Add(new RegistryAuditEvent
            {
                Id = Guid.NewGuid(),
                RecordType = "CountryDeploymentProfile",
                RecordId = "1",
                Action = "created",
                ActorUserId = actorId.Value,
                NewStatus = RegistryStatus.Active,
                ReasonCode = "country_profile_initialized",
                CorrelationId = Limit(httpContext.TraceIdentifier, 64),
                OccurredAt = now
            });

            try { await database.SaveChangesAsync(cancellationToken); }
            catch (DbUpdateException) { return Results.Conflict(new { error = "country_profile_already_initialized" }); }

            return Results.Created("/api/v1/registry/country", profile);
        }).WithName("InitializeCountryDeploymentProfile");

        group.MapGet("/ministries", async (
            RegistryStatus? status,
            NegDbContext database,
            CancellationToken cancellationToken) =>
        {
            var query = database.MinistryAuthorities.AsNoTracking();
            if (status is not null) query = query.Where(entry => entry.Status == status);
            var ministries = await query.OrderBy(entry => entry.Code).ToListAsync(cancellationToken);
            return Results.Ok(ministries);
        }).WithName("ListMinistryAuthorities");

        group.MapPost("/ministries", async (
            MinistryAuthorityRequest request,
            ClaimsPrincipal principal,
            HttpContext httpContext,
            NegDbContext database,
            CancellationToken cancellationToken) =>
        {
            var actorId = GetActorId(principal);
            if (actorId is null) return Results.Unauthorized();

            var code = request.Code?.Trim().ToUpperInvariant();
            var name = request.Name?.Trim();
            var validFrom = request.ValidFrom ?? DateOnly.FromDateTime(DateTime.UtcNow);
            if (code is null || !MinistryCodePattern.IsMatch(code)
                || string.IsNullOrWhiteSpace(name) || name.Length > 160
                || request.ValidTo is not null && request.ValidTo < validFrom)
                return Results.BadRequest(new { error = "invalid_ministry_authority" });

            if (await database.MinistryAuthorities.AnyAsync(entry => entry.Code == code, cancellationToken))
                return Results.Conflict(new { error = "ministry_code_already_exists" });

            var now = DateTimeOffset.UtcNow;
            var ministry = new MinistryAuthority
            {
                Id = Guid.NewGuid(),
                Code = code,
                Name = name,
                Status = RegistryStatus.Active,
                ValidFrom = validFrom,
                ValidTo = request.ValidTo,
                CreatedAt = now,
                UpdatedAt = now,
                Version = Guid.NewGuid()
            };
            database.MinistryAuthorities.Add(ministry);
            database.RegistryAuditEvents.Add(new RegistryAuditEvent
            {
                Id = Guid.NewGuid(),
                RecordType = "MinistryAuthority",
                RecordId = ministry.Id.ToString("D"),
                Action = "created",
                ActorUserId = actorId.Value,
                NewStatus = RegistryStatus.Active,
                ReasonCode = "ministry_authority_created",
                CorrelationId = Limit(httpContext.TraceIdentifier, 64),
                OccurredAt = now
            });

            try { await database.SaveChangesAsync(cancellationToken); }
            catch (DbUpdateException) { return Results.Conflict(new { error = "ministry_code_already_exists" }); }

            return Results.Created($"/api/v1/registry/ministries/{ministry.Id}", ministry);
        }).WithName("CreateMinistryAuthority");

        group.MapGet("/ministries/{ministryId:guid}", async (
            Guid ministryId,
            NegDbContext database,
            CancellationToken cancellationToken) =>
        {
            var ministry = await database.MinistryAuthorities.AsNoTracking()
                .SingleOrDefaultAsync(entry => entry.Id == ministryId, cancellationToken);
            return ministry is null ? Results.NotFound() : Results.Ok(ministry);
        }).WithName("GetMinistryAuthority");

        group.MapPost("/ministries/{ministryId:guid}/{action}", async (
            Guid ministryId,
            string action,
            RegistryTransitionRequest request,
            ClaimsPrincipal principal,
            HttpContext httpContext,
            NegDbContext database,
            CancellationToken cancellationToken) =>
        {
            var actorId = GetActorId(principal);
            if (actorId is null) return Results.Unauthorized();
            var ministry = await database.MinistryAuthorities
                .SingleOrDefaultAsync(entry => entry.Id == ministryId, cancellationToken);
            if (ministry is null) return Results.NotFound();

            var transition = (ministry.Status, action.ToLowerInvariant()) switch
            {
                (RegistryStatus.Active, "suspend") => (RegistryStatus.Suspended, "suspended", "ministry_authority_suspended"),
                (RegistryStatus.Suspended, "activate") => (RegistryStatus.Active, "activated", "ministry_authority_activated"),
                (RegistryStatus.Active or RegistryStatus.Suspended, "archive") => (RegistryStatus.Archived, "archived", "ministry_authority_archived"),
                _ => ((RegistryStatus, string, string)?)null
            };
            if (transition is null) return Results.Conflict(new { error = "invalid_registry_state_transition" });
            if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 256)
                return Results.BadRequest(new { error = "transition_reason_required_or_invalid" });

            var now = DateTimeOffset.UtcNow;
            var previous = ministry.Status;
            ministry.Status = transition.Value.Item1;
            ministry.UpdatedAt = now;
            ministry.Version = Guid.NewGuid();
            database.RegistryAuditEvents.Add(new RegistryAuditEvent
            {
                Id = Guid.NewGuid(),
                RecordType = "MinistryAuthority",
                RecordId = ministry.Id.ToString("D"),
                Action = transition.Value.Item2,
                ActorUserId = actorId.Value,
                PreviousStatus = previous,
                NewStatus = ministry.Status,
                ReasonCode = transition.Value.Item3,
                Reason = request.Reason.Trim(),
                CorrelationId = Limit(httpContext.TraceIdentifier, 64),
                OccurredAt = now
            });

            try { await database.SaveChangesAsync(cancellationToken); }
            catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "registry_record_changed" }); }

            return Results.Ok(ministry);
        }).WithName("TransitionMinistryAuthority");

        group.MapGet("/audit", async (
            string? recordType,
            string? recordId,
            NegDbContext database,
            CancellationToken cancellationToken) =>
        {
            var query = database.RegistryAuditEvents.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(recordType))
                query = query.Where(entry => entry.RecordType == recordType);
            if (!string.IsNullOrWhiteSpace(recordId))
                query = query.Where(entry => entry.RecordId == recordId);
            var entries = await query.OrderByDescending(entry => entry.OccurredAt)
                .Take(200)
                .ToListAsync(cancellationToken);
            return Results.Ok(entries);
        }).WithName("ListRegistryAuditEvents");

        return endpoints;
    }

    private static Guid? GetActorId(ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)
            && principal.Identity?.IsAuthenticated == true ? actorId : null;

    private static string? Limit(string? value, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : value[..Math.Min(value.Length, maxLength)];

    [GeneratedRegex("^[A-Z]{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex CountryCodeRegex();

    [GeneratedRegex("^[A-Z0-9][A-Z0-9_-]{2,31}$", RegexOptions.CultureInvariant)]
    private static partial Regex MinistryCodeRegex();
}
