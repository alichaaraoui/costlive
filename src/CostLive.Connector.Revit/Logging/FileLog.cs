using System.Globalization;
using System.IO;
using System.Text;

namespace CostLive.Connector.Revit.Logging;

/// <summary>
/// Append-only text log at <c>%AppData%\CostLive\logs\connector-yyyyMMdd.log</c> (spec 06 §2).
/// Thread-safe; never throws (logging must not take Revit down).
/// </summary>
public static class FileLog
{
    private static readonly object Gate = new();

    public static string Directory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CostLive", "logs");

    public static void Info(string message) => Write("INFO ", message);

    public static void Warn(string message) => Write("WARN ", message);

    public static void Error(Exception ex, string? context = null) =>
        Write("ERROR", context is null ? ex.ToString() : $"{context}: {ex}");

    public static void Error(string message) => Write("ERROR", message);

    private static void Write(string level, string message)
    {
        try
        {
            var now = DateTimeOffset.Now;
            var line = string.Create(CultureInfo.InvariantCulture,
                $"{now:yyyy-MM-dd HH:mm:ss.fff zzz} {level} [{Environment.CurrentManagedThreadId}] {message}{Environment.NewLine}");
            var path = Path.Combine(Directory, $"connector-{now.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}.log");
            lock (Gate)
            {
                System.IO.Directory.CreateDirectory(Directory);
                File.AppendAllText(path, line, Encoding.UTF8);
            }
        }
        catch
        {
            // Swallow: a failing log must never crash the host.
        }
    }
}
