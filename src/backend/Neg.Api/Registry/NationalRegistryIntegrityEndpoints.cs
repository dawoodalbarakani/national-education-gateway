using Microsoft.EntityFrameworkCore;
using Neg.Api.Persistence;

namespace Neg.Api.Registry;

/// <summary>Read-only consistency checks over national registry metadata.</summary>
public static class NationalRegistryIntegrityEndpoints
{
    public static IEndpointRouteBuilder MapNationalRegistryIntegrityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/admin/registry/integrity", async (
            NegDbContext db,
            CancellationToken ct) =>
        {
            var checks = new[]
            {
                new
                {
                    key = "institution_missing_ministry",
                    count = await db.EducationalInstitutions.CountAsync(institution =>
                        !db.MinistryAuthorities.Any(ministry => ministry.Id == institution.MinistryAuthorityId), ct)
                },
                new
                {
                    key = "institution_invalid_validity",
                    count = await db.EducationalInstitutions.CountAsync(institution =>
                        institution.ValidTo != null && institution.ValidTo < institution.ValidFrom, ct)
                },
                new
                {
                    key = "institution_self_merge",
                    count = await db.EducationalInstitutions.CountAsync(institution =>
                        institution.MergedIntoId == institution.Id, ct)
                },
                new
                {
                    key = "ministry_invalid_validity",
                    count = await db.MinistryAuthorities.CountAsync(ministry =>
                        ministry.ValidTo != null && ministry.ValidTo < ministry.ValidFrom, ct)
                },
                new
                {
                    key = "ministry_self_merge",
                    count = await db.MinistryAuthorities.CountAsync(ministry =>
                        ministry.MergedIntoId == ministry.Id, ct)
                },
                new
                {
                    key = "administrative_unit_missing_parent",
                    count = await db.AdministrativeUnits.CountAsync(unit =>
                        unit.ParentId != null &&
                        !db.AdministrativeUnits.Any(parent => parent.Id == unit.ParentId), ct)
                },
                new
                {
                    key = "administrative_unit_invalid_validity",
                    count = await db.AdministrativeUnits.CountAsync(unit =>
                        unit.ValidTo != null && unit.ValidTo < unit.ValidFrom, ct)
                },
                new
                {
                    key = "administrative_unit_parent_type_mismatch",
                    count = await (from unit in db.AdministrativeUnits
                                   join type in db.AdministrativeUnitTypes on unit.TypeId equals type.Id
                                   where unit.ParentTypeId != type.ParentTypeId
                                   select unit.Id).CountAsync(ct)
                }
            };

            return Results.Ok(new
            {
                generatedAt = DateTimeOffset.UtcNow,
                totalFindings = checks.Sum(check => check.count),
                checks
            });
        })
        .RequireAuthorization(policy =>
            policy.RequireRole("PlatformAdministrator", "CountryAdministrator"))
        .WithTags("National Registry Integrity")
        .WithName("GetNationalRegistryIntegrityReport")
        .WithSummary("Returns aggregate, read-only integrity checks for national registry metadata.");

        return endpoints;
    }
}
