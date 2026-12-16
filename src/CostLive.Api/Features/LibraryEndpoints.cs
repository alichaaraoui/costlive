using CostLive.Api.Auth;
using CostLive.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CostLive.Api.Features;

public static class LibraryEndpoints
{
    public static void MapLibraryEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/cost-libraries", async (Caller caller, CostLiveDbContext db, CancellationToken ct) =>
            await db.CostLibraries.AsNoTracking()
                .Where(l => l.OrganizationId == null || l.OrganizationId == caller.Org)
                .OrderBy(l => l.Name)
                .Select(l => new CostLibraryDto(l.Id, l.Name, l.Source, l.IsSample))
                .ToListAsync(ct)).RequireMember(OrgRole.Viewer);

        // M10: items of one version; latest when versionId is omitted (spec 04 §7).
        app.MapGet("/api/cost-libraries/{id:guid}/items", async (Guid id, string? search, string? unit, Guid? versionId, Caller caller, CostLiveDbContext db, CancellationToken ct) =>
        {
            if (!await ProjectEndpoints.LibraryVisibleAsync(db, id, caller.Org, ct)) return Results.NotFound();
            var version = versionId is { } vid
                ? await db.CostLibraryVersions.AsNoTracking().SingleOrDefaultAsync(v => v.Id == vid && v.CostLibraryId == id, ct)
                : await LibraryVersions.LatestAsync(db, id, ct);
            if (version is null) return Results.NotFound();

            var query = db.CostItems.AsNoTracking().Where(i => i.CostLibraryVersionId == version.Id);
            if (!string.IsNullOrWhiteSpace(unit)) query = query.Where(i => i.Unit == unit);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = $"%{search.Trim()}%";
                query = query.Where(i => EF.Functions.ILike(i.Code, pattern) || EF.Functions.ILike(i.Description, pattern));
            }

            var items = await query.OrderBy(i => i.Code)
                .Select(i => new CostItemDto(i.Code, i.Uniformat, i.Description, i.Unit, i.Rate, i.WasteFactor, i.CarbonFactor))
                .ToListAsync(ct);
            return Results.Ok(items);
        }).RequireMember(OrgRole.Viewer);

        app.MapGet("/api/location-factors", async (CostLiveDbContext db, CancellationToken ct) =>
            (await db.LocationFactors.AsNoTracking()
                .OrderByDescending(f => f.IsSample).ThenBy(f => f.State).ThenBy(f => f.Name).ThenBy(f => f.RegionCode)
                .ToListAsync(ct)).Select(ToDto)).RequireMember(OrgRole.Viewer);
    }

    internal static LocationFactorDto ToDto(LocationFactor f) =>
        new(f.Id, f.RegionCode, f.Name, f.Factor, f.IsSample, f.State, f.LaborFactor, f.LaborShare, f.Basis, f.SourceNote);
}
