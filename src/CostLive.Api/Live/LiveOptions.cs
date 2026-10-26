namespace CostLive.Api.Live;

public sealed class LiveOptions
{
    public const string Section = "Live";

    /// <summary>Minimum gap between EstimateUpdated broadcasts per project. 0 sends every update immediately.</summary>
    public int BroadcastIntervalMs { get; set; } = 250;

    /// <summary>Minimum gap between estimate_snapshots rows per project (snapshot pushes always write one).</summary>
    public int SnapshotIntervalSeconds { get; set; } = 10;
}

public static class Groups
{
    public static string Project(Guid projectId) => $"project:{projectId}";
    public static string Connector(Guid projectId) => $"connector:{projectId}";
}
