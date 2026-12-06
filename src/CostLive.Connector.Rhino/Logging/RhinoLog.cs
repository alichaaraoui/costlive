using CostLive.Connector.Core.Live;
using CostLive.Connector.Rhino.Config;
using Rhino;

namespace CostLive.Connector.Rhino.Logging;

/// <summary>
/// Log for the plug-in and Core's live session: every line to <c>connector-rhino.log</c> next to the config,
/// warnings and errors also to Rhino's command line. Any thread.
/// </summary>
public sealed class RhinoLog : IConnectorLog
{
    private static readonly object Lock = new();
    private static readonly string FilePath = Path.Combine(ConnectorConfig.Folder, "connector-rhino.log");

    public void Info(string message) => Write("INFO", message, toCommandLine: false);

    public void Warn(string message) => Write("WARN", message, toCommandLine: true);

    public void Error(string message) => Write("ERROR", message, toCommandLine: true);

    public void Error(Exception ex, string? context = null) =>
        Write("ERROR", context is null ? ex.ToString() : $"{context}: {ex}", toCommandLine: true, shortText: context ?? ex.Message);

    /// <summary>A line for the user on the command line (and in the log).</summary>
    public void Say(string message) => Write("INFO", message, toCommandLine: true);

    private static void Write(string level, string message, bool toCommandLine, string? shortText = null)
    {
        try
        {
            lock (Lock)
            {
                Directory.CreateDirectory(ConnectorConfig.Folder);
                File.AppendAllText(FilePath, $"{DateTimeOffset.Now:O} {level} {message}{Environment.NewLine}");
            }
        }
        catch (IOException)
        {
            // Logging must never break the plug-in.
        }

        if (toCommandLine)
            RhinoApp.InvokeOnUiThread(new Action(() => RhinoApp.WriteLine($"CostLive: {shortText ?? message}")));
    }
}
