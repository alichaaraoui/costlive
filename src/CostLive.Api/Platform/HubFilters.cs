using System.Diagnostics;
using CostLive.Api.Pricing;
using CostLive.Contracts;
using Microsoft.AspNetCore.SignalR;

namespace CostLive.Api.Platform;

/// <summary>Counts deltas/snapshots and times them (metrics in <see cref="CostLiveMetrics"/>).</summary>
public sealed class TelemetryHubFilter(CostLiveMetrics metrics) : IHubFilter
{
    public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext context, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        var method = context.HubMethodName;
        if (method is not (HubNames.PushDelta or HubNames.PushSnapshot)) return await next(context);

        var started = Stopwatch.GetTimestamp();
        var outcome = "error";
        try
        {
            var result = await next(context);
            outcome = result is PushAck { ResyncRequired: true } ? "resync" : "applied";
            return result;
        }
        finally
        {
            var ms = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            if (method == HubNames.PushDelta) metrics.DeltaApplied(outcome, ms);
            else metrics.SnapshotApplied(outcome, ms);
        }
    }
}

/// <summary>
/// Project affinity for hub calls when Redis is on (spec 08 §7): connector methods take the project's lease or fail;
/// dashboard reads on a non-owner reload the project from Postgres so they never see a stale cache.
/// Forward-only methods (select, clear heatmap, unwatch) work on any instance through the backplane.
/// </summary>
public sealed class OwnershipHubFilter(IProjectOwnership ownership, ProjectStateStore store, ILogger<OwnershipHubFilter> log) : IHubFilter
{
    public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext context, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        switch (context.HubMethodName)
        {
            case HubNames.Hello or HubNames.PushSnapshot or HubNames.PushDelta:
                if (WriteTarget(context.HubMethodArguments) is { } projectId
                    && !await ownership.TryAcquireAsync(projectId, context.Context.ConnectionAborted))
                {
                    var owner = await ownership.OwnerOfAsync(projectId);
                    log.LogWarning("Refused {Method} for project {ProjectId}: owned by instance {Owner}", context.HubMethodName, projectId, owner);
                    throw new HubException(OwnedElsewhereMessage(projectId));
                }
                break;

            case HubNames.WatchProject or HubNames.RequestHeatmap:
                if (context.HubMethodArguments is [Guid readId, ..] && !ownership.IsOwnedHere(readId)) store.Evict(readId);
                break;
        }
        return await next(context);
    }

    public static string OwnedElsewhereMessage(Guid projectId) =>
        $"Project {projectId} is live on another CostLive server instance right now. Reconnect in a few seconds.";

    private static Guid? WriteTarget(IReadOnlyList<object?> args) => args switch
    {
        [ConnectorHello h] => h.ProjectId,
        [ModelSnapshot s] => s.ProjectId,
        [ModelDelta d] => d.ProjectId,
        _ => null,
    };
}
