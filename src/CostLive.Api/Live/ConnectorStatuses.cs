using CostLive.Api.Data;
using CostLive.Contracts;
using Microsoft.EntityFrameworkCore;

namespace CostLive.Api.Live;

/// <summary>Connector status that survives an API restart: memory first, then the last model stored for the project.</summary>
public static class ConnectorStatuses
{
    /// <summary>Status for one project.</summary>
    public static async Task<ConnectorStatus> ForProjectAsync(CostLiveDbContext db, ConnectionRegistry registry, Guid projectId, CancellationToken ct)
    {
        var last = await db.Models.AsNoTracking()
            .Where(m => m.ProjectId == projectId)
            .OrderByDescending(m => m.LastSeenAt)
            .FirstOrDefaultAsync(ct);
        return registry.StatusFor(projectId, last);
    }

    /// <summary>Status for many projects with one query.</summary>
    public static async Task<Dictionary<Guid, ConnectorStatus>> ForProjectsAsync(
        CostLiveDbContext db, ConnectionRegistry registry, IReadOnlyCollection<Guid> projectIds, CancellationToken ct)
    {
        var models = await db.Models.AsNoTracking()
            .Where(m => projectIds.Contains(m.ProjectId))
            .ToListAsync(ct);
        var lastByProject = models
            .GroupBy(m => m.ProjectId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(m => m.LastSeenAt).First());
        return projectIds.ToDictionary(id => id, id => registry.StatusFor(id, lastByProject.GetValueOrDefault(id)));
    }
}
