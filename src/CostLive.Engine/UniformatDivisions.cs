namespace CostLive.Engine;

/// <summary>UniFormat II level-2 division names (spec 02 §7).</summary>
public static class UniformatDivisions
{
    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A10"] = "Foundations",
        ["A20"] = "Basement Construction",
        ["B10"] = "Superstructure",
        ["B20"] = "Exterior Enclosure",
        ["B30"] = "Roofing",
        ["C10"] = "Interior Construction",
        ["C20"] = "Stairs",
        ["C30"] = "Interior Finishes",
        ["D10"] = "Conveying",
        ["D20"] = "Plumbing",
        ["D30"] = "HVAC",
        ["D40"] = "Fire Protection",
        ["D50"] = "Electrical",
        ["E10"] = "Equipment",
        ["E20"] = "Furnishings",
        ["F10"] = "Special Construction",
        ["G10"] = "Site Preparation",
        ["G20"] = "Site Improvements",
    };

    public static string CodeFor(string uniformat) => uniformat.Length >= 3 ? uniformat[..3].ToUpperInvariant() : uniformat;

    public static string NameFor(string divisionCode) => Names.GetValueOrDefault(divisionCode, divisionCode);
}
