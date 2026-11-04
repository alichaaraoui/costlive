using CostLive.Api.Auth;
using CostLive.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CostLive.Api.Features;

/// <summary>Connector device tokens (spec 04 §6.5): created in the dashboard, shown once, pasted into the connector.</summary>
public static class DeviceEndpoints
{
    public static void MapDeviceEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/org/devices").RequireMember(OrgRole.Architect);

        g.MapGet("", async (Caller caller, CostLiveDbContext db, CancellationToken ct) =>
            Results.Ok(await ListAsync(db, caller.Org, null, ct)));

        g.MapPost("", async (CreateDeviceToken req, Caller caller, CostLiveDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var name = (req.Name ?? "").Trim();
            if (name.Length is 0 or > 80) return AccountEndpoints.Invalid("name", "Name the device (at most 80 characters), e.g. \"Ali's workstation\"");
            if (req.ProjectId is { } pid && !await db.Projects.AnyAsync(p => p.Id == pid && p.OrganizationId == caller.Org, ct))
                return AccountEndpoints.Invalid("projectId", "Unknown project");

            var (token, hash, prefix) = OpaqueTokens.Create(OpaqueTokens.DevicePrefix);
            var now = clock.GetUtcNow();
            var device = new DeviceToken
            {
                Id = Guid.CreateVersion7(), OrganizationId = caller.Org, ProjectId = req.ProjectId, Name = name,
                TokenHash = hash, Prefix = prefix, CreatedAt = now, CreatedBy = caller.UserId,
            };
            db.DeviceTokens.Add(device);
            Audit.Record(db, caller.Org, now, "device_token", device.Id.ToString(), "create", null, new { name, device.ProjectId, prefix });
            await db.SaveChangesAsync(ct);
            var dto = (await ListAsync(db, caller.Org, device.Id, ct)).Single();
            return Results.Created($"/api/org/devices/{device.Id}", new DeviceTokenCreated(dto, token));
        });

        g.MapDelete("/{deviceId:guid}", async (Guid deviceId, Caller caller, CostLiveDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var device = await db.DeviceTokens.SingleOrDefaultAsync(d => d.Id == deviceId && d.OrganizationId == caller.Org, ct);
            if (device is null) return Results.NotFound();
            if (device.RevokedAt is null)
            {
                device.RevokedAt = clock.GetUtcNow();
                Audit.Record(db, caller.Org, device.RevokedAt.Value, "device_token", deviceId.ToString(), "delete", new { device.Name, device.Prefix }, null);
                await db.SaveChangesAsync(ct);
            }
            return Results.NoContent();
        });
    }

    private static async Task<List<DeviceTokenDto>> ListAsync(CostLiveDbContext db, Guid org, Guid? only, CancellationToken ct)
    {
        var query = db.DeviceTokens.AsNoTracking().Where(d => d.OrganizationId == org);
        if (only is { } id) query = query.Where(d => d.Id == id);
        return await query
            .OrderByDescending(d => d.CreatedAt)
            .Select(d => new DeviceTokenDto(
                d.Id, d.Name, d.ProjectId,
                db.Projects.Where(p => p.Id == d.ProjectId).Select(p => p.Name).FirstOrDefault(),
                d.Prefix, d.CreatedAt,
                db.Users.Where(u => u.Id == d.CreatedBy).Select(u => u.DisplayName).FirstOrDefault(),
                d.LastUsedAt, d.RevokedAt))
            .ToListAsync(ct);
    }
}
