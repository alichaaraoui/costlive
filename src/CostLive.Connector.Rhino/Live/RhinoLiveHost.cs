using CostLive.Connector.Core.Live;
using CostLive.Connector.Rhino.Tracking;
using CostLive.Contracts;
using Rhino;
using Rhino.Geometry;

namespace CostLive.Connector.Rhino.Live;

/// <summary>
/// Core's <see cref="ILiveHost"/> for Rhino (spec 11 §2, §8): everything runs on Rhino's UI thread through
/// <see cref="RhinoApp.InvokeOnUiThread"/>. Extraction, selection and the heatmap go through the tracker's maps.
/// </summary>
public sealed class RhinoLiveHost(ChangeTracker tracker, Action<string> onRejected) : ILiveHost
{
    private readonly HeatmapConduit _heatmap = new();

    public void Post(Action action) => RhinoApp.InvokeOnUiThread(action);

    public IReadOnlyList<ElementDto>? ExtractSnapshot()
    {
        if (tracker.Document.IsClosing) return null;
        var (elements, warnings) = tracker.ResetFromDocument();
        foreach (var w in warnings)
            Connection.Log.Warn($"Floor object {w.FloorKey} sits inside mass {w.MassKey}: {w.Message}.");
        return elements;
    }

    /// <summary>Selects the objects behind the ids (derived mass parts select their mass) and zooms to them.</summary>
    public void Select(IReadOnlyList<long> elementIds)
    {
        var doc = tracker.Document;
        var ids = elementIds.Select(e => tracker.TryGetObject(e, out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty).Distinct().ToList();
        doc.Objects.UnselectAll();
        if (ids.Count == 0)
        {
            doc.Views.Redraw();
            return;
        }

        doc.Objects.Select(ids);
        var box = BoundingBox.Empty;
        foreach (var id in ids)
            if (doc.Objects.FindId(id) is { } obj) box.Union(obj.Geometry.GetBoundingBox(true));
        if (box.IsValid && doc.Views.ActiveView is { } view)
        {
            box.Inflate(box.Diagonal.Length * 0.1);
            view.ActiveViewport.ZoomBoundingBox(box);
        }
        doc.Views.Redraw();
        Connection.Log.Say($"selected {ids.Count} object(s) from the dashboard.");
    }

    public void ApplyHeatmap(HeatmapDto heatmap)
    {
        var colours = HeatmapConduit.Colours(heatmap, e => tracker.TryGetObject(e, out var id) ? id : null);
        _heatmap.Show(tracker.Document, colours);
        Connection.Log.Say($"cost heatmap on {colours.Count} object(s) ({heatmap.Metric}). The file is not changed.");
    }

    public void ClearHeatmap() => _heatmap.Clear(tracker.Document);

    public void OnRejected(string message) => onRejected(message);

    /// <summary>Turns the heatmap off without a redraw request from the server (disconnect).</summary>
    public void Shutdown()
    {
        if (_heatmap.Enabled) _heatmap.Clear(tracker.Document);
    }
}
