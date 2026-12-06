using System.Diagnostics;
using CostLive.Connector.Core.Live;
using CostLive.Connector.Core.Rhino;
using CostLive.Connector.Rhino.Config;
using CostLive.Connector.Rhino.Extraction;
using CostLive.Connector.Rhino.Logging;
using CostLive.Connector.Rhino.Tracking;
using CostLive.Contracts;
using Rhino;

namespace CostLive.Connector.Rhino.Live;

/// <summary>
/// The one tracked document (spec 11 §7): Connect builds the tracker, extracts a snapshot and starts Core's
/// <see cref="LiveSession"/>; Disconnect (also on close / new document) stops it. Rhino thread.
/// </summary>
public static class Connection
{
    public const string ModelKeyString = "costlive.modelKey";

    private static Tracked? _current;

    private sealed record Tracked(RhinoDoc Doc, ChangeTracker Tracker, RhinoLiveHost Host, LiveSession Session, ConnectorConfig Config);

    public static RhinoLog Log { get; } = new();

    public static string ConnectorVersion { get; } =
        typeof(Connection).Assembly.GetName().Version?.ToString(3) ?? "0.1.0";

    /// <summary>"rhino-8.22": goes in <see cref="ConnectorHello.RevitVersion"/> (spec 11 §3).</summary>
    public static string HostVersion => $"rhino-{RhinoApp.ExeVersion}.{RhinoApp.ExeServiceRelease}";

    /// <summary>Raised on the Rhino thread when the connection starts or stops (the panel listens).</summary>
    public static event Action? Changed;

    public static bool IsConnected => _current is not null;

    public static RhinoDoc? TrackedDocument => _current?.Doc;

    /// <summary>The settings in use, or freshly loaded ones when not connected.</summary>
    public static ConnectorConfig Config => _current?.Config ?? ConnectorConfig.Load(Log.Warn);

    /// <summary>Starts tracking <paramref name="doc"/>. Returns false (and says why) when it can't.</summary>
    public static bool Connect(RhinoDoc doc)
    {
        if (_current is { } existing)
        {
            if (existing.Doc.RuntimeSerialNumber == doc.RuntimeSerialNumber)
            {
                Log.Say("already connected to this document. Use CostLiveResync to send everything again.");
                return true;
            }
            Disconnect("connecting another document");
        }

        var config = ConnectorConfig.Load(Log.Warn);
        if (config.DeviceToken is null)
            Log.Warn($"No device token in {ConnectorConfig.FilePath}; a server outside development will refuse the connection.");

        var modelKey = doc.Strings.GetValue(ModelKeyString);
        if (!Guid.TryParse(modelKey, out _))
        {
            modelKey = Guid.NewGuid().ToString("D");
            doc.Strings.SetString(ModelKeyString, modelKey);
            Log.Say("gave this file a CostLive model key (the document is marked modified once; save it to keep the same model).");
        }

        var classifier = new Classifier(config.ResolvePreset(Log.Warn), config.IncludeHiddenLayers);
        var options = new LiveSessionOptions(config.HubUrl, config.ProjectId, modelKey, ModelTitle(doc), ConnectorVersion,
            ConnectorHosts.Rhino, HostVersion, config.DeviceToken);

        LiveSession? session = null;
        ChangeTracker? tracker = null;
        RhinoLiveHost? host = null;
        try
        {
            var extractor = new ObjectExtractor(doc, classifier);
            // The session owns the buffer the tracker writes to, so create the session first with a host that
            // forwards to the tracker built right after.
            session = new LiveSession(options, new LateHost(() => host!), Log);
            tracker = new ChangeTracker(doc, extractor, session.Buffer);
            host = new RhinoLiveHost(tracker, message =>
            {
                Log.Error($"the server refused this connection: {message}");
                Disconnect("refused by the server");
            });

            var sw = Stopwatch.StartNew();
            var snapshot = host.ExtractSnapshot() ?? [];
            Log.Say($"connected '{options.ModelTitle}' to project {config.ProjectId} at {config.ServerUrl}: " +
                    $"{snapshot.Count} elements extracted in {sw.ElapsedMilliseconds} ms (layer table '{classifier.Preset.Name}', " +
                    $"units {doc.ModelUnitSystem}).");
            tracker.Recorded += count => Log.Info($"Recorded changes for {count} object(s)");
            tracker.Attach();
            session.Start(snapshot);
            _current = new Tracked(doc, tracker, host, session, config);
            RhinoDoc.CloseDocument += OnCloseDocument;
            Changed?.Invoke();
            return true;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "connect failed");
            tracker?.Dispose();
            session?.Stop();
            return false;
        }
    }

    /// <summary>Stops tracking (Disconnect command, close, new document, Rhino closing). Safe to call twice.</summary>
    public static void Disconnect(string reason)
    {
        if (_current is not { } tracked) return;
        _current = null;
        RhinoDoc.CloseDocument -= OnCloseDocument;
        tracked.Tracker.Dispose();
        tracked.Host.Shutdown();
        tracked.Session.Stop();
        Log.Say($"disconnected ({reason}).");
        Changed?.Invoke();
    }

    /// <summary>Sends a fresh snapshot that replaces everything on the server.</summary>
    public static void Resync()
    {
        if (_current is not { } tracked)
        {
            Log.Say("not connected. Run CostLiveConnect first.");
            return;
        }
        tracked.Session.RequestResync();
        Log.Say("resync requested.");
    }

    /// <summary>One line for the panel and the command line.</summary>
    public static string Status()
    {
        if (_current is not { } t) return "Not connected";
        var state = t.Session.Client.IsReady ? "Live" : t.Session.Client.State.ToString();
        return $"{state} · {t.Session.Options.ModelTitle} → {t.Config.ServerUrl}";
    }

    private static void OnCloseDocument(object? sender, DocumentEventArgs e)
    {
        if (_current is { } t && e.Document?.RuntimeSerialNumber == t.Doc.RuntimeSerialNumber)
            Disconnect("the document closed");
    }

    private static string ModelTitle(RhinoDoc doc) => string.IsNullOrWhiteSpace(doc.Name) ? "Untitled.3dm" : doc.Name;

    /// <summary>Forwards to the host once it exists (the session needs a host before the tracker can be built).</summary>
    private sealed class LateHost(Func<RhinoLiveHost> host) : ILiveHost
    {
        public void Post(Action action) => RhinoApp.InvokeOnUiThread(action);
        public IReadOnlyList<ElementDto>? ExtractSnapshot() => host().ExtractSnapshot();
        public void Select(IReadOnlyList<long> elementIds) => host().Select(elementIds);
        public void ApplyHeatmap(HeatmapDto heatmap) => host().ApplyHeatmap(heatmap);
        public void ClearHeatmap() => host().ClearHeatmap();
        public void OnRejected(string message) => host().OnRejected(message);
    }
}
