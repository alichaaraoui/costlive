using CostLive.Api.Auth;
using CostLive.Api.Data;
using CostLive.Api.Live;
using CostLive.Engine;
using Microsoft.EntityFrameworkCore;

namespace CostLive.Api.Features;

public static class MappingEndpoints
{
    /// <summary>Priority band for exact-type assignments made in the dashboard (spec 02 §3).</summary>
    public const int ExactTypePriority = 1000;

    public static void MapMappingEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projects/{id:guid}/mapping-rules");

        g.MapGet("", async (Guid id, CostLiveDbContext db, CancellationToken ct) =>
        {
            var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);
            if (project is null) return Results.NotFound();
            var rules = await RulesFor(db, project).OrderByDescending(r => r.Priority).ThenBy(r => r.Id).ToListAsync(ct);
            return Results.Ok(rules.Select(ToDto));
        }).ForProject(ProjectAccess.Read);

        g.MapPost("", async (Guid id, CreateMappingRule req, CostLiveDbContext db, LivePipeline pipeline,
            TimeProvider clock, CancellationToken ct) =>
        {
            var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);
            if (project is null) return Results.NotFound();

            var errors = new Dictionary<string, string[]>();
            if (string.IsNullOrWhiteSpace(req.Category)) errors["category"] = ["Category is required"];
            if (string.IsNullOrWhiteSpace(req.TypeNameEquals)) errors["typeNameEquals"] = ["Type name is required"];
            if (!Enum.TryParse<QuantitySource>(req.QuantitySource, ignoreCase: false, out var source))
                errors["quantitySource"] = ["Must be Area, Volume, Length or Count"];

            var item = await db.CostItems.AsNoTracking()
                .SingleOrDefaultAsync(i => i.CostLibraryVersionId == project.CostLibraryVersionId && i.Code == req.CostItemCode, ct);
            if (item is null) errors["costItemCode"] = [$"Cost item {req.CostItemCode} does not exist in this project's library"];
            else if (item.Unit == nameof(CostUnit.GSF)) errors["costItemCode"] = [$"{item.Code} is a GSF allowance and cannot be mapped"];
            else if (!errors.ContainsKey("quantitySource") && item.Unit != PricingContext.UnitFor(source).ToString())
                errors["quantitySource"] = [$"Quantity source {source} requires unit {PricingContext.UnitFor(source)} but {item.Code} is {item.Unit}"];
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            var typeName = req.TypeNameEquals.Trim();
            var now = clock.GetUtcNow();

            // One exact rule per (project, category, type): replace an existing one.
            var existing = await db.MappingRules
                .Where(r => r.ProjectId == id && r.Category == req.Category && r.TypeNameEquals != null)
                .ToListAsync(ct);
            var replaced = existing.FirstOrDefault(r => string.Equals(r.TypeNameEquals!.Trim(), typeName, StringComparison.OrdinalIgnoreCase));
            if (replaced is not null)
            {
                Audit.Record(db, project.OrganizationId, now, "mapping_rule", replaced.Id.ToString(), "delete", ToDto(replaced), null);
                db.MappingRules.Remove(replaced);
            }

            var rule = new MappingRuleEntity
            {
                OrganizationId = project.OrganizationId,
                ProjectId = id,
                CostLibraryId = project.CostLibraryId,
                Category = req.Category,
                TypeNameEquals = typeName,
                QuantitySource = source.ToString(),
                CostItemCode = item!.Code,
                Priority = ExactTypePriority,
                CreatedAt = now,
            };
            db.MappingRules.Add(rule);
            await db.SaveChangesAsync(ct);
            Audit.Record(db, project.OrganizationId, now, "mapping_rule", rule.Id.ToString(), "create", null, ToDto(rule));
            await db.SaveChangesAsync(ct);

            await pipeline.ApplyPricingChangeAsync(id, $"Mapped \"{typeName}\" → {item.Code}", ct);
            return Results.Created($"/api/projects/{id}/mapping-rules/{rule.Id}", ToDto(rule));
        }).ForProject(ProjectAccess.Write);

        g.MapDelete("/{ruleId:long}", async (Guid id, long ruleId, CostLiveDbContext db, LivePipeline pipeline,
            TimeProvider clock, CancellationToken ct) =>
        {
            var rule = await db.MappingRules.SingleOrDefaultAsync(r => r.Id == ruleId && r.ProjectId == id, ct);
            if (rule is null) return Results.NotFound();

            Audit.Record(db, rule.OrganizationId, clock.GetUtcNow(), "mapping_rule", ruleId.ToString(), "delete", ToDto(rule), null);
            db.MappingRules.Remove(rule);
            await db.SaveChangesAsync(ct);

            await pipeline.ApplyPricingChangeAsync(id, $"Removed mapping for \"{rule.TypeNameEquals ?? rule.Category}\"", ct);
            return Results.NoContent();
        }).ForProject(ProjectAccess.Write);
    }

    private static IQueryable<MappingRuleEntity> RulesFor(CostLiveDbContext db, Project project) =>
        db.MappingRules.AsNoTracking().Where(r =>
            r.OrganizationId == project.OrganizationId &&
            r.CostLibraryId == project.CostLibraryId &&
            (r.ProjectId == null || r.ProjectId == project.Id));

    private static MappingRuleDto ToDto(MappingRuleEntity r) => new(
        r.Id, r.ProjectId is null ? "firm" : "project", r.Category, r.TypeNameEquals, r.TypeNameContains,
        r.FamilyNameContains, r.ParamKey, r.ParamValue, r.QuantitySource, r.CostItemCode, r.Priority,
        r.MaterialContains, r.LayerFunction, r.RoomFinish);
}
