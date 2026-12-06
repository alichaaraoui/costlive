using CostLive.Contracts;

namespace CostLive.Connector.Core.Live;

/// <summary>
/// Everything a <see cref="LiveSession"/> needs to say Hello (spec 01 §4, §9). <paramref name="Host"/> is a
/// <see cref="ConnectorHosts"/> value; <paramref name="HostVersion"/> goes in <see cref="ConnectorHello.RevitVersion"/>
/// (Revit: "2025"; Rhino: "rhino-8.x").
/// </summary>
public sealed record LiveSessionOptions(
    string HubUrl,
    Guid ProjectId,
    string ModelKey,
    string ModelTitle,
    string ConnectorVersion,
    string Host,
    string HostVersion,
    string? DeviceToken = null)
{
    /// <summary>The Hello message for these options at the current schema version.</summary>
    public ConnectorHello ToHello() =>
        new(ProjectId, ModelKey, ModelTitle, SchemaVersion.Current, ConnectorVersion, HostVersion, Host);
}
