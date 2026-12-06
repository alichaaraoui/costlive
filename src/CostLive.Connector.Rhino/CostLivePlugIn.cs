using System.Runtime.InteropServices;
using CostLive.Connector.Rhino.Live;
using CostLive.Connector.Rhino.UI;
using Rhino.PlugIns;

[assembly: Guid("cf99a4bf-52cb-485e-ac9f-8fb61f4c8bd9")]
[assembly: PlugInDescription(DescriptionType.Organization, "CostLive")]
[assembly: PlugInDescription(DescriptionType.WebSite, "https://github.com/alichaaraoui/costlive")]

namespace CostLive.Connector.Rhino;

/// <summary>
/// The CostLive plug-in (spec 11 §2): registers the panel and ends the live session when Rhino closes.
/// Commands: CostLiveConnect, CostLiveDisconnect, CostLiveResync, CostLivePanel, CostLiveClassify.
/// </summary>
public sealed class CostLivePlugIn : PlugIn
{
    public CostLivePlugIn() => Instance = this;

    public static CostLivePlugIn? Instance { get; private set; }

    /// <summary>Loaded at startup so the panel is listed and a document can connect from the panel.</summary>
    public override PlugInLoadTime LoadTime => PlugInLoadTime.AtStartup;

    protected override LoadReturnCode OnLoad(ref string errorMessage)
    {
        // The Icon overload, as McNeel's Eto panel sample does; the assembly-resource overload registered nothing on
        // Rhino 8 for Mac (the panel never appeared under Window › Panels).
        using var stream = typeof(CostLivePlugIn).Assembly.GetManifestResourceStream("CostLive.Connector.Rhino.Resources.CostLive.ico");
        var icon = stream is null ? System.Drawing.SystemIcons.Application : new System.Drawing.Icon(stream);
        global::Rhino.UI.Panels.RegisterPanel(this, typeof(CostPanel), "CostLive", icon, global::Rhino.UI.PanelType.System);
        Connection.Log.Info($"CostLive {Connection.ConnectorVersion} loaded in {Connection.HostVersion}");
        return LoadReturnCode.Success;
    }

    protected override void OnShutdown()
    {
        Connection.Disconnect("Rhino is closing");
        base.OnShutdown();
    }
}
