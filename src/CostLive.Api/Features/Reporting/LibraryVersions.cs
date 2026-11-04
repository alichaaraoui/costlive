using CostLive.Api.Auth;
using CostLive.Api.Data;
using CostLive.Api.Live;
using Microsoft.EntityFrameworkCore;

namespace CostLive.Api.Features;

/// <summary>Versioned cost libraries (spec 04 §7): listing, pinning a project, and the shared helpers.</summary>
public static class LibraryVersions
{
    /// <summary>Display name of a version, also <c>EstimateDto.LibraryName</c>: <c>Sample Library 2026 · v1</c>.</summary>
    public static string Label(string libraryName, int version) => $"{libraryName} · v{version}";

    public static Task<CostLibraryVersion?> LatestAsync(CostLiveDbContext db, Guid libraryId, CancellationToken ct) =>
        db.CostLibraryVersions.AsNoTracking()
            .Where(v => v.CostLibraryId == libraryId)
            .OrderByDescending(v => v.Version)
            .FirstOrDefaultAsync(ct);

    /// <summary>Libraries the organization can see: system libraries and its own.</summary>
    public static IQueryable<CostLibrary> Visible(CostLiveDbContext db, Guid organizationId) =>
        db.CostLibraries.Where(l => l.OrganizationId == null || l.OrganizationId == organizationId);

    /// <summary>
    /// A project's library family: its library, the library that one was copied from, and the organization's copies
    /// of either. "Upgrade" picks from these, so a project on SAMPLE can move to the firm's imported rates.
    /// </summary>
    public static async Task<List<CostLibrary>> FamilyAsync(CostLiveDbContext db, Project project, CancellationToken ct)
    {
        var lib = await db.CostLibraries.AsNoTracking().SingleAsync(l => l.Id == project.CostLibraryId, ct);
        var roots = new List<Guid> { lib.Id };
        if (lib.BasedOnLibraryId is { } baseId) roots.Add(baseId);
        var family = await Visible(db, project.OrganizationId).AsNoTracking()
            .Where(l => roots.Contains(l.Id) || (l.BasedOnLibraryId != null && roots.Contains(l.BasedOnLibraryId.Value)))
            .ToListAsync(ct);
        return family.OrderBy(l => l.Id == lib.Id ? 0 : 1).ThenBy(l => l.OrganizationId is null ? 1 : 0).ThenBy(l => l.Name).ToList();
    }

    public static async Task<List<LibraryVersionDto>> ListAsync(
        CostLiveDbContext db, IReadOnlyCollection<CostLibrary> libraries, Guid? pinnedVersionId, CancellationToken ct)
    {
        var ids = libraries.Select(l => l.Id).ToList();
        var versions = await db.CostLibraryVersions.AsNoTracking()
            .Where(v => ids.Contains(v.CostLibraryId))
            .Select(v => new { v, Items = db.CostItems.Count(i => i.CostLibraryVersionId == v.Id) })
            .ToListAsync(ct);
        var latest = versions.GroupBy(x => x.v.CostLibraryId).ToDictionary(g => g.Key, g => g.Max(x => x.v.Version));
        var byId = libraries.ToDictionary(l => l.Id);
        return versions
            .OrderBy(x => ids.IndexOf(x.v.CostLibraryId))
            .ThenByDescending(x => x.v.Version)
            .Select(x => ToDto(byId[x.v.CostLibraryId], x.v, x.Items, x.v.Id == pinnedVersionId, x.v.Version == latest[x.v.CostLibraryId]))
            .ToList();
    }

    public static LibraryVersionDto ToDto(CostLibrary lib, CostLibraryVersion v, int itemCount, bool isPinned, bool isLatest) =>
        new(v.Id, lib.Id, lib.Name, v.Version, Label(lib.Name, v.Version), v.CostIndexDate, v.SourceNote, itemCount,
            v.CreatedAt, v.CreatedBy, isPinned, isLatest, v.IsSample || lib.IsSample);

    /// <summary>
    /// Points the project at <paramref name="version"/>. When the library changes, the project's own mapping rules
    /// move with it (rules belong to a library's codes, spec 03 mapping_rules). Caller saves and re-prices.
    /// </summary>
    public static async Task PinAsync(CostLiveDbContext db, Project project, CostLibraryVersion version, CancellationToken ct)
    {
        if (project.CostLibraryId != version.CostLibraryId)
        {
            await db.MappingRules
                .Where(r => r.ProjectId == project.Id && r.CostLibraryId == project.CostLibraryId)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.CostLibraryId, version.CostLibraryId), ct);
            project.CostLibraryId = version.CostLibraryId;
        }
        project.CostLibraryVersionId = version.Id;
    }

    /// <summary>Spec 02 §1 validation of the rules the project would use against the version's items (empty = fine).</summary>
    public static async Task<IReadOnlyList<string>> RuleProblemsAsync(CostLiveDbContext db, Project project, CostLibraryVersion version, CancellationToken ct)
    {
        var items = await db.CostItems.AsNoTracking().Where(i => i.CostLibraryVersionId == version.Id).ToListAsync(ct);
        var rules = await db.MappingRules.AsNoTracking()
            .Where(r => r.OrganizationId == project.OrganizationId
                        && ((r.ProjectId == null && r.CostLibraryId == version.CostLibraryId)
                            || (r.ProjectId == project.Id && r.CostLibraryId == project.CostLibraryId)))
            .ToListAsync(ct);
        var context = new Engine.PricingContext(items.Select(Pricing.PricingContextLoader.ToItem).ToList(),
            rules.Select(Pricing.PricingContextLoader.ToRule).ToList(), 1m, [], null, null, false);
        try { context.Validate(); return []; }
        catch (Engine.PricingConfigException ex) { return ex.Errors; }
    }

    public static void MapLibraryVersionEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/cost-libraries/{libraryId:guid}/versions", async (Guid libraryId, Guid? projectId, Caller caller, CostLiveDbContext db, CancellationToken ct) =>
        {
            var lib = await Visible(db, caller.Org).AsNoTracking().SingleOrDefaultAsync(l => l.Id == libraryId, ct);
            if (lib is null) return Results.NotFound();
            Guid? pinned = projectId is { } pid
                ? await db.Projects.Where(p => p.Id == pid && p.OrganizationId == caller.Org).Select(p => (Guid?)p.CostLibraryVersionId).SingleOrDefaultAsync(ct)
                : null;
            return Results.Ok(await ListAsync(db, [lib], pinned, ct));
        }).RequireMember(OrgRole.Viewer);

        app.MapGet("/api/projects/{id:guid}/library-versions", async (Guid id, CostLiveDbContext db, CancellationToken ct) =>
        {
            var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);
            if (project is null) return Results.NotFound();
            return Results.Ok(await ListAsync(db, await FamilyAsync(db, project, ct), project.CostLibraryVersionId, ct));
        }).ForProject(ProjectAccess.Read);

        app.MapPut("/api/projects/{id:guid}/library-version", async (Guid id, PinLibraryVersion req, CostLiveDbContext db,
            ConnectionRegistry registry, LivePipeline pipeline, TimeProvider clock, CancellationToken ct) =>
        {
            var project = await db.Projects.SingleOrDefaultAsync(p => p.Id == id, ct);
            if (project is null) return Results.NotFound();
            var version = await db.CostLibraryVersions.AsNoTracking().Include(v => v.CostLibrary)
                .SingleOrDefaultAsync(v => v.Id == req.VersionId
                    && (v.CostLibrary!.OrganizationId == null || v.CostLibrary.OrganizationId == project.OrganizationId), ct);
            if (version is null)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["versionId"] = ["Unknown library version"] });

            var before = new { project.CostLibraryId, project.CostLibraryVersionId };
            if (project.CostLibraryVersionId != version.Id)
            {
                var problems = await RuleProblemsAsync(db, project, version, ct);
                if (problems.Count > 0)
                    return Results.Problem(title: "The project's mapping rules don't fit this version", detail: string.Join("; ", problems),
                        statusCode: StatusCodes.Status409Conflict);
                await PinAsync(db, project, version, ct);
                project.UpdatedAt = clock.GetUtcNow();
                Audit.Record(db, project.OrganizationId, project.UpdatedAt, "project", id.ToString(), "update", before,
                    new { project.CostLibraryId, project.CostLibraryVersionId });
                await db.SaveChangesAsync(ct);
                await pipeline.ApplyPricingChangeAsync(id, $"Rates → {Label(version.CostLibrary!.Name, version.Version)}", ct);
            }
            return Results.Ok(await ProjectEndpoints.LoadDetailAsync(db, registry, id, ct));
        }).ForProject(ProjectAccess.Write);
    }
}
