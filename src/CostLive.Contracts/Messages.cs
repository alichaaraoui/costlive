namespace CostLive.Contracts;

public sealed record ConnectorHello(
    Guid ProjectId,
    string ModelKey,
    string ModelTitle,
    int SchemaVersion,
    string ConnectorVersion,
    string RevitVersion);

public sealed record HelloResult(bool Accepted, int ServerSchemaVersion, string? Message);

public sealed record ModelSnapshot(
    Guid ProjectId,
    string ModelKey,
    long Sequence,
    IReadOnlyList<ElementDto> Elements);

public sealed record ModelDelta(
    Guid ProjectId,
    string ModelKey,
    long Sequence,
    IReadOnlyList<ElementDto> Upserts,
    IReadOnlyList<string> Removed,
    string? Description,
    DateTimeOffset At);

public sealed record PushAck(long Revision, bool ResyncRequired = false);

public sealed record ConnectorStatus(
    Guid ProjectId,
    bool Connected,
    string? ModelTitle,
    string? RevitVersion,
    DateTimeOffset? LastSeenAt);

/// <summary>SignalR hub method and event names. The names are part of the contract.</summary>
public static class HubNames
{
    public const string Path = "/hubs/live";

    // client → server
    public const string Hello = "Hello";
    public const string PushSnapshot = "PushSnapshot";
    public const string PushDelta = "PushDelta";
    public const string WatchProject = "WatchProject";
    public const string UnwatchProject = "UnwatchProject";
    public const string RequestSelect = "RequestSelect";
    public const string RequestHeatmap = "RequestHeatmap";
    public const string ClearHeatmap = "ClearHeatmap";

    // server → client
    public const string EstimateUpdated = "EstimateUpdated";
    public const string ConnectorStatusChanged = "ConnectorStatus";
    public const string SelectElements = "SelectElements";
    public const string ResyncRequested = "ResyncRequested";
    public const string BudgetAlert = "BudgetAlert";
    public const string ApplyHeatmap = "ApplyHeatmap";
    public const string HeatmapCleared = "HeatmapCleared";

    // server → dashboards, M11 sharing (spec 01 §8)
    public const string CommentAdded = "CommentAdded";
    public const string RateProposalUpdated = "RateProposalUpdated";
}
