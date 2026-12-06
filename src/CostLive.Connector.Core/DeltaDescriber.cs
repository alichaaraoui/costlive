using CostLive.Contracts;

namespace CostLive.Connector.Core;

/// <summary>Builds the human summary of a delta, e.g. "Modified 3 walls, added 1 door" (spec 06 §5).</summary>
public static class DeltaDescriber
{
    private static readonly Dictionary<string, (string One, string Many)> Names = new(StringComparer.Ordinal)
    {
        [Categories.Walls] = ("wall", "walls"),
        [Categories.Floors] = ("floor", "floors"),
        [Categories.Roofs] = ("roof", "roofs"),
        [Categories.Ceilings] = ("ceiling", "ceilings"),
        [Categories.Doors] = ("door", "doors"),
        [Categories.Windows] = ("window", "windows"),
        [Categories.StructuralColumns] = ("structural column", "structural columns"),
        [Categories.StructuralFraming] = ("structural framing member", "structural framing members"),
        [Categories.StructuralFoundation] = ("structural foundation", "structural foundations"),
        [Categories.Stairs] = ("stair", "stairs"),
        [Categories.Railings] = ("railing", "railings"),
        [Categories.CurtainWallPanels] = ("curtain panel", "curtain panels"),
        [Categories.CurtainWallMullions] = ("mullion", "mullions"),
        [Categories.Casework] = ("casework unit", "casework units"),
        [Categories.PlumbingFixtures] = ("plumbing fixture", "plumbing fixtures"),
        [Categories.SpecialtyEquipment] = ("specialty equipment item", "specialty equipment items"),
        [Categories.GenericModel] = ("generic model", "generic models"),
        [Categories.Toposolid] = ("toposolid", "toposolids"),
        [Categories.Rooms] = ("room", "rooms"),
        [Categories.Areas] = ("area", "areas"),
        [Categories.Mass] = ("mass", "masses"),
    };

    private static readonly ChangeKind[] KindOrder = [ChangeKind.Modified, ChangeKind.Added, ChangeKind.Removed];

    public const string NoChanges = "No changes";

    /// <summary>Friendly name for <paramref name="count"/> elements of a category; unknown categories read "element(s)".</summary>
    public static string CategoryName(string category, int count)
    {
        var (one, many) = Names.TryGetValue(category, out var n) ? n : ("element", "elements");
        return count == 1 ? one : many;
    }

    public static string Describe(IEnumerable<ChangeCount> counts)
    {
        ArgumentNullException.ThrowIfNull(counts);

        // Merge duplicates (same kind + category) and drop non-positive counts.
        var merged = counts
            .Where(c => c.Count > 0)
            .GroupBy(c => (c.Kind, c.Category))
            .Select(g => new ChangeCount(g.Key.Kind, g.Key.Category, g.Sum(c => c.Count)))
            .ToList();
        if (merged.Count == 0) return NoChanges;

        var parts = new List<string>();
        foreach (var kind in KindOrder)
        {
            var ofKind = merged
                .Where(c => c.Kind == kind)
                .OrderBy(c => CategoryRank(c.Category))
                .ThenBy(c => c.Category, StringComparer.Ordinal)
                .ToList();
            if (ofKind.Count == 0) continue;

            // Unknown categories share the "elements" wording: sum them so the text never repeats.
            var known = ofKind.Where(c => Names.ContainsKey(c.Category))
                .Select(c => $"{c.Count} {CategoryName(c.Category, c.Count)}");
            var unknownTotal = ofKind.Where(c => !Names.ContainsKey(c.Category)).Sum(c => c.Count);
            var items = known.ToList();
            if (unknownTotal > 0) items.Add($"{unknownTotal} {CategoryName(string.Empty, unknownTotal)}");

            parts.Add($"{Verb(kind)} {string.Join(", ", items)}");
        }

        var text = string.Join(", ", parts);
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    private static string Verb(ChangeKind kind) => kind switch
    {
        ChangeKind.Modified => "modified",
        ChangeKind.Added => "added",
        _ => "removed",
    };

    private static int CategoryRank(string category)
    {
        for (var i = 0; i < Categories.Supported.Count; i++)
            if (Categories.Supported[i] == category) return i;
        return int.MaxValue;
    }
}
