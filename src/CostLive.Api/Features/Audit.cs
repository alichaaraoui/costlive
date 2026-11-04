using System.Text.Json;
using CostLive.Api.Auth;
using CostLive.Api.Data;
using CostLive.Contracts;

namespace CostLive.Api.Features;

internal static class Audit
{
    /// <summary>
    /// Adds an audit_log row to the context; saved with the caller's SaveChanges (spec 03 audit_log).
    /// The user is the request's (M11, <see cref="TenantContext.UserId"/>) unless given.
    /// </summary>
    public static void Record(CostLiveDbContext db, Guid organizationId, DateTimeOffset at,
        string entity, string entityId, string action, object? before, object? after, Guid? userId = null)
    {
        db.AuditLog.Add(new AuditLogEntry
        {
            OrganizationId = organizationId,
            UserId = userId ?? TenantContext.UserId,
            At = at,
            Entity = entity,
            EntityId = entityId,
            Action = action,
            Before = before is null ? null : JsonSerializer.Serialize(before, ContractJson.Options),
            After = after is null ? null : JsonSerializer.Serialize(after, ContractJson.Options),
        });
    }
}
