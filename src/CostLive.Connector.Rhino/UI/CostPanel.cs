using System.Runtime.InteropServices;
using CostLive.Connector.Rhino.Live;
using Eto.Drawing;
using Eto.Forms;
using Rhino;

namespace CostLive.Connector.Rhino.UI;

/// <summary>
/// The CostLive panel (spec 11 §2): a status line with Connect / Disconnect / Resync, and the compact dashboard in an
/// <see cref="WebView"/> (WebView2 on Windows, WKWebView on macOS). Eto only, so the same code runs on both.
/// </summary>
[Guid("034f65d3-4279-403c-b064-dd3edb051163")]
public sealed class CostPanel : Panel
{
    private readonly Label _status = new() { Wrap = WrapMode.Word };
    private readonly Button _connect = new() { Text = "Connect" };
    private readonly Button _resync = new() { Text = "Resync" };
    private readonly WebView _web = new();
    private readonly UITimer _timer = new() { Interval = 1 };

    public static Guid PanelId => typeof(CostPanel).GUID;

    public CostPanel()
    {
        _connect.Click += (_, _) =>
        {
            if (Connection.IsConnected) Connection.Disconnect("disconnected from the panel");
            else if (RhinoDoc.ActiveDoc is { } doc) Connection.Connect(doc);
        };
        _resync.Click += (_, _) => Connection.Resync();

        Content = new TableLayout
        {
            Padding = new Padding(8),
            Spacing = new Size(6, 6),
            Rows =
            {
                new TableRow(_status),
                new TableRow(new StackLayout
                {
                    Orientation = Orientation.Horizontal, Spacing = 6, Items = { _connect, _resync },
                }),
                new TableRow(_web) { ScaleHeight = true },
            },
        };

        Connection.Changed += Refresh;
        // The hub connects in the background after Connect; keep the status line current (Live, Reconnecting…).
        _timer.Elapsed += (_, _) => _status.Text = Connection.Status();
        _timer.Start();
        Refresh();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Connection.Changed -= Refresh;
            _timer.Stop();
            _timer.Dispose();
        }
        base.Dispose(disposing);
    }

    private void Refresh()
    {
        _status.Text = Connection.Status();
        _connect.Text = Connection.IsConnected ? "Disconnect" : "Connect";
        _resync.Enabled = Connection.IsConnected;
        var url = Connection.Config.PaneUrl;
        if (_web.Url?.ToString() != url) _web.Url = new Uri(url);
    }
}
