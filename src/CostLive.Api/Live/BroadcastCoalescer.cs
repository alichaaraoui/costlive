using System.Collections.Concurrent;
using CostLive.Api.Platform;
using CostLive.Contracts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace CostLive.Api.Live;

/// <summary>
/// Sends EstimateUpdated at most once per interval per project; the latest estimate in a window wins,
/// and the first one after a quiet period goes out immediately (spec 04 §4).
/// </summary>
public sealed class BroadcastCoalescer(
    IHubContext<LiveHub> hub,
    IOptions<LiveOptions> options,
    TimeProvider clock,
    CostLiveMetrics metrics,
    ILogger<BroadcastCoalescer> log)
{
    private readonly ConcurrentDictionary<Guid, Slot> _slots = new();
    private readonly long _intervalMs = Math.Max(0, options.Value.BroadcastIntervalMs);

    public void Publish(EstimateDto estimate)
    {
        if (_intervalMs == 0)
        {
            _ = SendAsync(estimate);
            return;
        }

        var slot = _slots.GetOrAdd(estimate.ProjectId, _ => new Slot());
        EstimateDto? sendNow = null;
        long delayMs = 0;

        lock (slot)
        {
            var now = Environment.TickCount64;
            if (slot.Pending is null && !slot.TimerScheduled && now - slot.LastSentAt >= _intervalMs)
            {
                slot.LastSentAt = now;
                sendNow = estimate;
            }
            else
            {
                if (slot.Pending is null || estimate.Revision > slot.Pending.Revision) slot.Pending = estimate;
                if (!slot.TimerScheduled)
                {
                    slot.TimerScheduled = true;
                    delayMs = Math.Max(1, _intervalMs - (now - slot.LastSentAt));
                }
                else return;
            }
        }

        if (sendNow is not null) _ = SendAsync(sendNow);
        else _ = FlushAfterAsync(slot, delayMs);
    }

    /// <summary>
    /// Sends every estimate still waiting for its window, now (graceful shutdown, spec 08 §9). Returns how many were sent.
    /// The pending timers still fire later but find nothing to send.
    /// </summary>
    public async Task<int> FlushAllAsync()
    {
        var due = new List<EstimateDto>();
        foreach (var slot in _slots.Values)
        {
            lock (slot)
            {
                if (slot.Pending is null) continue;
                due.Add(slot.Pending);
                slot.Pending = null;
                slot.LastSentAt = Environment.TickCount64;
            }
        }
        await Task.WhenAll(due.Select(SendAsync));
        return due.Count;
    }

    /// <summary>Not coalesced: a budget alert goes to dashboards and connectors immediately (spec 04 §3).</summary>
    public void PublishBudgetAlert(BudgetAlertDto alert) => _ = SendAlertAsync(alert);

    private async Task SendAlertAsync(BudgetAlertDto alert)
    {
        try
        {
            await hub.Clients.Groups(Groups.Project(alert.ProjectId), Groups.Connector(alert.ProjectId))
                .SendAsync(HubNames.BudgetAlert, alert);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Budget alert failed for project {ProjectId}", alert.ProjectId);
        }
    }

    private async Task FlushAfterAsync(Slot slot, long delayMs)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(delayMs));
        EstimateDto? pending;
        lock (slot)
        {
            pending = slot.Pending;
            slot.Pending = null;
            slot.TimerScheduled = false;
            slot.LastSentAt = Environment.TickCount64;
        }
        if (pending is not null) await SendAsync(pending);
    }

    private async Task SendAsync(EstimateDto estimate)
    {
        try
        {
            metrics.BroadcastLag((clock.GetUtcNow() - estimate.ComputedAt).TotalMilliseconds);
            await hub.Clients.Group(Groups.Project(estimate.ProjectId)).SendAsync(HubNames.EstimateUpdated, estimate);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Broadcast failed for project {ProjectId}", estimate.ProjectId);
        }
    }

    private sealed class Slot
    {
        public long LastSentAt = long.MinValue / 2;
        public EstimateDto? Pending;
        public bool TimerScheduled;
    }
}
