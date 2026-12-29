using Microsoft.EntityFrameworkCore;
using Neg.Api.Persistence;

namespace Neg.Api.Registry;

/// <summary>
/// Read-only national registry search. This endpoint exposes registry metadata only;
/// it never joins institution-owned operational records.
/// </summary>
public static class NationalInstitutionSearchEndpoints
{
    public static IEndpointRouteBuilder MapNationalInstitutionSearchEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/admin/institutions")
            .WithTags("National Institution Management")
            .RequireAuthorization(policy =>
                policy.RequireRole("PlatformAdministrator", "CountryAdministrator"));

        group.MapGet("/search", async (
            string? query,
            Guid? institutionTypeId,
            Guid? ministryAuthorityId,
            Guid? administrativeUnitId,
            RegistryStatus? status,
            int? page,
            int? pageSize,
            NegDbContext database,
            CancellationToken cancellationToken) =>
        {
            var normalizedQuery = query?.Trim();
            if (normalizedQuery?.Length > 120)
                return Results.BadRequest(new { error = "institution_search_query_too_long" });

            var currentPage = page ?? 1;
            var currentPageSize = pageSize ?? 25;
            if (currentPage is < 1 or > 100_000 || currentPageSize is < 1 or > 100)
                return Results.BadRequest(new { error = "invalid_pagination" });

            var institutions = database.EducationalInstitutions.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(normalizedQuery))
            {
                institutions = institutions.Where(item =>
                    item.Code.Contains(normalizedQuery)
                    || item.OfficialName.Contains(normalizedQuery)
                    || item.DisplayName.Contains(normalizedQuery)
                    || item.OwnerName.Contains(normalizedQuery));
            }

            if (institutionTypeId is not null)
                institutions = institutions.Where(item => item.InstitutionTypeId == institutionTypeId);
            if (ministryAuthorityId is not null)
                institutions = institutions.Where(item => item.MinistryAuthorityId == ministryAuthorityId);
            if (administrativeUnitId is not null)
                institutions = institutions.Where(item => item.AdministrativeUnitId == administrativeUnitId);
            if (status is not null)
                institutions = institutions.Where(item => item.Status == status);

            var totalCount = await institutions.CountAsync(cancellationToken);
            var items = await institutions
                .OrderBy(item => item.Code)
                .ThenBy(item => item.Id)
                .Skip((currentPage - 1) * currentPageSize)
                .Take(currentPageSize)
                .Select(item => new
                {
                    item.Id,
                    item.Code,
                    item.OfficialName,
                    item.DisplayName,
                    item.InstitutionTypeId,
                    item.MinistryAuthorityId,
                    item.AdministrativeUnitId,
                    item.OwnershipType,
                    item.OwnerName,
                    item.Status,
                    item.ValidFrom,
                    item.ValidTo,
                    item.UpdatedAt,
                    item.Version
                })
                .ToListAsync(cancellationToken);

            return Results.Ok(new
            {
                page = currentPage,
                pageSize = currentPageSize,
                totalCount,
                totalPages = (int)Math.Ceiling(totalCount / (double)currentPageSize),
                items
            });
        })
        .WithName("SearchNationalInstitutions")
        .WithSummary("Searches national institution registry metadata with filters and bounded pagination.");

        return endpoints;
    }
}
