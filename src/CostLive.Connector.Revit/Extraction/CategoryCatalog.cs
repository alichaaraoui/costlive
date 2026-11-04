using Autodesk.Revit.DB;
using CostLive.Contracts;

namespace CostLive.Connector.Revit.Extraction;

/// <summary>Supported categories (spec 01 §3 and §7.2, spec 06 §4).</summary>
public static class CategoryCatalog
{
    /// <summary>Same list as <see cref="Categories.Supported"/>, as Revit enums.</summary>
    /// <remarks>
    /// Curtain panels and mullions are supported since M9: curtain wall hosts are priced only for their perimeter
    /// (spec 02 appendix B rule 1), so panels and mullions no longer double count.
    /// </remarks>
    public static IReadOnlyList<BuiltInCategory> Supported { get; } =
    [
        BuiltInCategory.OST_Walls,
        BuiltInCategory.OST_Floors,
        BuiltInCategory.OST_Roofs,
        BuiltInCategory.OST_Ceilings,
        BuiltInCategory.OST_Doors,
        BuiltInCategory.OST_Windows,
        BuiltInCategory.OST_StructuralColumns,
        BuiltInCategory.OST_StructuralFraming,
        BuiltInCategory.OST_StructuralFoundation,
        BuiltInCategory.OST_Stairs,
        BuiltInCategory.OST_StairsRailing,
        BuiltInCategory.OST_CurtainWallPanels,
        BuiltInCategory.OST_CurtainWallMullions,
        BuiltInCategory.OST_Casework,
        BuiltInCategory.OST_PlumbingFixtures,
        BuiltInCategory.OST_SpecialityEquipment,
        BuiltInCategory.OST_GenericModel,
        BuiltInCategory.OST_Toposolid,
        BuiltInCategory.OST_Rooms,
        BuiltInCategory.OST_Areas,
    ];

    private static readonly HashSet<long> SupportedIds = Supported.Select(c => (long)c).ToHashSet();

    /// <summary>A new filter each call: Revit filters are API objects and must be created on Revit's thread.</summary>
    public static ElementMulticategoryFilter CreateFilter() => new(Supported.ToList());

    /// <summary>True when the category id is one of <see cref="Supported"/>.</summary>
    public static bool IsSupported(Category? category) =>
        category is not null && SupportedIds.Contains(category.Id.Value);

    /// <summary>Contract category name, e.g. "OST_Walls".</summary>
    public static string ContractName(Category category) => ((BuiltInCategory)category.Id.Value).ToString();
}
