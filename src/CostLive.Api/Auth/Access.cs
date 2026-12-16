using CostLive.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace CostLive.Api.Auth;

/// <summary>What an endpoint or hub method needs on a project (spec 04 §6.3).</summary>
public enum ProjectAccess
{
    /// <summary>Members: viewer and up.</summary>
    Read,
    /// <summary>Members viewer+, or the project's share link (estimate, comments, proposals).</summary>
    Shared,
    /// <summary>Members: architect and up.</summary>
    Write,
    /// <summary>Members viewer+, or a share link that may comment.</summary>
    Comment,
    /// <summary>Members architect+, or a share link that may propose rates.</summary>
    Propose,
    /// <summary>Connectors: a device token of the organization (scoped to the project if set) or an architect+ member.</summary>
    Connect,
    /// <summary>Members: owner only (delete the project).</summary>
    Own,
}

public enum AccessOutcome
{
    Allowed,
    /// <summary>Unknown project or another organization's: answer as if it doesn't exist.</summary>
    NotFound,
    /// <summary>The caller's organization, but not enough role.</summary>
    Forbidden,
}

/// <summary>Startup check: a project route without <c>ForProject(...)</c> is a tenancy hole, so refuse to start.</summary>
public static class ProjectRouteGuard
{
    public static IReadOnlyList<string> Unguarded(IEndpointRouteBuilder app) =>
        app.DataSources.SelectMany(d => d.Endpoints).OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/projects/{id", StringComparison.OrdinalIgnoreCase) == true)
            .Where(e => e.Metadata.GetMetadata<ProjectAccessMetadata>() is null)
            .Select(e => e.DisplayName ?? e.RoutePattern.RawText!)
            .ToList();

    public static void Verify(IEndpointRouteBuilder app)
    {
        var missing = Unguarded(app);
        if (missing.Count > 0)
            throw new InvalidOperationException($"Project endpoints without ForProject(...): {string.Join(", ", missing)}");
    }
}

/// <summary>Marks an endpoint as project-scoped; the startup check and tests use it to prove every project route is guarded.</summary>
public sealed record ProjectAccessMetadata(ProjectAccess Access);

/// <summary>
/// The one authorization helper (spec 04 §6.3). Endpoints stay terse: <c>.RequireMember(OrgRole.Architect)</c> or
/// <c>.ForProject(ProjectAccess.Write)</c>; the hub filter calls <see cref="CheckProjectAsync"/>.
/// </summary>
public static class Access
{
    public static string Policy(OrgRole role) => $"member:{OrgRoles.Name(role)}";
    public const string SharePolicy = "share";

    public static void AddPolicies(AuthorizationOptions o)
    {
        foreach (var role in Enum.GetValues<OrgRole>())
            o.AddPolicy(Policy(role), p => p.RequireAuthenticatedUser().RequireAssertion(ctx => CallerOf(ctx)?.IsAtLeast(role) == true));
        o.AddPolicy(SharePolicy, p => p.RequireAuthenticatedUser().RequireAssertion(ctx => CallerOf(ctx)?.Kind == CallerKind.Share));
        // Every endpoint without its own policy needs a resolved caller (spec 04 §6).
        o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
    }

    private static Caller? CallerOf(AuthorizationHandlerContext ctx) => ctx.Resource is HttpContext http ? Caller.Get(http) : null;

    /// <summary>Member of the caller's organization with at least <paramref name="role"/>.</summary>
    public static TBuilder RequireMember<TBuilder>(this TBuilder builder, OrgRole role) where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(Policy(role));

    /// <summary>
    /// Route value <c>id</c> is a project of the caller's organization (share link: its project) and the caller may do
    /// <paramref name="access"/> on it. Otherwise 404 (other tenant / unknown) or 403 (too low a role).
    /// </summary>
    public static TBuilder ForProject<TBuilder>(this TBuilder builder, ProjectAccess access) where TBuilder : IEndpointConventionBuilder
    {
        builder.WithMetadata(new ProjectAccessMetadata(access));
        builder.RequireAuthorization();
        return builder.AddEndpointFilter(async (ctx, next) =>
        {
            var http = ctx.HttpContext;
            var caller = Caller.Get(http);
            if (caller is null) return Results.Unauthorized();
            if (!Guid.TryParse(http.Request.RouteValues["id"]?.ToString(), out var projectId)) return Results.NotFound();
            var db = http.RequestServices.GetRequiredService<CostLiveDbContext>();
            return await CheckProjectAsync(db, caller, projectId, access, http.RequestAborted) switch
            {
                AccessOutcome.Allowed => await next(ctx),
                AccessOutcome.Forbidden => Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Not allowed",
                    detail: "Your role on this project doesn't allow this."),
                _ => Results.NotFound(),
            };
        });
    }

    /// <summary>Shared by REST and the hub. The project lookup is filtered by organization in SQL and again by RLS.</summary>
    public static async Task<AccessOutcome> CheckProjectAsync(CostLiveDbContext db, Caller caller, Guid projectId, ProjectAccess access, CancellationToken ct)
    {
        if (caller.OrganizationId is not { } org) return AccessOutcome.NotFound;
        if (caller.ProjectScope is { } scope && scope != projectId) return AccessOutcome.NotFound;
        if (!await db.Projects.AnyAsync(p => p.Id == projectId && p.OrganizationId == org, ct)) return AccessOutcome.NotFound;
        return Allows(caller, access) ? AccessOutcome.Allowed : AccessOutcome.Forbidden;
    }

    public static bool Allows(Caller caller, ProjectAccess access) => caller.Kind switch
    {
        CallerKind.User => access switch
        {
            ProjectAccess.Read or ProjectAccess.Shared or ProjectAccess.Comment => caller.IsAtLeast(OrgRole.Viewer),
            ProjectAccess.Write or ProjectAccess.Propose or ProjectAccess.Connect => caller.IsAtLeast(OrgRole.Architect),
            ProjectAccess.Own => caller.IsAtLeast(OrgRole.Owner),
            _ => false,
        },
        CallerKind.Share => access switch
        {
            ProjectAccess.Shared => true,
            ProjectAccess.Comment => caller.CanComment,
            ProjectAccess.Propose => caller.CanProposeRates,
            _ => false,
        },
        CallerKind.Device => access == ProjectAccess.Connect,
        _ => false,
    };
}
