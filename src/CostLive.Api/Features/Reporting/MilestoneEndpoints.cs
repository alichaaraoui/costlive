using System.Text.Json;
using CostLive.Api.Auth;
using CostLive.Api.Data;
using CostLive.Api.Live;
using CostLive.Contracts;
using Microsoft.EntityFrameworkCore;

namespace CostLive.Api.Features;

/// <summary>Estimate milestones (spec 04 §8): freeze, list, compare.</summary>
public static class MilestoneEndpoints
{
    /// <summary>Query value that stands for the live estimate in a comparison.</summary>
    public const string Current = "current";

    public static void MapMilestoneEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projects/{id:guid}/milestones");

        g.MapGet("", async (Guid id, CostLiveDbContext db, CancellationToken ct) =>
        {
            if (!await db.Projects.AnyAsync(p => p.Id == id, ct)) return Results.NotFound();
            var rows = await db.EstimateMilestones.AsNoTracking().Where(m => m.ProjectId == id)
                .OrderByDescending(m => m.FrozenAt).ThenByDescending(m => m.Id).ToListAsync(ct);
            return Results.Ok(rows.Select(ToDto));
        }).ForProject(ProjectAccess.Read);

        g.MapPost("", async (Guid id, CreateMilestone req, CostLiveDbContext db, LivePipeline pipeline, TimeProvider clock, CancellationToken ct) =>
        {
            var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);
            if (project is null) return Results.NotFound();
            var errors = new Dictionary<string, string[]>();
            if (string.IsNullOrWhiteSpace(req.Name)) errors["name"] = ["Name is required"];
            else if (req.Name.Trim().Length > 120) errors["name"] = ["Name is longer than 120 characters"];
            if (!MilestoneStages.IsValid(req.Stage)) errors["stage"] = ["Stage is Concept, SchematicDesign, DesignDevelopment, ConstructionDocuments or Custom"];
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            var estimate = await pipeline.CurrentEstimateAsync(id, ct);
            if (estimate is null) return Results.NotFound();
            var milestone = new EstimateMilestone
            {
                Id = Guid.CreateVersion7(),
                ProjectId = id,
                Name = req.Name.Trim(),
                Stage = req.Stage,
                Revision = estimate.Revision,
                TotalCost = estimate.TotalCost,
                CostPerSf = estimate.CostPerSf,
                CostLibraryVersionId = project.CostLibraryVersionId,
                Payload = JsonSerializer.Serialize(estimate, ContractJson.Options),
                FrozenAt = clock.GetUtcNow(),
                FrozenBy = TenantContext.UserId,
            };
            db.EstimateMilestones.Add(milestone);
            Audit.Record(db, project.OrganizationId, milestone.FrozenAt, "milestone", milestone.Id.ToString(), "create", null,
                new { milestone.Name, milestone.Stage, milestone.Revision, milestone.TotalCost });
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/projects/{id}/milestones/{milestone.Id}", ToDto(milestone));
        }).ForProject(ProjectAccess.Write);

        g.MapGet("/{milestoneId:guid}/estimate", async (Guid id, Guid milestoneId, CostLiveDbContext db, CancellationToken ct) =>
        {
            var m = await db.EstimateMilestones.AsNoTracking().SingleOrDefaultAsync(x => x.Id == milestoneId && x.ProjectId == id, ct);
            return m is null ? Results.NotFound() : Results.Ok(Estimate(m));
        }).ForProject(ProjectAccess.Read);

        g.MapGet("/compare", async (Guid id, string? a, string? b, CostLiveDbContext db, LivePipeline pipeline, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["a"] = ["Pass a and b: milestone ids or \"current\""] });
            var left = await SideAsync(id, a, db, pipeline, ct);
            var right = await SideAsync(id, b, db, pipeline, ct);
            if (left is null || right is null) return Results.NotFound();
            return Results.Ok(Compare(left.Value.Side, left.Value.Estimate, right.Value.Side, right.Value.Estimate));
        }).ForProject(ProjectAccess.Read);
    }

    internal static EstimateDto Estimate(EstimateMilestone m) => JsonSerializer.Deserialize<EstimateDto>(m.Payload, ContractJson.Options)!;

    private static MilestoneDto ToDto(EstimateMilestone m)
    {
        var e = Estimate(m);
        return new MilestoneDto(m.Id, m.Name, m.Stage, m.Revision, m.TotalCost, m.CostPerSf, m.FrozenAt, m.FrozenBy, e.LibraryName, e.IsSampleData);
    }

    private static async Task<(ComparedEstimate Side, EstimateDto Estimate)?> SideAsync(
        Guid projectId, string key, CostLiveDbContext db, LivePipeline pipeline, CancellationToken ct)
    {
        if (string.Equals(key, Current, StringComparison.OrdinalIgnoreCase))
        {
            var live = await pipeline.CurrentEstimateAsync(projectId, ct);
            if (live is null) return null;
            return (new ComparedEstimate(Current, "Current estimate", (live.Range?.Stage ?? DesignStage.SchematicDesign).ToString(),
                live.Revision, live.TotalCost, live.CostPerSf, live.ComputedAt), live);
        }
        if (!Guid.TryParse(key, out var mid)) return null;
        var m = await db.EstimateMilestones.AsNoTracking().SingleOrDefaultAsync(x => x.Id == mid && x.ProjectId == projectId, ct);
        if (m is null) return null;
        return (new ComparedEstimate(m.Id.ToString(), m.Name, m.Stage, m.Revision, m.TotalCost, m.CostPerSf, m.FrozenAt), Estimate(m));
    }

    /// <summary>Division and line deltas, B − A. Every division and line present on either side appears once.</summary>
    internal static MilestoneComparison Compare(ComparedEstimate sa, EstimateDto a, ComparedEstimate sb, EstimateDto b)
    {
        var da = a.Divisions.ToDictionary(d => d.Code);
        var db = b.Divisions.ToDictionary(d => d.Code);
        var divisions = da.Keys.Union(db.Keys).Order(StringComparer.Ordinal).Select(code =>
        {
            var x = da.GetValueOrDefault(code);
            var y = db.GetValueOrDefault(code);
            var la = (x?.Lines ?? []).ToDictionary(l => l.CostItemCode);
            var lb = (y?.Lines ?? []).ToDictionary(l => l.CostItemCode);
            var lines = la.Keys.Union(lb.Keys).Select(c =>
                {
                    var p = la.GetValueOrDefault(c);
                    var q = lb.GetValueOrDefault(c);
                    var any = (q ?? p)!;
                    return new LineComparison(c, any.Description, any.Unit, p?.Quantity ?? 0m, q?.Quantity ?? 0m,
                        p?.Total ?? 0m, q?.Total ?? 0m, (q?.Total ?? 0m) - (p?.Total ?? 0m));
                })
                .OrderByDescending(l => Math.Abs(l.Delta)).ThenBy(l => l.CostItemCode, StringComparer.Ordinal)
                .ToList();
            var ta = x?.Total ?? 0m;
            var tb = y?.Total ?? 0m;
            return new DivisionComparison(code, (y ?? x)!.Name, ta, tb, tb - ta, lines);
        }).ToList();

        var ma = a.Markups.GroupBy(m => m.Name).ToDictionary(g => g.Key, g => g.Sum(m => m.Amount));
        var mb = b.Markups.GroupBy(m => m.Name).ToDictionary(g => g.Key, g => g.Sum(m => m.Amount));
        var markups = a.Markups.Select(m => m.Name).Concat(b.Markups.Select(m => m.Name)).Distinct()
            .Select(n => new MarkupComparison(n, ma.GetValueOrDefault(n), mb.GetValueOrDefault(n), mb.GetValueOrDefault(n) - ma.GetValueOrDefault(n)))
            .ToList();

        return new MilestoneComparison(sa, sb, b.DirectCost - a.DirectCost, b.TotalCost - a.TotalCost, divisions, markups);
    }
}
