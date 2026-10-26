using System.Text.Json;
using CostLive.Api.Data;
using CostLive.Contracts;

namespace CostLive.Api.Features;

internal static class Audit
{
    /// <summary>Adds an audit_log row to the context; saved with the caller's SaveChanges (spec 03 audit_log).</summary>
    public static void Record(CostLiveDbContext db, Guid organizationId, DateTimeOffset at,
        string entity, string entityId, string action, object? before, object? after)
    {
        db.AuditLog.Add(new AuditLogEntry
        {
            OrganizationId = organizationId,
            UserId = null, // no auth in the prototype
            At = at,
            Entity = entity,
            EntityId = entityId,
            Action = action,
            Before = before is null ? null : JsonSerializer.Serialize(before, ContractJson.Options),
            After = after is null ? null : JsonSerializer.Serialize(after, ContractJson.Options),
        });
    }
}
