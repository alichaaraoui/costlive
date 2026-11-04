using System.Diagnostics;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;
using CostLive.Connector.Core;
using CostLive.Connector.Revit.Config;
using CostLive.Connector.Revit.Extraction;
using CostLive.Connector.Revit.Logging;
using CostLive.Connector.Revit.Tracking;
using CostLive.Connector.Revit.UI;
using CostLive.Contracts;

namespace CostLive.Connector.Revit.Live;

/// <summary>
/// One tracked document connected to the server: tracker + buffer + flusher + client (spec 06 §3).
/// Created and stopped on Revit's thread. Callbacks from the client arrive on background threads
/// and only reach the Revit API through <see cref="RevitDispatcher"/>.
/// </summary>
public sealed class ConnectorSession
{
    /// <summary>Max ids honoured from one SelectElements call (the hub caps RequestSelect at 5,000).</summary>
    private const int MaxSelect = 5_000;

    private readonly RevitDispatcher _dispatcher;
    private readonly Document _doc;
    private readonly IntPtr _mainWindow;
    private readonly ChangeBuffer _buffer = new();
    private readonly SequenceCounter _sequence = new();
    private readonly ChangeTracker _tracker;
    private readonly LiveClient _client;
    private readonly DeltaFlusher _flusher;
    private readonly HeatmapPainter _heatmap;
    private volatile bool _stopped;

    private ConnectorSession(UIApplication app, Document doc, ConnectorConfig config, RevitDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _doc = doc;
        _mainWindow = app.MainWindowHandle;
        _tracker = new ChangeTracker(doc, _buffer);
        ModelTitle = doc.Title;

        var hello = new ConnectorHello(
            config.ProjectId,
            doc.ProjectInformation.UniqueId,
            doc.Title,
            SchemaVersion.Current,
            App.ConnectorVersion,
            app.Application.VersionNumber);

        _heatmap = new HeatmapPainter(doc);
        _client = new LiveClient(config.HubUrl, hello, _buffer, _sequence, BuildAndSendSnapshot, Select, OnRejected,
            ApplyHeatmap, ClearHeatmap, config.DeviceToken);
        _flusher = new DeltaFlusher(_client);
    }

    public string ModelTitle { get; }

    public bool IsStopped => _stopped;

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
        var ticket = session._client.MarkSnapshotPending();
        session._flusher.Start();
        _ = Task.Run(() => session._client.StartAsync(elements, ticket));
        return session;
    }

    /// <summary>DocumentChanged for any document; ignored unless it's the tracked one. Revit thread.</summary>
    public void OnDocumentChanged(DocumentChangedEventArgs e)
    {
        if (_stopped) return;
        _tracker.OnDocumentChanged(e);
    }

    /// <summary>Resync button / server request: a fresh snapshot replaces everything. Any thread.</summary>
    public void RequestResync()
    {
        if (_stopped) return;
        _client.RequestSnapshot();
    }

    /// <summary>Stops flushing and closes the connection without blocking Revit's thread.</summary>
    public void Stop()
    {
        if (_stopped) return;
        _stopped = true;
        _flusher.Dispose();
        _buffer.Clear();
        _ = Task.Run(async () =>
        {
            try { await _client.DisposeAsync().ConfigureAwait(false); }
            catch (Exception ex) { FileLog.Error(ex, "Disposing the live client failed"); }
        });
        FileLog.Info($"Stopped tracking '{ModelTitle}'");
    }

    /// <summary>Called by the client on a background thread; extraction happens on Revit's thread.</summary>
    private void BuildAndSendSnapshot(long ticket)
    {
        if (_stopped) return;
        _dispatcher.Run(app =>
        {
            if (_stopped || !_doc.IsValidObject) return;

            var sw = Stopwatch.StartNew();
            var elements = ElementExtractor.ExtractAll(_doc);
            // The snapshot supersedes everything buffered so far (deltas are paused while it's pending).
            _buffer.Clear();
            _tracker.ResetCache(elements);
            FileLog.Info($"Resync: extracted {elements.Count} elements in {sw.ElapsedMilliseconds} ms");

            _ = Task.Run(() => _client.SendSnapshotAsync(elements, ticket));
        });
    }

    /// <summary>SelectElements from the dashboard (spec 06 §6). Background thread → Revit thread.</summary>
    private void Select(long[] requested)
    {
        if (_stopped || requested.Length == 0) return;
        var wanted = requested.Distinct().Take(MaxSelect).ToArray();

        _dispatcher.Run(app =>
        {
            if (_stopped) return;
            var uidoc = app.ActiveUIDocument;
            if (uidoc is null || !uidoc.Document.Equals(_doc))
            {
                FileLog.Info("SelectElements ignored: the tracked document isn't active");
                return;
            }

            var ids = wanted
                .Select(v => new ElementId(v))
                .Where(id => _doc.GetElement(id) is not null)
                .ToList();
            if (ids.Count == 0)
            {
                FileLog.Info($"SelectElements: none of {wanted.Length} ids exist any more");
                return;
            }

            uidoc.Selection.SetElementIds(ids);
            uidoc.ShowElements(ids);
        });
    }

    /// <summary>ApplyHeatmap from the server (spec 06 §12). Background thread → Revit thread (ExternalEvent).</summary>
    private void ApplyHeatmap(HeatmapDto heatmap)
    {
        if (_stopped) return;
        _dispatcher.Run(app =>
        {
            if (_stopped || !_doc.IsValidObject) return;
            _heatmap.Apply(app, heatmap);
        });
    }

    /// <summary>HeatmapCleared from the server. Background thread → Revit thread.</summary>
    private void ClearHeatmap()
    {
        if (_stopped) return;
        _dispatcher.Run(_ =>
        {
            if (_doc.IsValidObject) _heatmap.Clear();
        });
    }

    private void OnRejected(string message)
    {
        _dispatcher.Run(_ =>
        {
            TaskDialog.Show("CostLive", $"The server refused this connector:\n\n{message}");
            App.Current?.EndSession(this);
        });
    }
}
