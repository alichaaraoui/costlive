using CostLive.Contracts;

namespace CostLive.Api.Live;

/// <summary>When a new estimate deserves a <c>BudgetAlert</c> (spec 04 §4, UC3).</summary>
public static class BudgetAlerts
{
    /// <summary>
    /// Only on a status change: to <c>Near</c> or <c>Over</c>, or back to <c>Under</c> from one of them.
    /// <c>None → Under</c> (first estimate, or a budget being set) is not news, and neither is losing the budget.
    /// </summary>
    public static BudgetAlertDto? For(EstimateDto? previous, EstimateDto current)
    {
        var before = previous?.BudgetStatus ?? BudgetStatus.None;
        var after = current.BudgetStatus ?? BudgetStatus.None;
        if (after == before || current.Budget is not { } budget) return null;

        var notify = after is BudgetStatus.Near or BudgetStatus.Over
                     || (after == BudgetStatus.Under && before is BudgetStatus.Near or BudgetStatus.Over);
        return notify
            ? new BudgetAlertDto(current.ProjectId, current.Revision, after, current.TotalCost, budget, current.TotalCost - budget, current.ComputedAt)
            : null;
    }
}
