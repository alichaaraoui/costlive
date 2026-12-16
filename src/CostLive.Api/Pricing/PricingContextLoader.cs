using CostLive.Api.Data;
using CostLive.Contracts;
using CostLive.Engine;
using Microsoft.EntityFrameworkCore;

namespace CostLive.Api.Pricing;

/// <summary>Builds the engine's <see cref="PricingContext"/> for a project from the database.</summary>
public static class PricingContextLoader
{
    public static async Task<PricingContext> LoadAsync(CostLiveDbContext db, Project project, CancellationToken ct)
    {
        // M10: items come from the project's pinned library version (spec 03 cost_library_versions).
        var version = await db.CostLibraryVersions.AsNoTracking()
            .Include(v => v.CostLibrary)
            .SingleAsync(v => v.Id == project.CostLibraryVersionId, ct);
        var library = version.CostLibrary!;
        var items = await db.CostItems.AsNoTracking()
            .Where(i => i.CostLibraryVersionId == version.Id)
            .OrderBy(i => i.Code)
            .ToListAsync(ct);

        var factor = await db.LocationFactors.AsNoTracking()
            .Where(f => f.Id == project.LocationFactorId)
            .Select(f => f.Factor)
            .SingleAsync(ct);

        // M11: accepted contractor proposals replace the pinned version's rate on this project only (spec 04 §10).
        // Overrides are local rates (location factor included, as the dashboard and share view show them), so
        // convert back to a base rate: the engine multiplies by the factor again.
        var overrides = await db.ProjectRateOverrides.AsNoTracking()
            .Where(o => o.ProjectId == project.Id)
            .ToDictionaryAsync(o => o.CostItemCode, o => o.Rate, StringComparer.Ordinal, ct);
        foreach (var item in items)
            if (overrides.TryGetValue(item.Code, out var localRate)) item.Rate = RateOverrides.ToBaseRate(localRate, factor);

        // Firm-wide rules for this library + this project's own rules (spec 03 mapping_rules).
        var rules = await db.MappingRules.AsNoTracking()
            .Where(r => r.OrganizationId == project.OrganizationId
                        && r.CostLibraryId == project.CostLibraryId
                        && (r.ProjectId == null || r.ProjectId == project.Id))
            .ToListAsync(ct);

        var escalation = project is { EscalationMidpoint: { } midpoint, EscalationRate: { } rate } ? new Escalation(midpoint, rate) : null;
        if (escalation is not null && project.EscalationBasis == MarketEscalation.Market
            && await MarketEscalation.ComputeAsync(db, version.CostIndexDate, escalation.MidpointDate, ct) is { } growth)
            escalation = escalation with { KnownFactor = growth.KnownFactor, KnownThrough = growth.KnownThrough };

        var markups = await db.Markups.AsNoTracking()
            .Where(m => m.ProjectId == project.Id)
            .ToListAsync(ct);

        return new PricingContext(
            items.Select(ToItem).ToList(),
            rules.Select(ToRule).ToList(),
            factor,
            markups.Select(m => new Markup(m.Name, m.Percent, m.SortOrder)).ToList(),
            project.Budget,
            project.GfaOverrideSf,
            version.IsSample || library.IsSample,
            Enum.Parse<DesignStage>(project.DesignStage),
            project.BudgetNearPercent,
            version.CostIndexDate,
            escalation,
            Features.LibraryVersions.Label(library.Name, version.Version));
    }

    public static CostItem ToItem(CostItemEntity i) =>
        new(i.Code, i.Uniformat, i.Description, Enum.Parse<CostUnit>(i.Unit), i.Rate, i.WasteFactor, i.CarbonFactor);

    public static MappingRule ToRule(MappingRuleEntity r) => new(
        r.Id, r.Category, r.CostItemCode, Enum.Parse<QuantitySource>(r.QuantitySource), r.Priority,
        r.TypeNameEquals, r.TypeNameContains, r.FamilyNameContains, r.ParamKey, r.ParamValue,
        r.MaterialContains, r.LayerFunction, r.RoomFinish is null ? null : Enum.Parse<RoomFinish>(r.RoomFinish));
}
