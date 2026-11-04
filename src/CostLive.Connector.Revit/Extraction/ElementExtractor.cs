using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using CostLive.Connector.Core;
using CostLive.Contracts;
using Categories = CostLive.Contracts.Categories;

namespace CostLive.Connector.Revit.Extraction;

/// <summary>
/// Element → <see cref="ElementDto"/> per spec 06 §4. Revit thread only. Reads quantities, type names,
/// compound-structure layers and a few parameters; never geometry (hard rule 2; railing path lengths are summed locally).
/// </summary>
public static class ElementExtractor
{
    /// <summary>All supported instances of the document, in one collector pass.</summary>
    public static List<ElementDto> ExtractAll(Document doc)
    {
        var result = new List<ElementDto>();
        var elements = new FilteredElementCollector(doc)
            .WherePasses(CategoryCatalog.CreateFilter())
            .WhereElementIsNotElementType()
            .ToElements();

        var failed = 0;
        foreach (var element in elements)
        {
            try
            {
                var dto = TryExtract(doc, element);
                if (dto is not null) result.Add(dto);
            }
            catch (Exception ex)
            {
                // One unreadable element must not lose the whole snapshot.
                if (failed++ < 10) Logging.FileLog.Error(ex, $"Extracting element {element.Id.Value} failed");
            }
        }
        if (failed > 0) Logging.FileLog.Warn($"{failed} element(s) could not be extracted");
        return result;
    }

    /// <summary>True when the element is in scope: supported category, model (not view-specific), in this document.</summary>
    public static bool IsIncluded(Document doc, Element? element) =>
        element is not null
        && element.IsValidObject
        && element is not ElementType
        && !element.ViewSpecific
        && CategoryCatalog.IsSupported(element.Category)
        && element.Document.Equals(doc);

    /// <summary>Extracts one element, or null when it's out of scope or unreadable.</summary>
    public static ElementDto? TryExtract(Document doc, Element element)
    {
        if (!IsIncluded(doc, element)) return null;
        // Unplaced rooms and areas have no boundary and no quantities: skip them (spec 06 §4).
        if (element is SpatialElement spatial && spatial.Location is null) return null;

        var category = CategoryCatalog.ContractName(element.Category);
        var type = doc.GetElement(element.GetTypeId()) as ElementType;
        var (designOption, optionKind, optionSet) = DesignOptionOf(doc, element);
        var (familyName, typeName) = NamesOf(element, type, category);

        var built = QuantityRules.Build(category, ReadRaw(doc, element, type, category));

        return new ElementDto(
            Key: element.UniqueId,
            ElementId: element.Id.Value,
            Category: category,
            FamilyName: familyName,
            TypeName: typeName,
            Level: LevelOf(doc, element, category),
            Phase: doc.GetElement(element.CreatedPhaseId)?.Name,
            IsDemolished: element.DemolishedPhaseId != ElementId.InvalidElementId,
            DesignOption: designOption,
            OptionKind: optionKind,
            Q: built.Q,
            Params: built.Params,
            Layers: built.Layers,
            DesignOptionSet: optionSet);
    }

    /// <summary>Rooms and areas have no type: family is "Room"/"Area" and type is the room or area name.</summary>
    private static (string Family, string Type) NamesOf(Element e, ElementType? type, string category) => category switch
    {
        Categories.Rooms => ("Room", Str(e, BuiltInParameter.ROOM_NAME) ?? e.Name ?? string.Empty),
        Categories.Areas => ("Area", Str(e, BuiltInParameter.ROOM_NAME) ?? e.Name ?? string.Empty),
        _ => (type?.FamilyName ?? string.Empty, type?.Name ?? string.Empty),
    };

    private static RawElementValues ReadRaw(Document doc, Element e, ElementType? type, string category)
    {
        switch (category)
        {
            case Categories.Walls:
                return new RawElementValues
                {
                    AreaSf = Dbl(e, BuiltInParameter.HOST_AREA_COMPUTED),
                    VolumeCf = Dbl(e, BuiltInParameter.HOST_VOLUME_COMPUTED),
                    LengthLf = Dbl(e, BuiltInParameter.CURVE_ELEM_LENGTH),
                    WallFunction = WallFunctionOf(type),
                    WallKind = (type as WallType)?.Kind.ToString(),
                    Structural = Bool(e, BuiltInParameter.WALL_STRUCTURAL_SIGNIFICANT),
                    Layers = LayersOf(doc, type),
                };
            case Categories.Floors:
                return new RawElementValues
                {
                    AreaSf = Dbl(e, BuiltInParameter.HOST_AREA_COMPUTED),
                    VolumeCf = Dbl(e, BuiltInParameter.HOST_VOLUME_COMPUTED),
                    Structural = Bool(e, BuiltInParameter.FLOOR_PARAM_IS_STRUCTURAL),
                    Layers = LayersOf(doc, type),
                };
            case Categories.Roofs:
                return new RawElementValues
                {
                    AreaSf = Dbl(e, BuiltInParameter.HOST_AREA_COMPUTED),
                    VolumeCf = Dbl(e, BuiltInParameter.HOST_VOLUME_COMPUTED),
                    Layers = LayersOf(doc, type),
                };
            case Categories.Ceilings:
                return new RawElementValues
                {
                    AreaSf = Dbl(e, BuiltInParameter.HOST_AREA_COMPUTED),
                    Layers = LayersOf(doc, type),
                };
            case Categories.Doors:
            case Categories.Windows:
                return new RawElementValues
                {
                    WidthFt = type is null ? null : Dbl(type, BuiltInParameter.FAMILY_WIDTH_PARAM),
                    HeightFt = type is null ? null : Dbl(type, BuiltInParameter.FAMILY_HEIGHT_PARAM),
                };
            case Categories.StructuralColumns:
                return new RawElementValues
                {
                    VolumeCf = Dbl(e, BuiltInParameter.HOST_VOLUME_COMPUTED),
                    LengthLf = Dbl(e, BuiltInParameter.INSTANCE_LENGTH_PARAM),
                    FallbackLengthLf = BoundingBoxHeight(e),
                };
            case Categories.StructuralFraming:
                return new RawElementValues
                {
                    VolumeCf = Dbl(e, BuiltInParameter.HOST_VOLUME_COMPUTED),
                    LengthLf = Dbl(e, BuiltInParameter.STRUCTURAL_FRAME_CUT_LENGTH),
                    FallbackLengthLf = Dbl(e, BuiltInParameter.INSTANCE_LENGTH_PARAM),
                };
            case Categories.StructuralFoundation:
                return new RawElementValues { VolumeCf = Dbl(e, BuiltInParameter.HOST_VOLUME_COMPUTED) };
            case Categories.Railings:
                return new RawElementValues { LengthLf = RailingLength(e) };
            case Categories.CurtainWallPanels:
                return new RawElementValues
                {
                    AreaSf = Dbl(e, BuiltInParameter.HOST_AREA_COMPUTED),
                    Material = MaterialOf(doc, e, type),
                };
            case Categories.CurtainWallMullions:
                return new RawElementValues
                {
                    LengthLf = Dbl(e, BuiltInParameter.CURVE_ELEM_LENGTH) ?? (e.Location as LocationCurve)?.Curve?.Length,
                };
            case Categories.Casework:
            case Categories.PlumbingFixtures:
            case Categories.SpecialtyEquipment:
            case Categories.GenericModel:
            case Categories.Toposolid:
                return new RawElementValues
                {
                    AreaSf = Dbl(e, BuiltInParameter.HOST_AREA_COMPUTED),
                    VolumeCf = Dbl(e, BuiltInParameter.HOST_VOLUME_COMPUTED),
                    Material = MaterialOf(doc, e, type),
                };
            case Categories.Rooms:
                if (e is not Room room) return new RawElementValues();
                return new RawElementValues
                {
                    AreaSf = room.Area,
                    PerimeterLf = room.Perimeter,
                    VolumeCf = room.Volume,
                    UnboundedHeightFt = room.UnboundedHeight,
                    FloorFinish = Str(e, BuiltInParameter.ROOM_FINISH_FLOOR),
                    WallFinish = Str(e, BuiltInParameter.ROOM_FINISH_WALL),
                    CeilingFinish = Str(e, BuiltInParameter.ROOM_FINISH_CEILING),
                    BaseFinish = Str(e, BuiltInParameter.ROOM_FINISH_BASE),
                };
            case Categories.Areas:
                if (e is not Area area) return new RawElementValues();
                return new RawElementValues { AreaSf = area.Area, AreaScheme = area.AreaScheme?.Name };
            default: // Stairs: count only.
                return new RawElementValues();
        }
    }

    private static string? LevelOf(Document doc, Element e, string category)
    {
        var levelId = e.LevelId;
        if (category == Categories.Walls)
            levelId = e.get_Parameter(BuiltInParameter.WALL_BASE_CONSTRAINT)?.AsElementId() ?? ElementId.InvalidElementId;
        if (levelId is null || levelId == ElementId.InvalidElementId) return null;
        return doc.GetElement(levelId)?.Name;
    }

    private static (string? Name, DesignOptionKind Kind, string? Set) DesignOptionOf(Document doc, Element e)
    {
        var option = e.DesignOption;
        if (option is null) return (null, DesignOptionKind.Main, null);
        var setId = option.get_Parameter(BuiltInParameter.OPTION_SET_ID)?.AsElementId();
        var setName = setId is null || setId == ElementId.InvalidElementId ? null : doc.GetElement(setId)?.Name;
        return (option.Name, option.IsPrimary ? DesignOptionKind.Primary : DesignOptionKind.Secondary, setName);
    }

    /// <summary>Compound-structure layers of a wall/floor/roof/ceiling type, exterior (or top) first; null without one.</summary>
    private static IReadOnlyList<RawLayer>? LayersOf(Document doc, ElementType? type)
    {
        if (type is not HostObjAttributes host) return null;
        var structure = host.GetCompoundStructure();
        if (structure is null) return null;
        var layers = new List<RawLayer>();
        foreach (var layer in structure.GetLayers())
            layers.Add(new RawLayer(layer.Function.ToString(), MaterialName(doc, layer.MaterialId), layer.Width));
        return layers;
    }

    /// <summary>Instance material, then type material, then the first layer material of a compound type (toposolid).</summary>
    private static string? MaterialOf(Document doc, Element e, ElementType? type)
    {
        var name = MaterialName(doc, e.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM)?.AsElementId())
                   ?? MaterialName(doc, type?.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM)?.AsElementId());
        if (name is not null || type is not HostObjAttributes host) return name;
        var structure = host.GetCompoundStructure();
        if (structure is null) return null;
        foreach (var layer in structure.GetLayers())
            if (MaterialName(doc, layer.MaterialId) is { } layerMaterial) return layerMaterial;
        return null;
    }

    private static string? MaterialName(Document doc, ElementId? id) =>
        id is null || id == ElementId.InvalidElementId ? null : (doc.GetElement(id) as Material)?.Name;

    private static string? WallFunctionOf(ElementType? type)
    {
        var p = type?.get_Parameter(BuiltInParameter.FUNCTION_PARAM);
        if (p is null || !p.HasValue || p.StorageType != StorageType.Integer) return null;
        var value = p.AsInteger();
        return Enum.IsDefined(typeof(WallFunction), value) ? ((WallFunction)value).ToString() : null;
    }

    private static double? RailingLength(Element e)
    {
        if (e is not Railing railing) return null;
        double total = 0;
        foreach (var curve in railing.GetPath())
            total += curve.Length;
        return total;
    }

    private static double? BoundingBoxHeight(Element e)
    {
        var box = e.get_BoundingBox(null);
        return box is null ? null : box.Max.Z - box.Min.Z;
    }

    private static double? Dbl(Element e, BuiltInParameter bip)
    {
        var p = e.get_Parameter(bip);
        return p is not null && p.HasValue && p.StorageType == StorageType.Double ? p.AsDouble() : null;
    }

    private static bool? Bool(Element e, BuiltInParameter bip)
    {
        var p = e.get_Parameter(bip);
        return p is not null && p.HasValue && p.StorageType == StorageType.Integer ? p.AsInteger() != 0 : null;
    }

    private static string? Str(Element e, BuiltInParameter bip)
    {
        var p = e.get_Parameter(bip);
        return p is not null && p.HasValue && p.StorageType == StorageType.String ? p.AsString() : null;
    }
}
