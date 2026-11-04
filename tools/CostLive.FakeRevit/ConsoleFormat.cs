using System.Globalization;

namespace CostLive.FakeRevit;

/// <summary>Console line formats of spec 07 §2 and §6.</summary>
public static class ConsoleFormat
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary><c>$9,512,340</c> (whole dollars).</summary>
    public static string Money(decimal amount)
    {
        var rounded = Math.Round(Math.Abs(amount), 0, MidpointRounding.AwayFromZero);
        return (amount < 0 && rounded != 0 ? "−$" : "$") + rounded.ToString("N0", Inv);
    }

    /// <summary><c>−$46,344</c> or <c>+$12,000</c>.</summary>
    public static string SignedMoney(decimal amount)
    {
        var rounded = Math.Round(amount, 0, MidpointRounding.AwayFromZero);
        return (rounded < 0 ? "−" : "+") + "$" + Math.Abs(rounded).ToString("N0", Inv);
    }

    /// <summary><c>step 3  rev 7  total $9,512,340  (−$46,344)  Deleted 6 windows on Level 4</c>.</summary>
    public static string StepLine(string label, long revision, decimal? total, decimal? delta, string description)
    {
        var totalText = total is null ? "total ?" : $"total {Money(total.Value)}";
        var deltaText = delta is null ? "" : $"  ({SignedMoney(delta.Value)})";
        return $"step {label}  rev {revision}  {totalText}{deltaText}  {description}";
    }

    /// <summary><c>SELECT 12 elements: 100204, 100205, …</c> (first 10 ids).</summary>
    public static string SelectLine(IReadOnlyList<long> ids)
    {
        var shown = string.Join(", ", ids.Take(10).Select(id => id.ToString(Inv)));
        var more = ids.Count > 10 ? ", …" : "";
        var noun = ids.Count == 1 ? "element" : "elements";
        return $"SELECT {ids.Count} {noun}: {shown}{more}";
    }

    /// <summary>
    /// <c>HEATMAP cost: 612 elements in 5 buckets  #FFFFB2 $0–$1,850 (123)  #FECC5C …</c> (spec 07 §2).
    /// Money for <c>cost</c>, dollars per SF with cents for <c>costPerSf</c>.
    /// </summary>
    public static string HeatmapLine(CostLive.Contracts.HeatmapDto heatmap)
    {
        var perSf = heatmap.Metric == "costPerSf";
        string Value(decimal v) => perSf ? "$" + v.ToString("N2", Inv) + "/SF" : Money(v);
        var count = heatmap.Buckets.Sum(b => b.ElementIds.Count);
        var buckets = string.Join("  ", heatmap.Buckets.Select(b =>
            $"{b.Color} {Value(b.From)}–{Value(b.To)} ({b.ElementIds.Count.ToString(Inv)})"));
        var noun = heatmap.Buckets.Count == 1 ? "bucket" : "buckets";
        return $"HEATMAP {heatmap.Metric}: {count.ToString(Inv)} elements in {heatmap.Buckets.Count.ToString(Inv)} {noun}  {buckets}".TrimEnd();
    }

    /// <summary><c>BUDGET Over at rev 12: total $10,123,456 vs budget $9,800,000 (+$323,456)</c>.</summary>
    public static string BudgetAlertLine(CostLive.Contracts.BudgetAlertDto alert) =>
        $"BUDGET {alert.Status} at rev {alert.Revision.ToString(Inv)}: total {Money(alert.TotalCost)} vs budget {Money(alert.Budget)} ({SignedMoney(alert.Variance)})";

    /// <summary>Nearest-rank percentile (p in 0..100) of a non-empty sample.</summary>
    public static double Percentile(IReadOnlyList<double> values, double p)
    {
        if (values.Count == 0) return 0;
        var sorted = values.Order().ToArray();
        var rank = (int)Math.Ceiling(p / 100 * sorted.Length);
        return sorted[Math.Clamp(rank - 1, 0, sorted.Length - 1)];
    }

    public static string BurstSummary(int acks, double elapsedSeconds, IReadOnlyList<double> roundTripsMs) =>
        string.Create(Inv,
            $"burst: {acks} acks in {elapsedSeconds:F2} s  {(elapsedSeconds > 0 ? acks / elapsedSeconds : 0):F1} acks/s  " +
            $"p50 {Percentile(roundTripsMs, 50):F1} ms  p95 {Percentile(roundTripsMs, 95):F1} ms");
}
