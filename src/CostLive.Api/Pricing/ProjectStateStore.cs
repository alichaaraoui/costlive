using System.Collections.Concurrent;
using CostLive.Api.Data;
using CostLive.Contracts;
using CostLive.Engine;
using Microsoft.EntityFrameworkCore;

namespace CostLive.Api.Pricing;

/// <summary>Singleton cache of <see cref="ProjectState"/>, loaded from Postgres on first use (spec 04 §4 step 1).</summary>
public sealed class ProjectStateStore(IDbContextFactory<CostLiveDbContext> dbFactory, TimeProvider clock)
{
    private readonly ConcurrentDictionary<Guid, Lazy<Task<ProjectState?>>> _states = new();

    /// <summary>Returns null when the project doesn't exist.</summary>
    public async Task<ProjectState?> GetAsync(Guid projectId, CancellationToken ct = default)
    {
        var lazy = _states.GetOrAdd(projectId, id => new Lazy<Task<ProjectState?>>(() => LoadAsync(id, CancellationToken.None)));
        try
        {
            var state = await lazy.Value.WaitAsync(ct);
            if (state is null) _states.TryRemove(projectId, out _);
            return state;
        }
        catch
        {
            _states.TryRemove(projectId, out _);
            throw;
        }
    }

    /// <summary>Drop cached state so the next access reloads from the database (used after a failed write).</summary>
    public void Evict(Guid projectId) => _states.TryRemove(projectId, out _);

    public async Task<ElementPricer> LoadPricerAsync(Guid projectId, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var project = await db.Projects.AsNoTracking().SingleAsync(p => p.Id == projectId, ct);
        return new ElementPricer(await PricingContextLoader.LoadAsync(db, project, ct));
    }

    private async Task<ProjectState?> LoadAsync(Guid projectId, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Id == projectId, ct);
        if (project is null) return null;

        var pricer = new ElementPricer(await PricingContextLoader.LoadAsync(db, project, ct));
        var state = new ProjectState(project.Id, project.OrganizationId, pricer, project.CurrentRevision);

        foreach (var m in await db.Models.AsNoTracking().Where(m => m.ProjectId == projectId).ToListAsync(ct))
            state.Sequences[m.Id] = m.LastSequence;

        await foreach (var e in db.Elements.AsNoTracking().Where(e => e.ProjectId == projectId).AsAsyncEnumerable().WithCancellation(ct))
            state.Upsert(e.ModelId, ElementMapping.ToDto(e));

        var lastChange = await db.ChangeEvents.AsNoTracking()
            .Where(c => c.ProjectId == projectId)
            .OrderByDescending(c => c.Id)
            .Select(c => new ChangeSummary(c.Description, c.DeltaCost, c.At))
            .FirstOrDefaultAsync(ct);

        state.Estimate = state.Revision == 0 && state.ElementCount == 0
            ? EstimateDto.Empty(projectId, clock.GetUtcNow(), pricer.Context.IsSampleData, project.Budget)
                with { LibraryName = pricer.Context.LibraryName, CostIndexDate = pricer.Context.CostIndexDate }
            : state.Aggregate().ToDto(projectId, state.Revision, clock.GetUtcNow(), lastChange);

        return state;
    }
}
