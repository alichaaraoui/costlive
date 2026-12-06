using System.Text.Json;
using CostLive.Api.Data;
using CostLive.Api.Pricing;
using CostLive.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using Npgsql;

namespace CostLive.Api.Live;

/// <summary>Applies snapshots, deltas and pricing changes to a project (spec 04 §4).</summary>
public sealed class LivePipeline(
    ProjectStateStore store,
    IDbContextFactory<CostLiveDbContext> dbFactory,
    BroadcastCoalescer broadcaster,
    TimeProvider clock,
    IOptions<LiveOptions> options,
    ILogger<LivePipeline> log)
{
    public async Task<PushAck> ApplySnapshotAsync(ConnectorSession session, ModelSnapshot snapshot, CancellationToken ct)
    {
        var state = await RequireStateAsync(session.ProjectId, ct);
        await state.Lock.WaitAsync(ct);
        EstimateDto estimate;
        var previous = state.Estimate;
        try
        {
            var at = clock.GetUtcNow();
            state.ClearModel(session.ModelId);
            foreach (var e in snapshot.Elements) state.Upsert(session.ModelId, e);

            estimate = await CommitAsync(state, new Change(
                    session.ModelId, snapshot.Sequence, ChangeKinds.Snapshot,
                    $"Model loaded: {snapshot.Elements.Count:N0} elements", snapshot.Elements.Count, 0, ForceSnapshot: true, at),
                (conn, tx) => ElementWriter.ReplaceModelAsync(conn, tx, session.ProjectId, session.ModelId, snapshot.Elements, at, ct),
                ct);
            state.Sequences[session.ModelId] = snapshot.Sequence;
        }
        finally
        {
            state.Lock.Release();
        }

        Broadcast(previous, estimate);
        return new PushAck(estimate.Revision);
    }

    public async Task<PushAck> ApplyDeltaAsync(ConnectorSession session, ModelDelta delta, CancellationToken ct)
    {
        var state = await RequireStateAsync(session.ProjectId, ct);
        await state.Lock.WaitAsync(ct);
        EstimateDto estimate;
        var previous = state.Estimate;
        try
        {
            var last = state.Sequences.GetValueOrDefault(session.ModelId);
            if (delta.Sequence <= last) return new PushAck(state.Revision);                       // duplicate
            if (delta.Sequence > last + 1) return new PushAck(state.Revision, ResyncRequired: true); // gap

            var at = clock.GetUtcNow();
            foreach (var key in delta.Removed) state.Remove(session.ModelId, key);
            foreach (var e in delta.Upserts) state.Upsert(session.ModelId, e);

            var description = string.IsNullOrWhiteSpace(delta.Description)
                ? $"+{delta.Upserts.Count} added/changed, −{delta.Removed.Count} removed"
                : delta.Description;

            estimate = await CommitAsync(state, new Change(
                    session.ModelId, delta.Sequence, ChangeKinds.Delta, description, delta.Upserts.Count, delta.Removed.Count, ForceSnapshot: false, at),
                (conn, tx) => ElementWriter.ApplyDeltaAsync(conn, tx, session.ProjectId, session.ModelId, delta.Upserts, delta.Removed, at, ct),
                ct);
            state.Sequences[session.ModelId] = delta.Sequence;
        }
        finally
        {
            state.Lock.Release();
        }

        Broadcast(previous, estimate);
        return new PushAck(estimate.Revision);
    }

    /// <summary>Re-price everything after a rule, markup or project-setting change.</summary>
    public async Task<EstimateDto> ApplyPricingChangeAsync(Guid projectId, string description, CancellationToken ct)
    {
        var state = await RequireStateAsync(projectId, ct);
        await state.Lock.WaitAsync(ct);
        EstimateDto estimate;
        var previous = state.Estimate;
        try
        {
            state.Reprice(await store.LoadPricerAsync(projectId, ct));
            estimate = await CommitAsync(state,
                new Change(null, null, ChangeKinds.Pricing, description, 0, 0, ForceSnapshot: false, clock.GetUtcNow()),
                writeElements: null, ct);
        }
        finally
        {
            state.Lock.Release();
        }

        Broadcast(previous, estimate);
        return estimate;
    }

    public async Task<EstimateDto?> CurrentEstimateAsync(Guid projectId, CancellationToken ct) =>
        (await store.GetAsync(projectId, ct))?.Estimate;

    /// <summary>Spec 04 §3: element cost heatmap of the current model, for <c>RequestHeatmap</c>.</summary>
    public async Task<HeatmapDto> HeatmapAsync(Guid projectId, string metric, CancellationToken ct)
    {
        var state = await RequireStateAsync(projectId, ct);
        await state.Lock.WaitAsync(ct);
        try { return state.Heatmap(metric); }
        finally { state.Lock.Release(); }
    }

    /// <summary>Spec 04 §3: the current model priced as other structural systems (spec 02 §18).</summary>
    public async Task<SystemComparisonDto?> SystemsAsync(Guid projectId, CancellationToken ct)
    {
        var state = await store.GetAsync(projectId, ct);
        if (state is null) return null;
        await state.Lock.WaitAsync(ct);
        try { return state.Systems(); }
        finally { state.Lock.Release(); }
    }

    /// <summary>EstimateUpdated (coalesced), plus BudgetAlert right away when the budget status changed (spec 04 §4 step 6).</summary>
    private void Broadcast(EstimateDto? previous, EstimateDto estimate)
    {
        broadcaster.Publish(estimate);
        if (BudgetAlerts.For(previous, estimate) is { } alert) broadcaster.PublishBudgetAlert(alert);
    }

    private async Task<ProjectState> RequireStateAsync(Guid projectId, CancellationToken ct) =>
        await store.GetAsync(projectId, ct) ?? throw new KeyNotFoundException($"Project {projectId} not found");

    private sealed record Change(
        Guid? ModelId, long? Sequence, string Kind, string Description,
        int UpsertCount, int RemovedCount, bool ForceSnapshot, DateTimeOffset At);

    /// <summary>
    /// Aggregates, then writes elements + change event + revision (+ snapshot) in one transaction.
    /// Memory has already been mutated; if the write fails the cached state is evicted and reloaded from the database.
    /// </summary>
    private async Task<EstimateDto> CommitAsync(
        ProjectState state, Change change,
        Func<NpgsqlConnection, NpgsqlTransaction, Task>? writeElements, CancellationToken ct)
    {
        var previousTotal = state.Estimate?.TotalCost ?? 0m;
        var revision = state.Revision + 1;
        var core = state.Aggregate();
        var deltaCost = core.TotalCost - previousTotal;
        var estimate = core.ToDto(state.ProjectId, revision, change.At, new ChangeSummary(change.Description, deltaCost, change.At));

        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var conn = (NpgsqlConnection)db.Database.GetDbConnection();

            if (writeElements is not null) await writeElements(conn, (NpgsqlTransaction)tx.GetDbTransaction());

            if (change.ModelId is { } modelId)
            {
                await db.Models.Where(m => m.Id == modelId).ExecuteUpdateAsync(s => s
                    .SetProperty(m => m.LastSequence, change.Sequence ?? 0)
                    .SetProperty(m => m.LastSeenAt, change.At), ct);
            }

            await db.Projects.Where(p => p.Id == state.ProjectId).ExecuteUpdateAsync(s => s
                .SetProperty(p => p.CurrentRevision, revision)
                .SetProperty(p => p.UpdatedAt, change.At), ct);

            db.ChangeEvents.Add(new ChangeEvent
            {
                ProjectId = state.ProjectId,
                ModelId = change.ModelId,
                Revision = revision,
                Sequence = change.Sequence,
                Kind = change.Kind,
                Description = change.Description,
                UpsertCount = change.UpsertCount,
                RemovedCount = change.RemovedCount,
                DeltaCost = deltaCost,
                TotalAfter = core.TotalCost,
                At = change.At,
            });

            var snapshotDue = change.ForceSnapshot
                || state.LastSnapshotWrittenAt is null
                || change.At - state.LastSnapshotWrittenAt >= TimeSpan.FromSeconds(options.Value.SnapshotIntervalSeconds);
            if (snapshotDue)
            {
                db.EstimateSnapshots.Add(new EstimateSnapshot
                {
                    ProjectId = state.ProjectId,
                    Revision = revision,
                    ComputedAt = change.At,
                    DirectCost = core.DirectCost,
                    TotalCost = core.TotalCost,
                    GfaSf = core.GrossFloorAreaSf,
                    CostPerSf = core.CostPerSf,
                    Payload = JsonSerializer.Serialize(estimate, ContractJson.Options),
                });
            }

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            if (snapshotDue) state.LastSnapshotWrittenAt = change.At;
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Persisting {Kind} for project {ProjectId} failed; evicting cached state", change.Kind, state.ProjectId);
            store.Evict(state.ProjectId);
            throw;
        }

        state.Revision = revision;
        state.Estimate = estimate;
        return estimate;
    }
}
