using CostLive.Connector.Core.Live;

namespace CostLive.Connector.Revit.Logging;

/// <summary>Routes the shared live session's log (Core) to <see cref="FileLog"/>.</summary>
public sealed class FileConnectorLog : IConnectorLog
{
    public static FileConnectorLog Instance { get; } = new();

    public void Info(string message) => FileLog.Info(message);

    public void Warn(string message) => FileLog.Warn(message);

    public void Error(string message) => FileLog.Error(message);

    public void Error(Exception ex, string? context = null) => FileLog.Error(ex, context);
}
