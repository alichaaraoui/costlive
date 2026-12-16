using CostLive.Contracts;
using CostLive.Engine;
using static CostLive.Engine.Tests.TestData;

namespace CostLive.Engine.Tests;

/// <summary>Spec 02 §17: escalation from the library version's cost index date to the construction midpoint.</summary>
public class EscalationTests
{
    private static readonly CostItem Flat = new("X", "B2010", "Flat", CostUnit.EA, 100_000m);
    private static readonly MappingRule Rule = new(1, Categories.Doors, "X", QuantitySource.Count, 10);
    private static readonly DateOnly Index = new(2026, 1, 1);

    private static readonly Markup[] Defaults =
    [
        new("General Conditions", 0.08m, 1),
        new("Contractor OH&P", 0.10m, 2),
        new("Design Contingency", 0.10m, 3),
        new("Escalation", 0.03m, 4),
    ];

    private static EstimateCore Estimate(IReadOnlyList<Markup> markups, Escalation? escalation, DateOnly? index) =>
        EstimateAggregator.Estimate([Element(Categories.Doors, "Door")],
            Context([Flat], [Rule], markups: markups) with { Escalation = escalation, CostIndexDate = index, LibraryName = "Lib · v1" });

    [Fact]
    public void E23_computed_escalation_replaces_the_fixed_markup()
    {
        // 2026-01-01 → 2028-07-01 = 912 days = 2 years + 182 days at 4%: 1.04² × (1 + 0.04 × 182/365) − 1 = 0.1032.
        var escalation = new Escalation(new DateOnly(2028, 7, 1), 0.04m);
        Assert.Equal(0.1032m, escalation.PercentFrom(Index));

        var estimate = Estimate(Defaults, escalation, Index);

        var esc = estimate.Markups.Single(m => m.Name == "Escalation");
        Assert.Equal((0.1032m, 13_486.18m), (esc.Percent, esc.Amount));
        Assert.Equal(144_166.18m, estimate.TotalCost);
        Assert.Equal(4, estimate.Markups.Count);
        Assert.Equal(("Lib · v1", (DateOnly?)Index), (estimate.LibraryName, estimate.CostIndexDate));
    }

    [Fact]
    public void Without_escalation_or_index_date_the_fixed_markup_applies()
    {
        Assert.Equal(134_600.40m, Estimate(Defaults, null, Index).TotalCost);
        Assert.Equal(134_600.40m, Estimate(Defaults, new Escalation(new DateOnly(2028, 7, 1), 0.04m), null).TotalCost);
    }

    [Fact]
    public void Escalation_is_appended_when_the_project_has_no_escalation_markup()
    {
        var estimate = Estimate([new("General Conditions", 0.08m, 1)], new Escalation(new DateOnly(2027, 1, 1), 0.05m), Index);

        Assert.Equal(["General Conditions", "Escalation"], estimate.Markups.Select(m => m.Name));
        Assert.Equal((0.05m, 5_400.00m), (estimate.Markups[1].Percent, estimate.Markups[1].Amount));
        Assert.Equal(113_400.00m, estimate.TotalCost);
    }

    [Fact]
    public void A_midpoint_before_the_index_date_escalates_by_zero()
    {
        Assert.Equal(0m, new Escalation(new DateOnly(2025, 6, 1), 0.04m).PercentFrom(Index));
        Assert.Equal(0m, new Escalation(Index, 0.04m).PercentFrom(Index));
    }

    [Fact]
    public void Escalation_rate_outside_0_to_1_fails_validation()
    {
        var ctx = Context([Flat], [Rule], markups: Defaults) with { Escalation = new Escalation(new DateOnly(2028, 1, 1), 1.2m), CostIndexDate = Index };
        var ex = Assert.Throws<PricingConfigException>(ctx.Validate);
        Assert.Contains(ex.Errors, e => e.Contains("Escalation rate"));
    }

    [Fact]
    public void Effective_markups_leave_the_configured_markups_untouched()
    {
        var escalation = new Escalation(new DateOnly(2027, 1, 1), 0.05m);
        var ctx = Context([Flat], [Rule], markups: Defaults) with { Escalation = escalation, CostIndexDate = Index };
        Assert.Equal(0.05m, ctx.EffectiveMarkups.Single(m => m.Name == "Escalation").Percent);
        Assert.Equal(0.03m, ctx.Markups.Single(m => m.Name == "Escalation").Percent);
    }

    [Fact]
    public void E23b_market_basis_uses_known_index_growth_then_forecasts_the_rest()
    {
        // Known 2026-01-01 → 2026-10-01: ×1.0250; 2026-10-01 → 2028-07-01 = 639 days = 1 year + 274 days at 4%.
        var escalation = new Escalation(new DateOnly(2028, 7, 1), 0.04m, 1.0250m, new DateOnly(2026, 10, 1));
        Assert.Equal(0.0980m, escalation.PercentFrom(Index));
    }

    [Fact]
    public void E23b_market_basis_with_known_through_at_the_midpoint_is_the_index_growth()
    {
        var escalation = new Escalation(new DateOnly(2026, 7, 1), 0.04m, 1.0120m, new DateOnly(2026, 7, 1));
        Assert.Equal(0.0120m, escalation.PercentFrom(Index));
    }

    [Fact]
    public void E23b_market_basis_never_escalates_a_midpoint_before_the_index_date()
    {
        var escalation = new Escalation(new DateOnly(2025, 7, 1), 0.04m, 1.0500m, new DateOnly(2025, 7, 1));
        Assert.Equal(0m, escalation.PercentFrom(Index));
    }

    [Fact]
    public void E23b_known_factor_must_be_positive()
    {
        var ex = Assert.Throws<PricingConfigException>(() =>
            Estimate(Defaults, new Escalation(new DateOnly(2028, 7, 1), 0.04m, 0m, new DateOnly(2026, 10, 1)), Index));
        Assert.Contains("Escalation known factor must be > 0", ex.Message);
    }
}
