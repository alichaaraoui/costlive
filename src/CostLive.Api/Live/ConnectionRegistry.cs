using System.Collections.Concurrent;
using CostLive.Contracts;

namespace CostLive.Api.Live;

public sealed record ConnectorSession(
    Guid ProjectId,
    Guid ModelId,
    string ModelKey,
    string ModelTitle,
    string RevitVersion,
    string Host = ConnectorHosts.Revit);

/// <summary>Tracks which hub connections are connectors (after an accepted Hello) and the per-project connector status.</summary>
public sealed class ConnectionRegistry(TimeProvider clock)
{
    private readonly ConcurrentDictionary<string, ConnectorSession> _connectors = new();
    private readonly ConcurrentDictionary<Guid, ConnectorStatus> _lastStatus = new();

    public void Register(string connectionId, ConnectorSession session)
    {
        _connectors[connectionId] = session;
        _lastStatus[session.ProjectId] = new ConnectorStatus(session.ProjectId, true, session.ModelTitle, session.RevitVersion, clock.GetUtcNow(), session.Host);
    }

    /// <summary>Connector connections on this instance (metric <c>costlive.connectors.connected</c>).</summary>
    public int ConnectorCount => _connectors.Count;

    public ConnectorSession? Get(string connectionId) => _connectors.GetValueOrDefault(connectionId);

    public void Touch(Guid projectId)
    {
        if (_lastStatus.TryGetValue(projectId, out var s))
            _lastStatus[projectId] = s with { LastSeenAt = clock.GetUtcNow() };
    }

    /// <summary>Removes a connection; returns its session if it was a connector.</summary>
    public ConnectorSession? Unregister(string connectionId)
    {
        if (!_connectors.TryRemove(connectionId, out var session)) return null;
        var stillConnected = _connectors.Values.Any(c => c.ProjectId == session.ProjectId);
        if (!stillConnected && _lastStatus.TryGetValue(session.ProjectId, out var s))
            _lastStatus[session.ProjectId] = s with { Connected = false };
        return session;
    }

    /// <summary>Drops the remembered status of a deleted project.</summary>
    public void Forget(Guid projectId) => _lastStatus.TryRemove(projectId, out _);

    /// <summary>
    /// Connector status from this instance's memory. After an API restart the memory is empty, so pass the
    /// project's most recently seen model as <paramref name="lastModel"/>: its stored host, title and version are
    /// reported as disconnected instead of an unknown (and therefore "Revit") connector.
    /// </summary>
    public ConnectorStatus StatusFor(Guid projectId, Data.ModelEntity? lastModel = null) =>
        _lastStatus.GetValueOrDefault(projectId)
        ?? (lastModel is null
            ? new ConnectorStatus(projectId, false, null, null, null)
            : new ConnectorStatus(projectId, false, lastModel.Title, lastModel.RevitVersion, lastModel.LastSeenAt, lastModel.Host));
}
