using System.Diagnostics;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;
using CostLive.Connector.Core.Live;
using CostLive.Connector.Revit.Config;
using CostLive.Connector.Revit.Extraction;
using CostLive.Connector.Revit.Logging;
using CostLive.Connector.Revit.Tracking;
using CostLive.Connector.Revit.UI;
using CostLive.Contracts;

namespace CostLive.Connector.Revit.Live;

/// <summary>
/// One tracked document connected to the server (spec 06 §3). The connection, buffer, sequence and flusher live in
/// the shared <see cref="LiveSession"/> (Core); this class keeps only what needs Revit: the change tracker,
/// extraction, selection, heatmap and dialogs, always on Revit's thread through <see cref="RevitDispatcher"/>.
/// Created and stopped on Revit's thread.
/// </summary>
public sealed class ConnectorSession : ILiveHost
{
    private readonly RevitDispatcher _dispatcher;
    private readonly Document _doc;
    private readonly IntPtr _mainWindow;
    private readonly ChangeTracker _tracker;
    private readonly LiveSession _live;
    private readonly HeatmapPainter _heatmap;
    private UIApplication? _app;

    private ConnectorSession(UIApplication app, Document doc, ConnectorConfig config, RevitDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _doc = doc;
        _mainWindow = app.MainWindowHandle;
        ModelTitle = doc.Title;

        var options = new LiveSessionOptions(
            config.HubUrl,
            config.ProjectId,
            doc.ProjectInformation.UniqueId,
            doc.Title,
            App.ConnectorVersion,
            ConnectorHosts.Revit,
            app.Application.VersionNumber,
            config.DeviceToken);

        _heatmap = new HeatmapPainter(doc);
        _live = new LiveSession(options, this, FileConnectorLog.Instance);
        _tracker = new ChangeTracker(doc, _live.Buffer);
    }

    public string ModelTitle { get; }

    public bool IsStopped => _live.IsStopped;

    /// <summary>True if <paramref name="doc"/> is the tracked document.</summary>
    public bool Tracks(Document? doc) => doc is not null && doc.Equals(_doc);

    /// <summary>Builds the first snapshot synchronously, then connects in the background. Revit thread.</summary>
    public static ConnectorSession Start(UIApplication app, Document doc, ConnectorConfig config, RevitDispatcher dispatcher)
    {
        var session = new ConnectorSession(app, doc, config, dispatcher);
        StatusBar.Set(session._mainWindow, "CostLive: extracting model…");

        var sw = Stopwatch.StartNew();
        var elements = ElementExtractor.ExtractAll(doc);
        sw.Stop();
        FileLog.Info($"Extracted {elements.Count} elements from '{doc.Title}' in {sw.ElapsedMilliseconds} ms");
        StatusBar.Set(session._mainWindow, $"CostLive: {elements.Count} elements extracted in {sw.Elapsed.TotalSeconds:0.0} s, connecting…");

        session._tracker.ResetCache(elements);
        session._live.Start(elements);
        return session;
    }

    /// <summary>DocumentChanged for any document; ignored unless it's the tracked one. Revit thread.</summary>
    public void OnDocumentChanged(DocumentChangedEventArgs e)
    {
        if (_live.IsStopped) return;
        _tracker.OnDocumentChanged(e);
    }

    /// <summary>Resync button / server request: a fresh snapshot replaces everything. Any thread.</summary>
    public void RequestResync() => _live.RequestResync();

    /// <summary>Stops flushing and closes the connection without blocking Revit's thread.</summary>
    public void Stop() => _live.Stop();

    // ILiveHost: Post may be called from any thread; the rest run inside a posted action on Revit's thread.

    void ILiveHost.Post(Action action) => _dispatcher.Run(app =>
    {
        _app = app;
        action();
    });

    IReadOnlyList<ElementDto>? ILiveHost.ExtractSnapshot()
    {
        if (!_doc.IsValidObject) return null;
        var elements = ElementExtractor.ExtractAll(_doc);
        _tracker.ResetCache(elements);
        return elements;
    }

    /// <summary>SelectElements from the dashboard (spec 06 §6).</summary>
    void ILiveHost.Select(IReadOnlyList<long> elementIds)
    {
        var uidoc = _app?.ActiveUIDocument;
        if (uidoc is null || !uidoc.Document.Equals(_doc))
        {
            FileLog.Info("SelectElements ignored: the tracked document isn't active");
            return;
        }

        var ids = elementIds
            .Select(v => new ElementId(v))
            .Where(id => _doc.GetElement(id) is not null)
            .ToList();
        if (ids.Count == 0)
        {
            FileLog.Info($"SelectElements: none of {elementIds.Count} ids exist any more");
            return;
        }

        uidoc.Selection.SetElementIds(ids);
        uidoc.ShowElements(ids);
    }

    /// <summary>ApplyHeatmap from the server (spec 06 §12).</summary>
    void ILiveHost.ApplyHeatmap(HeatmapDto heatmap)
    {
        if (!_doc.IsValidObject || _app is null) return;
        _heatmap.Apply(_app, heatmap);
    }

    void ILiveHost.ClearHeatmap()
    {
        if (_doc.IsValidObject) _heatmap.Clear();
    }

    void ILiveHost.OnRejected(string message)
    {
        TaskDialog.Show("CostLive", $"The server refused this connector:\n\n{message}");
        App.Current?.EndSession(this);
    }
}
