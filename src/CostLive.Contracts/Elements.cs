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
    IReadOnlyDictionary<string, string>? Params = null,
    IReadOnlyList<LayerDto>? Layers = null,
    string? DesignOptionSet = null);

/// <summary>
/// One layer of a compound wall, floor, roof or ceiling type (spec 01 §7.1). Quantities are for this
/// element instance: AreaSf is the layer's face area, VolumeCf = AreaSf × ThicknessFt.
/// </summary>
public sealed record LayerDto(
    string Function,
    string? Material,
    double ThicknessFt,
    double AreaSf,
    double VolumeCf);

public static class LayerFunctions
{
    public const string Structure = "Structure";
    public const string Substrate = "Substrate";
    public const string Insulation = "Insulation";
    public const string Finish1 = "Finish1";
    public const string Finish2 = "Finish2";
    public const string Membrane = "Membrane";
    public const string StructuralDeck = "StructuralDeck";

    public static readonly IReadOnlyList<string> All =
        [Structure, Substrate, Insulation, Finish1, Finish2, Membrane, StructuralDeck];
}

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
    public const string CurtainWallPanels = "OST_CurtainWallPanels";
    public const string CurtainWallMullions = "OST_CurtainWallMullions";
    public const string Casework = "OST_Casework";
    public const string PlumbingFixtures = "OST_PlumbingFixtures";
    public const string SpecialtyEquipment = "OST_SpecialityEquipment";
    public const string GenericModel = "OST_GenericModel";
    public const string Toposolid = "OST_Toposolid";
    /// <summary>Rooms carry finishes (Params) and area/perimeter; priced by finish rules (spec 02 §10).</summary>
    public const string Rooms = "OST_Rooms";
    /// <summary>Area plan areas; the "Gross Building" scheme defines GFA when present (spec 02 §11).</summary>
    public const string Areas = "OST_Areas";
    /// <summary>A Rhino building mass (spec 11 §6): carries total floor area and volume; never priced, never unpriced,
    /// not in coverage. Its derived floor, facade, glazing and roof elements are priced instead.</summary>
    public const string Mass = "OST_Mass";

    public static readonly IReadOnlyList<string> Supported =
    [
        Walls, Floors, Roofs, Ceilings, Doors, Windows,
        StructuralColumns, StructuralFraming, StructuralFoundation, Stairs, Railings,
        CurtainWallPanels, CurtainWallMullions, Casework, PlumbingFixtures, SpecialtyEquipment,
        GenericModel, Toposolid, Rooms, Areas, Mass,
    ];
}

public static class ParamKeys
{
    public const string Function = "Function";
    public const string WallKind = "WallKind";
    public const string Structural = "Structural";
    public const string WidthIn = "WidthIn";
    public const string HeightIn = "HeightIn";

    // Rooms (spec 01 §7.2)
    public const string FloorFinish = "FloorFinish";
    public const string WallFinish = "WallFinish";
    public const string CeilingFinish = "CeilingFinish";
    public const string BaseFinish = "BaseFinish";
    /// <summary>Room unbounded height in feet, invariant culture.</summary>
    public const string HeightFt = "HeightFt";

    // Areas
    public const string AreaScheme = "AreaScheme";

    // Rhino masses (spec 11 §6)
    public const string FloorToFloorFt = "FloorToFloorFt";
    public const string GlazingRatio = "GlazingRatio";
    public const string BuildingType = "BuildingType";

    /// <summary>Instance or type "Material" parameter for single-material families (panels, casework, toposolid).</summary>
    public const string Material = "Material";
}
