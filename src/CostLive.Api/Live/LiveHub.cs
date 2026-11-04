using CostLive.Api.Data;
using CostLive.Api.Pricing;
using CostLive.Contracts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace CostLive.Api.Live;

/// <summary>SignalR hub at /hubs/live (spec 04 §3). Method and event names come from <see cref="HubNames"/>.</summary>
public sealed class LiveHub(
    LivePipeline pipeline,
    ProjectStateStore store,
    ConnectionRegistry registry,
    IDbContextFactory<CostLiveDbContext> dbFactory,
    TimeProvider clock,
    ILogger<LiveHub> log) : Hub
{
    private const int MaxSelect = 5_000;

    [HubMethodName(HubNames.Hello)]
    public async Task<HelloResult> Hello(ConnectorHello hello)
    {
        if (!SchemaVersion.IsSupported(hello.SchemaVersion))
        {
            return new HelloResult(false, SchemaVersion.Current,
                $"Connector schema version {hello.SchemaVersion} is not supported (server accepts {SchemaVersion.MinSupported}–{SchemaVersion.Current}). Please update the CostLive connector.");
        }

        var state = await store.GetAsync(hello.ProjectId, Context.ConnectionAborted);
        if (state is null) return new HelloResult(false, SchemaVersion.Current, $"Project {hello.ProjectId} not found");

        var modelId = await UpsertModelAsync(hello);

        await state.Lock.WaitAsync(Context.ConnectionAborted);
        try { state.Sequences.TryAdd(modelId, 0); }
        finally { state.Lock.Release(); }

        registry.Register(Context.ConnectionId, new ConnectorSession(hello.ProjectId, modelId, hello.ModelKey, hello.ModelTitle, hello.RevitVersion));
        await Groups.AddToGroupAsync(Context.ConnectionId, Live.Groups.Connector(hello.ProjectId));
        await BroadcastStatusAsync(hello.ProjectId);

        log.LogInformation("Connector {Version} ({Revit}) connected to project {ProjectId}, model {Title}",
            hello.ConnectorVersion, hello.RevitVersion, hello.ProjectId, hello.ModelTitle);
        return new HelloResult(true, SchemaVersion.Current, null);
    }

    [HubMethodName(HubNames.PushSnapshot)]
    public async Task<PushAck> PushSnapshot(ModelSnapshot snapshot)
    {
        var session = RequireSession(snapshot.ProjectId, snapshot.ModelKey);
        var ack = await pipeline.ApplySnapshotAsync(session, snapshot, Context.ConnectionAborted);
        registry.Touch(session.ProjectId);
        return ack;
    }

    [HubMethodName(HubNames.PushDelta)]
    public async Task<PushAck> PushDelta(ModelDelta delta)
    {
        var session = RequireSession(delta.ProjectId, delta.ModelKey);
        var ack = await pipeline.ApplyDeltaAsync(session, delta, Context.ConnectionAborted);
        registry.Touch(session.ProjectId);
        if (ack.ResyncRequired)
        {
            log.LogWarning("Sequence gap from connector on project {ProjectId} (got {Sequence}); requesting resync", delta.ProjectId, delta.Sequence);
            await Clients.Caller.SendAsync(HubNames.ResyncRequested);
        }
        return ack;
    }

    [HubMethodName(HubNames.WatchProject)]
    public async Task<EstimateDto> WatchProject(Guid projectId)
    {
        var state = await store.GetAsync(projectId, Context.ConnectionAborted)
                    ?? throw new HubException($"Project {projectId} not found");
        await Groups.AddToGroupAsync(Context.ConnectionId, Live.Groups.Project(projectId));
        await Clients.Caller.SendAsync(HubNames.ConnectorStatusChanged, registry.StatusFor(projectId));
        return state.Estimate ?? EstimateDto.Empty(projectId, clock.GetUtcNow(), state.Pricer.Context.IsSampleData, state.Pricer.Context.Budget);
    }

    [HubMethodName(HubNames.UnwatchProject)]
    public Task UnwatchProject(Guid projectId) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, Live.Groups.Project(projectId));

    [HubMethodName(HubNames.RequestSelect)]
    public Task RequestSelect(Guid projectId, long[] elementIds)
    {
        if (elementIds.Length > MaxSelect) throw new HubException($"At most {MaxSelect} elements can be selected at once");
        return Clients.Group(Live.Groups.Connector(projectId)).SendAsync(HubNames.SelectElements, elementIds);
    }

    /// <summary>Spec 04 §3: build the heatmap from the current model and send it to the project's connectors.</summary>
    [HubMethodName(HubNames.RequestHeatmap)]
    public async Task<HeatmapDto> RequestHeatmap(Guid projectId, string metric)
    {
        if (!Engine.HeatmapBuilder.IsMetric(metric))
            throw new HubException($"Unknown heatmap metric \"{metric}\"; use \"{Engine.HeatmapBuilder.MetricCost}\" or \"{Engine.HeatmapBuilder.MetricCostPerSf}\"");
        if (await store.GetAsync(projectId, Context.ConnectionAborted) is null) throw new HubException($"Project {projectId} not found");

        var heatmap = await pipeline.HeatmapAsync(projectId, metric, Context.ConnectionAborted);
        await Clients.Group(Live.Groups.Connector(projectId)).SendAsync(HubNames.ApplyHeatmap, heatmap);
        return heatmap;
    }

    [HubMethodName(HubNames.ClearHeatmap)]
    public Task ClearHeatmap(Guid projectId) =>
        Clients.Group(Live.Groups.Connector(projectId)).SendAsync(HubNames.HeatmapCleared);

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var session = registry.Unregister(Context.ConnectionId);
        if (session is not null) await BroadcastStatusAsync(session.ProjectId);
        await base.OnDisconnectedAsync(exception);
    }

    private ConnectorSession RequireSession(Guid projectId, string modelKey)
    {
        var session = registry.Get(Context.ConnectionId) ?? throw new HubException("Hello required");
        if (session.ProjectId != projectId || session.ModelKey != modelKey)
            throw new HubException("ProjectId/ModelKey do not match this connection's Hello");
        return session;
    }

    private Task BroadcastStatusAsync(Guid projectId) =>
        Clients.Group(Live.Groups.Project(projectId)).SendAsync(HubNames.ConnectorStatusChanged, registry.StatusFor(projectId));

    private async Task<Guid> UpsertModelAsync(ConnectorHello hello)
    {
        await using var db = await dbFactory.CreateDbContextAsync(Context.ConnectionAborted);
        var model = await db.Models.SingleOrDefaultAsync(m => m.ProjectId == hello.ProjectId && m.ModelKey == hello.ModelKey, Context.ConnectionAborted);
        if (model is null)
        {
            model = new ModelEntity { Id = Guid.CreateVersion7(), ProjectId = hello.ProjectId, ModelKey = hello.ModelKey, Title = hello.ModelTitle };
            db.Models.Add(model);
        }
        model.Title = hello.ModelTitle;
        model.RevitVersion = hello.RevitVersion;
        model.ConnectorVersion = hello.ConnectorVersion;
        model.LastSeenAt = clock.GetUtcNow();
        await db.SaveChangesAsync(Context.ConnectionAborted);
        return model.Id;
    }
}
