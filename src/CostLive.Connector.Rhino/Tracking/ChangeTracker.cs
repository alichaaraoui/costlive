using CostLive.Connector.Core;
using CostLive.Connector.Core.Rhino;
using CostLive.Connector.Rhino.Extraction;
using CostLive.Contracts;
using Rhino;
using Rhino.DocObjects;
using Rhino.DocObjects.Tables;

namespace CostLive.Connector.Rhino.Tracking;

/// <summary>
/// Document events → dirty object ids; on <c>RhinoApp.Idle</c> the dirty objects are re-extracted and the difference
/// goes into Core's <see cref="ChangeBuffer"/> (spec 11 §7). Handlers only record ids; extraction never runs inside an
/// event. Keeps what was last sent per object, so a mass that loses a floor removes that floor's key. Rhino thread.
/// </summary>
public sealed class ChangeTracker : IDisposable
{
    private readonly RhinoDoc _doc;
    private readonly ObjectExtractor _extractor;
    private readonly ChangeBuffer _buffer;
    private readonly HashSet<Guid> _dirty = [];
    private readonly Dictionary<Guid, IReadOnlyList<ElementDto>> _sent = [];
    private readonly Dictionary<long, Guid> _objectOf = [];
    private bool _attached;

    public ChangeTracker(RhinoDoc doc, ObjectExtractor extractor, ChangeBuffer buffer)
    {
        _doc = doc;
        _extractor = extractor;
        _buffer = buffer;
    }

    /// <summary>Raised after an idle flush recorded changes, with the number of objects re-extracted.</summary>
    public event Action<int>? Recorded;

    public RhinoDoc Document => _doc;

    /// <summary>The Rhino object behind an element id (derived mass parts map to their mass).</summary>
    public bool TryGetObject(long elementId, out Guid objectId) => _objectOf.TryGetValue(elementId, out objectId);

    /// <summary>Every element id sent for an object (a mass and its parts).</summary>
    public IEnumerable<(long ElementId, Guid ObjectId)> ElementObjects => _objectOf.Select(p => (p.Key, p.Value));

    public void Attach()
    {
        if (_attached) return;
        RhinoDoc.AddRhinoObject += OnObject;
        RhinoDoc.DeleteRhinoObject += OnObject;
        RhinoDoc.UndeleteRhinoObject += OnObject;
        RhinoDoc.ReplaceRhinoObject += OnReplace;
        RhinoDoc.ModifyObjectAttributes += OnAttributes;
        RhinoDoc.LayerTableEvent += OnLayer;
        RhinoDoc.InstanceDefinitionTableEvent += OnBlock;
        RhinoApp.Idle += OnIdle;
        _attached = true;
    }

    public void Dispose()
    {
        if (!_attached) return;
        RhinoDoc.AddRhinoObject -= OnObject;
        RhinoDoc.DeleteRhinoObject -= OnObject;
        RhinoDoc.UndeleteRhinoObject -= OnObject;
        RhinoDoc.ReplaceRhinoObject -= OnReplace;
        RhinoDoc.ModifyObjectAttributes -= OnAttributes;
        RhinoDoc.LayerTableEvent -= OnLayer;
        RhinoDoc.InstanceDefinitionTableEvent -= OnBlock;
        RhinoApp.Idle -= OnIdle;
        _attached = false;
    }

    /// <summary>
    /// Extracts every object and makes it the new baseline (Connect, resync). Returns the elements and any
    /// "possible double count" warnings (spec 11 §6, R3).
    /// </summary>
    public (IReadOnlyList<ElementDto> Elements, IReadOnlyList<PossibleDoubleCount> Warnings) ResetFromDocument()
    {
        _dirty.Clear();
        _sent.Clear();
        _objectOf.Clear();

        var all = new List<ElementDto>();
        var bounded = new List<BoundedElement>();
        var settings = new ObjectEnumeratorSettings
        {
            NormalObjects = true, LockedObjects = true, HiddenObjects = true, DeletedObjects = false,
            IncludeLights = false, IncludeGrips = false, ReferenceObjects = true,
        };
        foreach (var obj in _doc.Objects.GetObjectList(settings))
        {
            var extracted = _extractor.Extract(obj);
            if (extracted.Elements.Count == 0) continue;
            Remember(obj.Id, extracted.Elements);
            all.AddRange(extracted.Elements);
            if (extracted.BoundsFt is { } b)
                bounded.Add(new BoundedElement(obj.Id.ToString("D"), extracted.Elements[0].Category, b));
        }
        return (all, MassDecomposer.FindPossibleDoubleCounts(bounded));
    }

    private void OnObject(object? sender, RhinoObjectEventArgs e)
    {
        if (e.TheObject.Document?.RuntimeSerialNumber == _doc.RuntimeSerialNumber) _dirty.Add(e.ObjectId);
    }

    /// <summary>A transform or geometry edit: delete + add of the same id, coalesced into one upsert.</summary>
    private void OnReplace(object? sender, RhinoReplaceObjectEventArgs e)
    {
        if (e.Document?.RuntimeSerialNumber == _doc.RuntimeSerialNumber) _dirty.Add(e.ObjectId);
    }

    /// <summary>Layer or user text changed → reclassify.</summary>
    private void OnAttributes(object? sender, RhinoModifyObjectAttributesEventArgs e)
    {
        if (e.Document?.RuntimeSerialNumber == _doc.RuntimeSerialNumber) _dirty.Add(e.RhinoObject.Id);
    }

    /// <summary>Rename, user text, on/off: every object on that layer and its sub-layers is reclassified.</summary>
    private void OnLayer(object? sender, LayerTableEventArgs e)
    {
        if (e.Document?.RuntimeSerialNumber != _doc.RuntimeSerialNumber) return;
        var changed = e.NewState ?? e.OldState;
        if (changed is null) return;
        foreach (var layer in _doc.Layers)
        {
            if (layer.IsDeleted || (layer.Id != changed.Id && !layer.IsChildOf(changed.Id))) continue;
            foreach (var obj in _doc.Objects.FindByLayer(layer) ?? []) _dirty.Add(obj.Id);
        }
        // Objects that were skipped (layer turned back on) are not in the table yet: FindByLayer covers them too.
    }

    /// <summary>A block definition was edited: re-extract its instances.</summary>
    private void OnBlock(object? sender, InstanceDefinitionTableEventArgs e)
    {
        if (e.Document?.RuntimeSerialNumber != _doc.RuntimeSerialNumber) return;
        var definition = e.InstanceDefinitionIndex >= 0 && e.InstanceDefinitionIndex < _doc.InstanceDefinitions.Count
            ? _doc.InstanceDefinitions[e.InstanceDefinitionIndex]
            : null;
        foreach (var instance in definition?.GetReferences(1) ?? []) _dirty.Add(instance.Id);
    }

    private void OnIdle(object? sender, EventArgs e)
    {
        if (_dirty.Count == 0) return;
        var ids = _dirty.ToArray();
        _dirty.Clear();

        foreach (var id in ids) Reextract(id);
        Recorded?.Invoke(ids.Length);
    }

    private void Reextract(Guid id)
    {
        var obj = _doc.Objects.FindId(id);
        var current = obj is null || obj.IsDeleted ? [] : _extractor.Extract(obj).Elements;
        _sent.TryGetValue(id, out var previous);
        previous ??= [];

        var previousByKey = previous.ToDictionary(e => e.Key, StringComparer.Ordinal);
        foreach (var key in MassDecomposer.RemovedKeys(previous.Select(e => e.Key), current.Select(e => e.Key)))
            _buffer.Remove(key, previousByKey[key].Category);
        foreach (var element in current)
        {
            var known = previousByKey.TryGetValue(element.Key, out var before);
            if (known && ElementContent.Same(before, element)) continue; // display-only change (heatmap colour, etc.)
            _buffer.Upsert(element, known ? ChangeKind.Modified : ChangeKind.Added);
        }

        Forget(id, previous);
        if (current.Count > 0) Remember(id, current);
    }

    private void Remember(Guid id, IReadOnlyList<ElementDto> elements)
    {
        _sent[id] = elements;
        foreach (var e in elements) _objectOf[e.ElementId] = id;
    }

    private void Forget(Guid id, IReadOnlyList<ElementDto> elements)
    {
        _sent.Remove(id);
        foreach (var e in elements) _objectOf.Remove(e.ElementId);
    }
}
