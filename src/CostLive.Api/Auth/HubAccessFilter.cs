using CostLive.Api.Data;
using CostLive.Contracts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace CostLive.Api.Auth;

/// <summary>
/// Authorization for every hub method (spec 04 §6.3). The caller is resolved once per connection; each invocation
/// runs inside the caller's tenant and is checked against the project it names before any lease or state is touched.
/// </summary>
public sealed class HubAccessFilter(CallerResolver resolver, IDbContextFactory<CostLiveDbContext> dbFactory, SystemDb system,
    ILogger<HubAccessFilter> log) : IHubFilter
{
    private static readonly object CallerKey = new();

    public static Caller? CallerOf(HubCallerContext context) => context.Items.TryGetValue(CallerKey, out var c) ? c as Caller : null;

    public async Task OnConnectedAsync(HubLifetimeContext context, Func<HubLifetimeContext, Task> next)
    {
        string? org = null;
        try { org = context.Context.GetHttpContext()?.Request.Headers[CallerResolver.OrgHeader].ToString(); }
        catch (ObjectDisposedException) { }

        var caller = await resolver.ResolveAsync(context.Context.User ?? new(), org, context.Context.ConnectionAborted);
        if (caller is null)
        {
            context.Context.Abort();
            return;
        }
        context.Context.Items[CallerKey] = caller;
        using (TenantContext.Enter(caller.OrganizationId, caller.UserId)) await next(context);
    }

    public async Task OnDisconnectedAsync(HubLifetimeContext context, Exception? exception, Func<HubLifetimeContext, Exception?, Task> next)
    {
        var caller = CallerOf(context.Context);
        using (TenantContext.Enter(caller?.OrganizationId, caller?.UserId)) await next(context, exception);
    }

    public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext context, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        var caller = CallerOf(context.Context) ?? throw new HubException("Not signed in");
        using var _ = TenantContext.Enter(caller.OrganizationId, caller.UserId);
        var ct = context.Context.ConnectionAborted;
        var method = context.HubMethodName;

        switch (method)
        {
            case HubNames.Hello:
                if (context.HubMethodArguments is not [ConnectorHello hello]) break;
                if (await HelloRefusalAsync(caller, hello.ProjectId, ct) is { } refusal)
                {
                    log.LogWarning("Refused Hello from {Kind} {Name} for project {ProjectId}: {Reason}", caller.Kind, caller.DisplayName, hello.ProjectId, refusal);
                    return new HelloResult(false, SchemaVersion.Current, refusal);
                }
                break;

            case HubNames.PushSnapshot or HubNames.PushDelta:
                // The project was checked at Hello; pushes must match that Hello (LiveHub.RequireSession).
                if (!Access.Allows(caller, ProjectAccess.Connect)) throw new HubException("Not allowed");
                break;

            case HubNames.WatchProject or HubNames.UnwatchProject:
                await RequireAsync(caller, context.HubMethodArguments, ProjectAccess.Shared, ct);
                break;

            case HubNames.RequestSelect or HubNames.RequestHeatmap or HubNames.ClearHeatmap:
                await RequireAsync(caller, context.HubMethodArguments, ProjectAccess.Write, ct);
                break;

            default:
                throw new HubException("Not allowed");
        }
        return await next(context);
    }

    private async Task RequireAsync(Caller caller, IReadOnlyList<object?> args, ProjectAccess access, CancellationToken ct)
    {
        if (args is not [Guid projectId, ..]) throw new HubException("Not allowed");
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        switch (await Access.CheckProjectAsync(db, caller, projectId, access, ct))
        {
            case AccessOutcome.NotFound: throw new HubException($"Project {projectId} not found");
            case AccessOutcome.Forbidden: throw new HubException("Not allowed");
        }
    }

    /// <summary>Null when the caller may connect a model to the project; otherwise the reason shown in the connector.</summary>
    private async Task<string?> HelloRefusalAsync(Caller caller, Guid projectId, CancellationToken ct)
    {
        if (caller.Kind == CallerKind.Device)
        {
            // Revocation takes effect at the next Hello even on a connection that authenticated before it.
            await using var sys = system.Create();
            var revoked = await sys.DeviceTokens.AsNoTracking().Where(d => d.Id == caller.DeviceId).Select(d => d.RevokedAt).SingleOrDefaultAsync(ct);
            if (revoked is not null) return "This device token was revoked. Create a new one in CostLive → Settings → Devices.";
        }
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await Access.CheckProjectAsync(db, caller, projectId, ProjectAccess.Connect, ct) switch
        {
            AccessOutcome.Allowed => null,
            AccessOutcome.Forbidden => "Your role can't connect models to this project.",
            _ => $"Project {projectId} not found for this device token.",
        };
    }
}
