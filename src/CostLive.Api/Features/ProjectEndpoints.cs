using CostLive.Api.Auth;
using CostLive.Api.Data;
using CostLive.Api.Live;
using CostLive.Api.Pricing;
using CostLive.Contracts;
using Microsoft.EntityFrameworkCore;

namespace CostLive.Api.Features;

public static class ProjectEndpoints
{
    public static void MapProjectEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projects");

        g.MapGet("", async (Caller caller, CostLiveDbContext db, ProjectStateStore store, ConnectionRegistry registry, CancellationToken ct) =>
        {
            var projects = await db.Projects.AsNoTracking()
                .Where(p => p.OrganizationId == caller.Org)
                .OrderBy(p => p.Name)
                .ToListAsync(ct);
            var statuses = await ConnectorStatuses.ForProjectsAsync(db, registry, projects.Select(p => p.Id).ToList(), ct);
            var result = new List<ProjectSummary>();
            foreach (var p in projects)
            {
                var estimate = (await store.GetAsync(p.Id, ct))?.Estimate;
                result.Add(new ProjectSummary(p.Id, p.Name, p.BuildingType, estimate?.TotalCost ?? 0m, estimate?.CostPerSf,
                    p.UpdatedAt, statuses[p.Id]));
            }
            return Results.Ok(result);
        }).RequireMember(OrgRole.Viewer);

        g.MapGet("/{id:guid}", async (Guid id, CostLiveDbContext db, ConnectionRegistry registry, CancellationToken ct) =>
        {
            var detail = await LoadDetailAsync(db, registry, id, ct);
            return detail is null ? Results.NotFound() : Results.Ok(detail);
        }).ForProject(ProjectAccess.Shared);

        g.MapPost("", async (CreateProject req, Caller caller, CostLiveDbContext db, ConnectionRegistry registry, TimeProvider clock, CancellationToken ct) =>
        {
            var errors = new Dictionary<string, string[]>();
            if (string.IsNullOrWhiteSpace(req.Name)) errors["name"] = ["Name is required"];
            if (req.Budget is < 0) errors["budget"] = ["Budget cannot be negative"];
            if (!await db.LocationFactors.AnyAsync(f => f.Id == req.LocationFactorId, ct)) errors["locationFactorId"] = ["Unknown location factor"];
            if (!await LibraryVisibleAsync(db, req.CostLibraryId, caller.Org, ct)) errors["costLibraryId"] = ["Unknown cost library"];
            if (errors.Count > 0) return Results.ValidationProblem(errors);
            var version = await LibraryVersions.LatestAsync(db, req.CostLibraryId, ct);
            if (version is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["costLibraryId"] = ["The library has no versions"] });

            var now = clock.GetUtcNow();
            var project = new Project
            {
                Id = Guid.CreateVersion7(),
                OrganizationId = caller.Org,
                Name = req.Name.Trim(),
                BuildingType = req.BuildingType,
                CostLibraryId = req.CostLibraryId,
                CostLibraryVersionId = version.Id,
                LocationFactorId = req.LocationFactorId,
                Budget = req.Budget,
                CreatedAt = now,
                UpdatedAt = now,
            };
            db.Projects.Add(project);
            foreach (var m in Engine.SampleLibrary.Markups)
                db.Markups.Add(new MarkupEntity { Id = Guid.CreateVersion7(), ProjectId = project.Id, Name = m.Name, Percent = m.Percent, SortOrder = m.SortOrder });
            Audit.Record(db, project.OrganizationId, now, "project", project.Id.ToString(), "create", null, req);
            await db.SaveChangesAsync(ct);

            var detail = await LoadDetailAsync(db, registry, project.Id, ct);
            return Results.Created($"/api/projects/{project.Id}", detail);
        }).RequireMember(OrgRole.Architect);

        // Owner only. Every project table cascades from projects, so one delete removes models, elements,
        // changes, snapshots, milestones, comments, share links and overrides. The audit entry stays.
        g.MapDelete("/{id:guid}", async (Guid id, Caller caller, CostLiveDbContext db, ProjectStateStore store,
            ConnectionRegistry registry, TimeProvider clock, CancellationToken ct) =>
        {
            var project = await db.Projects.SingleOrDefaultAsync(p => p.Id == id, ct);
            if (project is null) return Results.NotFound();
            Audit.Record(db, project.OrganizationId, clock.GetUtcNow(), "project", id.ToString(), "delete",
                new { project.Name, project.BuildingType }, null, caller.UserId);
            db.Projects.Remove(project);
            await db.SaveChangesAsync(ct);
            store.Evict(id);
            registry.Forget(id);
            return Results.NoContent();
        }).ForProject(ProjectAccess.Own);

        g.MapPatch("/{id:guid}", async (Guid id, UpdateProject req, CostLiveDbContext db, ConnectionRegistry registry,
            LivePipeline pipeline, TimeProvider clock, CancellationToken ct) =>
        {
            var project = await db.Projects.SingleOrDefaultAsync(p => p.Id == id, ct);
            if (project is null) return Results.NotFound();

            var errors = new Dictionary<string, string[]>();
            if (req.Name is not null && string.IsNullOrWhiteSpace(req.Name)) errors["name"] = ["Name cannot be empty"];
            if (req.Budget is < 0) errors["budget"] = ["Budget cannot be negative"];
            if (req.GfaOverrideSf is <= 0) errors["gfaOverrideSf"] = ["GFA override must be greater than 0"];
            if (req.LocationFactorId is { } lf && !await db.LocationFactors.AnyAsync(f => f.Id == lf, ct)) errors["locationFactorId"] = ["Unknown location factor"];
            if (req.CostLibraryId is { } lib && !await LibraryVisibleAsync(db, lib, project.OrganizationId, ct)) errors["costLibraryId"] = ["Unknown cost library"];
            if (req.DesignStage is { } stage && !Enum.IsDefined(stage)) errors["designStage"] = ["Unknown design stage"];
            if (req.BudgetNearPercent is < 0 or >= 1) errors["budgetNearPercent"] = ["Near band must be at least 0 and below 1"];
            if (req.EscalationBasis is not null and not (MarketEscalation.Flat or MarketEscalation.Market))
                errors["escalationBasis"] = ["Escalation basis must be flat or market"];
            if (req.EscalationRate is < 0 or >= 1) errors["escalationRate"] = ["Escalation rate must be at least 0 and below 1"];
            if (req.ClearEscalation != true && (req.EscalationMidpoint is not null || req.EscalationRate is not null)
                && ((req.EscalationMidpoint ?? project.EscalationMidpoint) is null || (req.EscalationRate ?? project.EscalationRate) is null))
                errors["escalation"] = ["Set both the construction midpoint and the annual escalation rate"];
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            CostLibraryVersion? newVersion = null;
            if (req.CostLibraryId is { } libId && libId != project.CostLibraryId)
            {
                newVersion = await LibraryVersions.LatestAsync(db, libId, ct);
                if (newVersion is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["costLibraryId"] = ["The library has no versions"] });
            }

            var before = new { project.Name, project.Budget, project.GfaOverrideSf, project.LocationFactorId, project.CostLibraryId, project.CostLibraryVersionId, project.DesignStage, project.BudgetNearPercent, project.EscalationMidpoint, project.EscalationRate, project.EscalationBasis };
            if (req.Name is not null) project.Name = req.Name.Trim();
            if (req.ClearBudget == true) project.Budget = null;
            else if (req.Budget is not null) project.Budget = req.Budget;
            if (req.ClearGfaOverride == true) project.GfaOverrideSf = null;
            else if (req.GfaOverrideSf is not null) project.GfaOverrideSf = req.GfaOverrideSf;
            if (req.LocationFactorId is not null) project.LocationFactorId = req.LocationFactorId.Value;
            if (newVersion is not null) await LibraryVersions.PinAsync(db, project, newVersion, ct);
            if (req.DesignStage is not null) (project.DesignStage, project.DesignStageSetByUser) = (req.DesignStage.Value.ToString(), true);
            if (req.BudgetNearPercent is not null) project.BudgetNearPercent = req.BudgetNearPercent.Value;
            if (req.ClearEscalation == true) (project.EscalationMidpoint, project.EscalationRate) = (null, null);
            else
            {
                if (req.EscalationMidpoint is not null) project.EscalationMidpoint = req.EscalationMidpoint;
                if (req.EscalationRate is not null) project.EscalationRate = req.EscalationRate;
            }
            if (req.EscalationBasis is not null) project.EscalationBasis = req.EscalationBasis;
            project.UpdatedAt = clock.GetUtcNow();

            var after = new { project.Name, project.Budget, project.GfaOverrideSf, project.LocationFactorId, project.CostLibraryId, project.CostLibraryVersionId, project.DesignStage, project.BudgetNearPercent, project.EscalationMidpoint, project.EscalationRate, project.EscalationBasis };
            Audit.Record(db, project.OrganizationId, project.UpdatedAt, "project", id.ToString(), "update", before, after);
            await db.SaveChangesAsync(ct);

            await pipeline.ApplyPricingChangeAsync(id, "Project settings updated", ct);
            return Results.Ok(await LoadDetailAsync(db, registry, id, ct));
        }).ForProject(ProjectAccess.Write);

        g.MapGet("/{id:guid}/estimate", async (Guid id, LivePipeline pipeline, CancellationToken ct) =>
        {
            var estimate = await pipeline.CurrentEstimateAsync(id, ct);
            return estimate is null ? Results.NotFound() : Results.Ok(estimate);
        }).ForProject(ProjectAccess.Shared);

        g.MapGet("/{id:guid}/systems", async (Guid id, LivePipeline pipeline, CancellationToken ct) =>
        {
            var systems = await pipeline.SystemsAsync(id, ct);
            return systems is null ? Results.NotFound() : Results.Ok(systems);
        }).ForProject(ProjectAccess.Read);

        g.MapGet("/{id:guid}/timeline", async (Guid id, int? limit, CostLiveDbContext db, CancellationToken ct) =>
        {
            if (!await db.Projects.AnyAsync(p => p.Id == id, ct)) return Results.NotFound();
            var take = Math.Clamp(limit ?? 200, 1, 1000);
            var points = await db.ChangeEvents.AsNoTracking()
                .Where(c => c.ProjectId == id)
                .OrderByDescending(c => c.Id)
                .Take(take)
                .Select(c => new TimelinePoint(c.At, c.Revision, c.TotalAfter, c.DeltaCost, c.Description, c.Kind))
                .ToListAsync(ct);
            points.Reverse(); // newest last
            return Results.Ok(points);
        }).ForProject(ProjectAccess.Read);

        g.MapGet("/{id:guid}/markups", async (Guid id, CostLiveDbContext db, CancellationToken ct) =>
        {
            if (!await db.Projects.AnyAsync(p => p.Id == id, ct)) return Results.NotFound();
            var markups = await db.Markups.AsNoTracking().Where(m => m.ProjectId == id).OrderBy(m => m.SortOrder)
                .Select(m => new MarkupDto(m.Name, m.Percent, m.SortOrder)).ToListAsync(ct);
            return Results.Ok(markups);
        }).ForProject(ProjectAccess.Read);

        g.MapPut("/{id:guid}/markups", async (Guid id, List<MarkupDto> req, CostLiveDbContext db, LivePipeline pipeline,
            TimeProvider clock, CancellationToken ct) =>
        {
            var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);
            if (project is null) return Results.NotFound();

            var errors = new Dictionary<string, string[]>();
            if (req.Any(m => string.IsNullOrWhiteSpace(m.Name))) errors["name"] = ["Every markup needs a name"];
            if (req.Any(m => m.Percent is < 0 or > 1)) errors["percent"] = ["Percent must be between 0 and 1"];
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            var existing = await db.Markups.Where(m => m.ProjectId == id).ToListAsync(ct);
            var before = existing.OrderBy(m => m.SortOrder).Select(m => new MarkupDto(m.Name, m.Percent, m.SortOrder)).ToList();
            db.Markups.RemoveRange(existing);
            foreach (var m in req)
                db.Markups.Add(new MarkupEntity { Id = Guid.CreateVersion7(), ProjectId = id, Name = m.Name.Trim(), Percent = m.Percent, SortOrder = m.SortOrder });
            Audit.Record(db, project.OrganizationId, clock.GetUtcNow(), "markup", id.ToString(), "update", before, req);
            await db.SaveChangesAsync(ct);

            await pipeline.ApplyPricingChangeAsync(id, "Markups updated", ct);
            return Results.Ok(req.OrderBy(m => m.SortOrder).ToList());
        }).ForProject(ProjectAccess.Write);
    }

    internal static Task<bool> LibraryVisibleAsync(CostLiveDbContext db, Guid libraryId, Guid organizationId, CancellationToken ct) =>
        db.CostLibraries.AnyAsync(l => l.Id == libraryId && (l.OrganizationId == null || l.OrganizationId == organizationId), ct);

    /// <summary>LP4: what the market basis would use for this project; null without an escalation setting.</summary>
    private static async Task<MarketEscalationDto?> MarketEscalationAsync(CostLiveDbContext db, Project p, CostLibraryVersion v, CancellationToken ct)
    {
        if (p.EscalationMidpoint is not { } midpoint) return null;
        var growth = await MarketEscalation.ComputeAsync(db, v.CostIndexDate, midpoint, ct);
        return new MarketEscalationDto(p.EscalationBasis, growth?.KnownThrough,
            growth is null ? null : Math.Round(growth.KnownFactor - 1m, 4, MidpointRounding.AwayFromZero), MarketEscalation.Series);
    }

    internal static async Task<ProjectDetail?> LoadDetailAsync(CostLiveDbContext db, ConnectionRegistry registry, Guid id, CancellationToken ct)
    {
        var p = await db.Projects.AsNoTracking()
            .Include(x => x.LocationFactor)
            .Include(x => x.CostLibrary)
            .Include(x => x.CostLibraryVersion)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return null;
        var lf = p.LocationFactor!;
        var lib = p.CostLibrary!;
        var v = p.CostLibraryVersion!;
        var itemCount = await db.CostItems.CountAsync(i => i.CostLibraryVersionId == v.Id, ct);
        var latest = await db.CostLibraryVersions.Where(x => x.CostLibraryId == lib.Id).MaxAsync(x => x.Version, ct);
        return new ProjectDetail(p.Id, p.Name, p.BuildingType, p.Budget, p.GfaOverrideSf,
            LibraryEndpoints.ToDto(lf),
            new CostLibraryDto(lib.Id, lib.Name, lib.Source, lib.IsSample),
            await ConnectorStatuses.ForProjectAsync(db, registry, p.Id, ct),
            Enum.Parse<DesignStage>(p.DesignStage),
            p.BudgetNearPercent,
            LibraryVersions.ToDto(lib, v, itemCount, isPinned: true, isLatest: v.Version == latest),
            p.EscalationMidpoint,
            p.EscalationRate,
            p.EscalationBasis,
            await MarketEscalationAsync(db, p, v, ct));
    }
}
