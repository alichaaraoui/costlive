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
