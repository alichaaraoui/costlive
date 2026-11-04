namespace CostLive.Api.Data;

/// <summary>
/// SAMPLE construction cost benchmarks, $/SF of gross floor area at the national average (spec 03 benchmarks).
/// Illustrative round numbers for the prototype, not from RSMeans or any licensed source. Seeded by migration
/// <c>RatesAndReporting</c> (HasData), so fresh and upgraded databases get the same rows.
/// </summary>
public static class SampleBenchmarks
{
    private const string Note = "SAMPLE: illustrative national $/SF ranges for the prototype, not from any licensed source";

    private static Benchmark B(int n, string type, string name, decimal low, decimal median, decimal high) => new()
    {
        Id = Guid.Parse($"00000000-0000-0000-0000-0000000f{n:x4}"),
        BuildingType = type,
        Name = name,
        LowPerSf = low,
        MedianPerSf = median,
        HighPerSf = high,
        IsSample = true,
        SourceNote = Note,
    };

    public static readonly Benchmark[] All =
    [
        B(1, "office", "Office", 210m, 280m, 380m),
        B(2, "mixed-use", "Mixed-use", 200m, 255m, 340m),
        B(3, "multifamily", "Multifamily residential", 170m, 225m, 300m),
        B(4, "retail", "Retail", 140m, 190m, 260m),
        B(5, "k12-school", "K-12 school", 260m, 320m, 420m),
        B(6, "higher-ed", "Higher education", 320m, 420m, 560m),
        B(7, "healthcare", "Healthcare", 450m, 600m, 850m),
        B(8, "laboratory", "Laboratory", 500m, 680m, 950m),
        B(9, "hotel", "Hotel", 250m, 330m, 450m),
        B(10, "warehouse", "Warehouse", 90m, 130m, 180m),
        B(11, "civic", "Civic and cultural", 300m, 400m, 520m),
    ];
}
