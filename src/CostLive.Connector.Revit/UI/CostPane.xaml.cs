using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Navigation;
using System.Windows.Documents;
using System.Windows.Media;
using Autodesk.Revit.UI;
using CostLive.Connector.Core;
using CostLive.Connector.Revit.Logging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace CostLive.Connector.Revit.UI;

/// <summary>
/// Docked pane hosting the embedded dashboard in WebView2 (spec 06 §7). Pure WPF: no Revit API calls
/// besides <see cref="SetupDockablePane"/>, which Revit invokes itself.
/// </summary>
public partial class CostPane : System.Windows.Controls.UserControl, IDockablePaneProvider
{
    public static readonly string UserDataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CostLive", "WebView2");

    private readonly string _url;
    private WebView2? _webView;
    private bool _initStarted;

    public CostPane(string url)
    {
        _url = url;
        InitializeComponent();
        Loaded += OnLoaded;
    }

    public void SetupDockablePane(DockablePaneProviderData data)
    {
        data.FrameworkElement = this;
        data.InitialState = new DockablePaneState { DockPosition = DockPosition.Right };
    }

    /// <summary>Reloads the dashboard (e.g. after the dev server was started later).</summary>
    public void Reload()
    {
        try
        {
            if (_webView?.CoreWebView2 is { } core) core.Navigate(_url);
        }
        catch (Exception ex)
        {
            FileLog.Error(ex, "Reloading the pane failed");
        }
    }

    /// <summary>Shows the update banner (spec 06 §13). Call on the pane's WPF dispatcher; pure WPF, no Revit API.</summary>
    public void ShowUpdateNotice(UpdateNotice notice)
    {
        UpdateText.Inlines.Clear();
        UpdateText.Inlines.Add(new Run(notice.Message + " "));
        if (Uri.TryCreate(notice.DownloadUrl, UriKind.Absolute, out var download) && download.Scheme == Uri.UriSchemeHttps)
        {
            var link = new Hyperlink(new Run("Download")) { NavigateUri = download };
            link.RequestNavigate += OnRequestNavigate;
            UpdateText.Inlines.Add(link);
        }
        if (notice.Urgency == UpdateUrgency.Required) UpdateBanner.Background = new SolidColorBrush(Color.FromRgb(0xFD, 0xE8, 0xE8));
        UpdateBanner.Visibility = Visibility.Visible;
    }

    private void OnDismissUpdate(object sender, RoutedEventArgs e) => UpdateBanner.Visibility = Visibility.Collapsed;

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        // async void is the WPF event pattern; everything is caught so nothing escapes into Revit.
        if (_initStarted) return;
        _initStarted = true;
        try
        {
            if (!IsRuntimeInstalled())
            {
                ShowFallback();
                return;
            }

            Directory.CreateDirectory(UserDataFolder);
            var env = await CoreWebView2Environment.CreateAsync(null, UserDataFolder);
            _webView = new WebView2();
            Host.Content = _webView;
            await _webView.EnsureCoreWebView2Async(env);
            _webView.CoreWebView2.NavigationCompleted += (_, args) =>
            {
                if (!args.IsSuccess) FileLog.Warn($"Pane navigation to {_url} failed: {args.WebErrorStatus}");
            };
            // Links with target=_blank ("Open full dashboard") go to the system browser, not a WebView popup.
            _webView.CoreWebView2.NewWindowRequested += (_, args) =>
            {
                args.Handled = true;
                try { Process.Start(new ProcessStartInfo(args.Uri) { UseShellExecute = true }); }
                catch (Exception ex) { FileLog.Error(ex, $"Opening {args.Uri} in the browser failed"); }
            };
            _webView.CoreWebView2.Navigate(_url);
            FileLog.Info($"Pane navigating to {_url}");
        }
        catch (WebView2RuntimeNotFoundException)
        {
            ShowFallback();
        }
        catch (Exception ex)
        {
            FileLog.Error(ex, "Initialising WebView2 failed");
            ShowFallback($"The CostLive panel could not start its browser view ({ex.Message}). Open the dashboard in your browser: {_url}");
        }
    }

    private static bool IsRuntimeInstalled()
    {
        try
        {
            return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString());
        }
        catch (WebView2RuntimeNotFoundException)
        {
            return false;
        }
    }

    private void ShowFallback(string? message = null)
    {
        FileLog.Warn("WebView2 runtime unavailable; showing the fallback message");
        if (message is not null)
        {
            FallbackText.Inlines.Clear();
            FallbackText.Inlines.Add(message);
        }
        Host.Content = null;
        Fallback.Visibility = Visibility.Visible;
    }

    private void OnRequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            FileLog.Error(ex, $"Opening {e.Uri} failed");
        }
        e.Handled = true;
    }
}
