using System.Collections.Concurrent;
using CostLive.Api.Pricing;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace CostLive.Api.Platform;

/// <summary>
/// Which API instance may hold a project's live state (architecture "Scaling out", spec 08 §7).
/// <see cref="ProjectStateStore"/> is an in-memory cache with write-through; two instances mutating the same project would
/// each keep a diverging copy. With Redis configured, the instance that first writes to a project takes a lease on it;
/// other instances refuse writes for that project and serve its reads fresh from Postgres.
/// </summary>
public interface IProjectOwnership
{
    /// <summary>Identifies this API process in leases and logs.</summary>
    string InstanceId { get; }

    /// <summary>True when this instance owns (or has just taken) the project. Writes call this.</summary>
    Task<bool> TryAcquireAsync(Guid projectId, CancellationToken ct = default);

    /// <summary>True when this instance currently owns the project. Reads call this; it never takes a lease.</summary>
    bool IsOwnedHere(Guid projectId);

    /// <summary>The instance id holding the lease, or null when nobody does.</summary>
    Task<string?> OwnerOfAsync(Guid projectId);

    /// <summary>Gives up every lease this instance holds (graceful shutdown).</summary>
    Task ReleaseAllAsync();
}

/// <summary>Default: one API instance owns everything. Dev and the single-replica pilot run this.</summary>
public sealed class SingleInstanceOwnership : IProjectOwnership
{
    public string InstanceId { get; } = $"{Environment.MachineName}:{Environment.ProcessId}";
    public Task<bool> TryAcquireAsync(Guid projectId, CancellationToken ct = default) => Task.FromResult(true);
    public bool IsOwnedHere(Guid projectId) => true;
    public Task<string?> OwnerOfAsync(Guid projectId) => Task.FromResult<string?>(InstanceId);
    public Task ReleaseAllAsync() => Task.CompletedTask;
}

/// <summary>
/// Redis lease per project: key <c>{prefix}:owner:{projectId}</c> = instance id, <c>SET NX PX</c> to take, renewed by
/// <see cref="ProjectLeaseRenewer"/>, deleted only by its holder. Taking a lease always evicts this instance's cached state
/// first, because another instance may have written to the project since this one last held it.
/// </summary>
public sealed class RedisProjectOwnership(
    IConnectionMultiplexer redis,
    ProjectStateStore store,
    IOptions<RedisOptions> options,
    TimeProvider clock,
    ILogger<RedisProjectOwnership> log) : IProjectOwnership
{
    // KEYS[1] lease key, ARGV[1] instance id, ARGV[2] ttl ms. Extend only if still ours.
    private const string RenewScript = "if redis.call('get', KEYS[1]) == ARGV[1] then return redis.call('pexpire', KEYS[1], ARGV[2]) else return 0 end";
    private const string ReleaseScript = "if redis.call('get', KEYS[1]) == ARGV[1] then return redis.call('del', KEYS[1]) else return 0 end";

    private readonly ConcurrentDictionary<Guid, Held> _held = new();
    private readonly SemaphoreSlim _acquire = new(1, 1);
    private readonly RedisOptions _options = options.Value;

    public string InstanceId { get; } = $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}";

    private TimeSpan LeaseTtl => TimeSpan.FromSeconds(Math.Max(3, _options.OwnerLeaseSeconds));
    private IDatabase Db => redis.GetDatabase();
    private RedisKey Key(Guid projectId) => $"{_options.KeyPrefix}:owner:{projectId}";

    public bool IsOwnedHere(Guid projectId) => _held.ContainsKey(projectId);

    public async Task<bool> TryAcquireAsync(Guid projectId, CancellationToken ct = default)
    {
        if (_held.TryGetValue(projectId, out var held))
        {
            held.LastUsed = clock.GetUtcNow();
            return true;
        }

        await _acquire.WaitAsync(ct);
        try
        {
            if (_held.ContainsKey(projectId)) return true;

            var key = Key(projectId);
            var taken = await Db.StringSetAsync(key, InstanceId, LeaseTtl, When.NotExists);
            if (!taken)
            {
                // Still ours from before (e.g. idle-released locally but the key not yet expired)? Re-adopt it.
                var current = await Db.StringGetAsync(key);
                if (current != InstanceId) return false;
                await Db.ScriptEvaluateAsync(RenewScript, [key], [InstanceId, (long)LeaseTtl.TotalMilliseconds]);
            }

            store.Evict(projectId);
            _held[projectId] = new Held { LastUsed = clock.GetUtcNow() };
            log.LogInformation("Instance {InstanceId} now owns project {ProjectId}", InstanceId, projectId);
            return true;
        }
        finally
        {
            _acquire.Release();
        }
    }

    public async Task<string?> OwnerOfAsync(Guid projectId)
    {
        var value = await Db.StringGetAsync(Key(projectId));
        return value.HasValue ? value.ToString() : null;
    }

    /// <summary>Extends held leases; drops (and evicts) projects whose lease was lost or that went idle.</summary>
    public async Task RenewAsync()
    {
        var idle = TimeSpan.FromSeconds(Math.Max(1, _options.OwnerIdleSeconds));
        var now = clock.GetUtcNow();
        foreach (var (projectId, held) in _held.ToArray())
        {
            try
            {
                if (now - held.LastUsed >= idle)
                {
                    await ReleaseAsync(projectId, "idle");
                    continue;
                }

                var renewed = (long)await Db.ScriptEvaluateAsync(RenewScript, [Key(projectId)], [InstanceId, (long)LeaseTtl.TotalMilliseconds]);
                if (renewed == 0)
                {
                    _held.TryRemove(projectId, out _);
                    store.Evict(projectId);
                    log.LogWarning("Instance {InstanceId} lost the lease on project {ProjectId}", InstanceId, projectId);
                }
            }
            catch (Exception ex)
            {
                // Redis unreachable: keep serving; the lease expires on its own if this lasts longer than its TTL,
                // and the next successful renewal notices the loss.
                log.LogWarning(ex, "Renewing the lease on project {ProjectId} failed", projectId);
            }
        }
    }

    public async Task ReleaseAllAsync()
    {
        foreach (var projectId in _held.Keys.ToArray())
        {
            try { await ReleaseAsync(projectId, "shutdown"); }
            catch (Exception ex) { log.LogWarning(ex, "Releasing the lease on project {ProjectId} failed", projectId); }
        }
    }

    private async Task ReleaseAsync(Guid projectId, string reason)
    {
        _held.TryRemove(projectId, out _);
        store.Evict(projectId);
        await Db.ScriptEvaluateAsync(ReleaseScript, [Key(projectId)], [InstanceId]);
        log.LogInformation("Instance {InstanceId} released project {ProjectId} ({Reason})", InstanceId, projectId, reason);
    }

    private sealed class Held
    {
        public DateTimeOffset LastUsed;
    }
}

/// <summary>Renews this instance's project leases every third of their TTL.</summary>
public sealed class ProjectLeaseRenewer(RedisProjectOwnership ownership, IOptions<RedisOptions> options) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var period = TimeSpan.FromSeconds(Math.Max(1, options.Value.OwnerLeaseSeconds) / 3.0);
        using var timer = new PeriodicTimer(period);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken)) await ownership.RenewAsync();
        }
        catch (OperationCanceledException) { }
    }
}
