namespace CostLive.Contracts;

public enum DesignOptionKind { Main, Primary, Secondary }

/// <summary>Quantities in Revit internal imperial units: SF, CF, LF, count.</summary>
public sealed record Quantities(
    double AreaSf = 0,
    double VolumeCf = 0,
    double LengthLf = 0,
    int Count = 1);

public sealed record ElementDto(
    string Key,
    long ElementId,
    string Category,
    string FamilyName,
    string TypeName,
    string? Level,
    string? Phase,
    bool IsDemolished,
    string? DesignOption,
    DesignOptionKind OptionKind,
    Quantities Q,
    IReadOnlyDictionary<string, string>? Params = null);

public static class Categories
{
    public const string Walls = "OST_Walls";
    public const string Floors = "OST_Floors";
    public const string Roofs = "OST_Roofs";
    public const string Ceilings = "OST_Ceilings";
    public const string Doors = "OST_Doors";
    public const string Windows = "OST_Windows";
    public const string StructuralColumns = "OST_StructuralColumns";
    public const string StructuralFraming = "OST_StructuralFraming";
    public const string StructuralFoundation = "OST_StructuralFoundation";
    public const string Stairs = "OST_Stairs";
    public const string Railings = "OST_StairsRailing";

    public static readonly IReadOnlyList<string> Supported =
    [
        Walls, Floors, Roofs, Ceilings, Doors, Windows,
        StructuralColumns, StructuralFraming, StructuralFoundation, Stairs, Railings,
    ];
}

public static class ParamKeys
{
    public const string Function = "Function";
    public const string WallKind = "WallKind";
    public const string Structural = "Structural";
    public const string WidthIn = "WidthIn";
    public const string HeightIn = "HeightIn";
}
