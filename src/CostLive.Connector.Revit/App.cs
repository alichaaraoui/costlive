using System.Net.Http;
using System.Reflection;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;
using CostLive.Connector.Core;
using CostLive.Connector.Revit.Commands;
using CostLive.Connector.Revit.Config;
using CostLive.Connector.Revit.Live;
using CostLive.Connector.Revit.Logging;
using CostLive.Connector.Revit.UI;

namespace CostLive.Connector.Revit;

/// <summary>Add-in entry point: ribbon, docked pane, dispatcher and document events (spec 06 §3).</summary>
public sealed class App : IExternalApplication
{
    public const string ConnectorVersion = "0.1.0";
    public const string TabName = "CostLive";
    public const string PanelName = "Live Cost";

    public static readonly DockablePaneId PaneId = new(new Guid("6f1d2a4c-9b7e-4c55-8a2b-3c0d5e9f7a11"));

    /// <summary>The running add-in. Set in OnStartup; only used on Revit's thread.</summary>
    public static App? Current { get; private set; }

    public ConnectorConfig Config { get; private set; } = new();

    public RevitDispatcher Dispatcher { get; private set; } = null!;

    /// <summary>The single tracked document's session, or null. Read and written on Revit's thread only.</summary>
    public ConnectorSession? Session { get; private set; }

    public Result OnStartup(UIControlledApplication application)
    {
        try
        {
            Current = this;
            Config = ConnectorConfig.Load();
            FileLog.Info($"CostLive {ConnectorVersion} starting in Revit {application.ControlledApplication.VersionNumber}; server {Config.ServerUrl}, project {Config.ProjectId}");

            // ExternalEvent.Create needs a valid API context: OnStartup is one.
            Dispatcher = new RevitDispatcher();

            CreateRibbon(application);
            var pane = new CostPane(Config.PaneUrl);
            application.RegisterDockablePane(PaneId, "CostLive", pane);
            if (Config.CheckForUpdates) _ = CheckForUpdateAsync(pane, Config.ServerUrl);

            application.ControlledApplication.DocumentChanged += OnDocumentChanged;
            application.ControlledApplication.DocumentClosing += OnDocumentClosing;
            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            FileLog.Error(ex, "OnStartup failed");
            return Result.Failed;
        }
    }

    public Result OnShutdown(UIControlledApplication application)
    {
        try
        {
            application.ControlledApplication.DocumentChanged -= OnDocumentChanged;
            application.ControlledApplication.DocumentClosing -= OnDocumentClosing;
            Session?.Stop();
            Session = null;
            FileLog.Info("CostLive shut down");
        }
        catch (Exception ex)
        {
            FileLog.Error(ex, "OnShutdown failed");
        }
        return Result.Succeeded;
    }

    /// <summary>Starts tracking a document. Revit thread (ConnectCommand).</summary>
    public ConnectorSession BeginSession(UIApplication app, Autodesk.Revit.DB.Document doc)
    {
        EndSession(Session);
        Session = ConnectorSession.Start(app, doc, Config, Dispatcher);
        return Session;
    }

    /// <summary>Stops a session if it is the current one. Revit thread.</summary>
    public void EndSession(ConnectorSession? session)
    {
        if (session is null) return;
        session.Stop();
        if (ReferenceEquals(Session, session)) Session = null;
    }

    /// <summary>
    /// Spec 06 §13: one GET on a thread-pool thread (no Revit API), then the banner on the pane's WPF dispatcher.
    /// Never blocks startup and never throws into Revit.
    /// </summary>
    private static async Task CheckForUpdateAsync(CostPane pane, string serverUrl)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            var notice = await Task.Run(() => UpdateCheck.CheckAsync(http, serverUrl, ConnectorVersion, CancellationToken.None)).ConfigureAwait(false);
            if (notice is null) return;
            FileLog.Info($"Update check: {notice.Message}");
            await pane.Dispatcher.BeginInvoke(() => pane.ShowUpdateNotice(notice));
        }
        catch (Exception ex)
        {
            FileLog.Error(ex, "Update check failed");
        }
    }

    private static void CreateRibbon(UIControlledApplication application)
    {
        try { application.CreateRibbonTab(TabName); }
        catch (Autodesk.Revit.Exceptions.ArgumentException) { /* tab already exists */ }

        var panel = application.CreateRibbonPanel(TabName, PanelName);
        var assembly = Assembly.GetExecutingAssembly().Location;

        panel.AddItem(Button<ConnectCommand>("CostLiveConnect", "Connect", assembly,
            "Extract the active model and stream live cost changes to the CostLive server."));
        panel.AddItem(Button<DisconnectCommand>("CostLiveDisconnect", "Disconnect", assembly,
            "Stop streaming changes."));
        panel.AddItem(Button<ShowPanelCommand>("CostLiveShowPanel", "Show Panel", assembly,
            "Show the docked CostLive dashboard."));
        panel.AddItem(Button<ResyncCommand>("CostLiveResync", "Resync", assembly,
            "Send a full snapshot of the tracked model again."));
    }

    private static PushButtonData Button<TCommand>(string name, string text, string assembly, string tooltip)
        where TCommand : IExternalCommand =>
        new(name, text, assembly, typeof(TCommand).FullName) { ToolTip = tooltip };

    private void OnDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        try
        {
            Session?.OnDocumentChanged(e);
        }
        catch (Exception ex)
        {
            FileLog.Error(ex, "DocumentChanged handler failed");
        }
    }

    private void OnDocumentClosing(object? sender, DocumentClosingEventArgs e)
    {
        try
        {
            if (Session is { } session && session.Tracks(e.Document))
            {
                FileLog.Info($"Tracked document '{session.ModelTitle}' is closing; disconnecting");
                EndSession(session);
            }
        }
        catch (Exception ex)
        {
            FileLog.Error(ex, "DocumentClosing handler failed");
        }
    }
}
