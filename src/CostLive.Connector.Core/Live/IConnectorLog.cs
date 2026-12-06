namespace CostLive.Connector.Core.Live;

/// <summary>
/// Log sink for the shared live session. Each host writes to its own file (Revit: <c>FileLog</c>).
/// Implementations must be thread-safe and must never throw.
/// </summary>
public interface IConnectorLog
{
    void Info(string message);

    void Warn(string message);

    void Error(string message);

    void Error(Exception ex, string? context = null);
}

/// <summary>Discards everything (tests, or a host without a log).</summary>
public sealed class NullConnectorLog : IConnectorLog
{
    public static NullConnectorLog Instance { get; } = new();

    public void Info(string message) { }

    public void Warn(string message) { }

    public void Error(string message) { }

    public void Error(Exception ex, string? context = null) { }
}
