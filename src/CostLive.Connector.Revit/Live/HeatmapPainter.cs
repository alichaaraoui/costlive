using System.Globalization;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using CostLive.Connector.Revit.Logging;
using CostLive.Contracts;

namespace CostLive.Connector.Revit.Live;

/// <summary>
/// Colors elements in the active view by cost bucket (spec 06 §12). Revit thread only: every method is called from a
/// <see cref="RevitDispatcher"/> action, i.e. inside the ExternalEvent handler. The only document change the connector
/// makes: per-element view graphic overrides, in one undoable transaction, on the active view only.
/// </summary>
public sealed class HeatmapPainter(Document doc)
{
    private const string TransactionName = "CostLive heatmap";

    // View id → element ids this painter has overridden in that view.
    private readonly Dictionary<ElementId, HashSet<ElementId>> _painted = [];

    public void Apply(UIApplication app, HeatmapDto heatmap)
    {
        var view = ActiveViewOfTrackedDocument(app);
        if (view is null) return;
        if (!view.AreGraphicsOverridesAllowed())
        {
            FileLog.Info($"Heatmap ignored: view '{view.Name}' does not allow graphic overrides");
            return;
        }

        var solid = new FilteredElementCollector(doc)
            .OfClass(typeof(FillPatternElement))
            .Cast<FillPatternElement>()
            .FirstOrDefault(f => f.GetFillPattern().IsSolidFill);

        var painted = 0;
        using var tx = new Transaction(doc, TransactionName);
        if (tx.Start() != TransactionStatus.Started)
        {
            FileLog.Warn("Heatmap: could not start a transaction");
            return;
        }
        try
        {
            ResetOverrides(view);
            var ids = _painted[view.Id] = [];
            foreach (var bucket in heatmap.Buckets)
            {
                var settings = OverridesFor(ParseColor(bucket.Color), solid);
                foreach (var value in bucket.ElementIds)
                {
                    var id = new ElementId(value);
                    if (doc.GetElement(id) is null) continue;
                    view.SetElementOverrides(id, settings);
                    ids.Add(id);
                    painted++;
                }
            }
            tx.Commit();
            FileLog.Info($"Heatmap '{heatmap.Metric}': colored {painted} elements in '{view.Name}'");
        }
        catch (Exception ex)
        {
            if (tx.HasStarted() && !tx.HasEnded()) tx.RollBack();
            _painted.Remove(view.Id);
            FileLog.Error(ex, "Applying the heatmap failed");
        }
    }

    /// <summary>Removes every override this painter set, in every view it painted (views that still exist).</summary>
    public void Clear()
    {
        if (_painted.Count == 0 || !doc.IsValidObject) return;
        using var tx = new Transaction(doc, TransactionName + " (clear)");
        if (tx.Start() != TransactionStatus.Started) return;
        try
        {
            foreach (var viewId in _painted.Keys.ToList())
                if (doc.GetElement(viewId) is View view) ResetOverrides(view);
            _painted.Clear();
            tx.Commit();
            FileLog.Info("Heatmap cleared");
        }
        catch (Exception ex)
        {
            if (tx.HasStarted() && !tx.HasEnded()) tx.RollBack();
            FileLog.Error(ex, "Clearing the heatmap failed");
        }
    }

    private View? ActiveViewOfTrackedDocument(UIApplication app)
    {
        var uidoc = app.ActiveUIDocument;
        if (uidoc is null || !uidoc.Document.Equals(doc))
        {
            FileLog.Info("Heatmap ignored: the tracked document isn't active");
            return null;
        }
        if (doc.IsReadOnly || doc.IsModifiable)
        {
            FileLog.Info("Heatmap ignored: the document is read-only or already in a transaction");
            return null;
        }
        return uidoc.ActiveView;
    }

    private void ResetOverrides(View view)
    {
        if (!_painted.Remove(view.Id, out var ids)) return;
        var none = new OverrideGraphicSettings();
        foreach (var id in ids)
            if (doc.GetElement(id) is not null) view.SetElementOverrides(id, none);
    }

    private static OverrideGraphicSettings OverridesFor(Color color, FillPatternElement? solid)
    {
        var settings = new OverrideGraphicSettings()
            .SetProjectionLineColor(color)
            .SetCutLineColor(color)
            .SetSurfaceForegroundPatternColor(color)
            .SetCutForegroundPatternColor(color);
        if (solid is not null)
        {
            settings.SetSurfaceForegroundPatternId(solid.Id);
            settings.SetCutForegroundPatternId(solid.Id);
        }
        return settings;
    }

    /// <summary>"#RRGGBB" → Revit color; anything else is mid grey.</summary>
    public static Color ParseColor(string hex)
    {
        var s = hex.TrimStart('#');
        if (s.Length == 6 && int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
            return new Color((byte)(rgb >> 16), (byte)(rgb >> 8 & 0xFF), (byte)(rgb & 0xFF));
        return new Color(128, 128, 128);
    }
}
