using System.Diagnostics;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using CostLive.Connector.Core;
using CostLive.Connector.Revit.Extraction;
using CostLive.Connector.Revit.Logging;
using CostLive.Contracts;

namespace CostLive.Connector.Revit.Tracking;

/// <summary>
/// DocumentChanged → <see cref="ChangeBuffer"/> (spec 06 §5). Every member runs on Revit's thread
/// (the DocumentChanged handler or a dispatcher action), so the id cache needs no lock.
/// </summary>
public sealed class ChangeTracker
{
    private readonly Document _doc;
    private readonly ChangeBuffer _buffer;

    // ElementId.Value → last element sent: deleted elements can't be read any more, and an edit that leaves the
    // extracted element unchanged (heatmap overrides, hiding, moving a tag) must not reach the change log.
    private readonly Dictionary<long, ElementDto> _known = new();

    public ChangeTracker(Document doc, ChangeBuffer buffer)
    {
        _doc = doc;
        _buffer = buffer;
    }

    public Document Document => _doc;

    /// <summary>Replaces the id cache with the contents of a fresh snapshot.</summary>
    public void ResetCache(IEnumerable<ElementDto> elements)
    {
        _known.Clear();
        foreach (var e in elements) _known[e.ElementId] = e;
    }

    public void OnDocumentChanged(DocumentChangedEventArgs e)
    {
        var doc = e.GetDocument();
        if (doc is null || !doc.Equals(_doc)) return;

        var sw = Stopwatch.StartNew();
        var filter = CategoryCatalog.CreateFilter();

        var added = e.GetAddedElementIds(filter);
        var modified = new HashSet<ElementId>(e.GetModifiedElementIds(filter));
        var deleted = e.GetDeletedElementIds();

        // Type changes: re-extract every instance of a modified supported type.
        foreach (var id in modified.ToList())
        {
            if (_doc.GetElement(id) is ElementType type)
            {
                modified.Remove(id);
                foreach (var instanceId in InstancesOf(type)) modified.Add(instanceId);
            }
        }

        var removals = 0;
        foreach (var id in deleted)
        {
            if (_known.Remove(id.Value, out var gone))
            {
                _buffer.Remove(gone.Key, gone.Category);
                removals++;
            }
            // Unknown ids (annotations, other categories, types) are ignored.
        }

        var upserts = 0;
        foreach (var id in added)
            if (Track(id, ChangeKind.Added)) upserts++;
        foreach (var id in modified)
        {
            if (added.Contains(id)) continue;
            if (Track(id, ChangeKind.Modified)) upserts++;
        }

        sw.Stop();
        if (sw.ElapsedMilliseconds > 50)
            FileLog.Info($"DocumentChanged: {upserts} upserts, {removals} removals in {sw.ElapsedMilliseconds} ms");
    }

    private bool Track(ElementId id, ChangeKind kind)
    {
        var element = _doc.GetElement(id);
        ElementDto? dto = null;
        try
        {
            if (element is not null) dto = ElementExtractor.TryExtract(_doc, element);
        }
        catch (Exception ex)
        {
            FileLog.Error(ex, $"Extracting changed element {id.Value} failed");
        }

        if (dto is null)
        {
            // No longer in scope (or unreadable): if the server knows it, remove it.
            if (_known.Remove(id.Value, out var stale))
            {
                _buffer.Remove(stale.Key, stale.Category);
                return true;
            }
            return false;
        }

        if (kind == ChangeKind.Modified && _known.TryGetValue(dto.ElementId, out var before) && ElementContent.Same(before, dto))
            return false;

        _known[dto.ElementId] = dto;
        _buffer.Upsert(dto, kind);
        return true;
    }

    private IEnumerable<ElementId> InstancesOf(ElementType type)
    {
        if (!CategoryCatalog.IsSupported(type.Category)) return [];

        var rule = ParameterFilterRuleFactory.CreateEqualsRule(new ElementId(BuiltInParameter.ELEM_TYPE_PARAM), type.Id);
        return new FilteredElementCollector(_doc)
            .WherePasses(new ElementCategoryFilter(type.Category.Id))
            .WhereElementIsNotElementType()
            .WherePasses(new ElementParameterFilter(rule))
            .ToElementIds();
    }
}
