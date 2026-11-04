using System.Security.Claims;
using CostLive.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CostLive.Api.Auth;

/// <summary>Organization roles, ordered: a higher role can do everything a lower one can (spec 04 §6.3).</summary>
public enum OrgRole
{
    Viewer = 1,
    Architect = 2,
    Owner = 3,
}

public enum CallerKind
{
    User,
    Device,
    Share,
}

public static class OrgRoles
{
    public static string Name(OrgRole role) => role.ToString().ToLowerInvariant();

    public static OrgRole? Parse(string? name) => name?.Trim().ToLowerInvariant() switch
    {
        "owner" => OrgRole.Owner,
        "architect" => OrgRole.Architect,
        "viewer" => OrgRole.Viewer,
        _ => null,
    };
}

/// <summary>Who is calling, resolved once per request (and once per hub connection) from the credential + database.</summary>
public sealed record Caller(
    CallerKind Kind,
    Guid? OrganizationId,
    OrgRole? Role,
    Guid? UserId,
    string DisplayName,
    string? Email,
    Guid? ProjectScope = null,
    Guid? DeviceId = null,
    Guid? ShareLinkId = null,
    bool CanComment = false,
    bool CanProposeRates = false)
{
    private static readonly object ItemKey = new();

    public bool IsAtLeast(OrgRole role) => Kind == CallerKind.User && OrganizationId is not null && Role >= role;

    /// <summary>The organization; only call where authorization already guaranteed one.</summary>
    public Guid Org => OrganizationId ?? throw new InvalidOperationException("Caller has no organization");

    public static Caller? Get(HttpContext ctx) => ctx.Items.TryGetValue(ItemKey, out var c) ? c as Caller : null;

    public static void Set(HttpContext ctx, Caller caller) => ctx.Items[ItemKey] = caller;

    /// <summary>Minimal API binding: endpoints take <c>Caller caller</c>; authorization guarantees it is set.</summary>
    public static ValueTask<Caller?> BindAsync(HttpContext ctx) => ValueTask.FromResult(Get(ctx));
}

/// <summary>Claim types the device and share handlers put on their principals.</summary>
public static class CostLiveClaims
{
    public const string Kind = "cl_kind";
    public const string Org = "cl_org";
    public const string Project = "cl_project";
    public const string Device = "cl_device";
    public const string Share = "cl_share";
    public const string Name = "cl_name";
    public const string CanComment = "cl_comment";
    public const string CanPropose = "cl_propose";
}

/// <summary>Turns an authenticated principal into a <see cref="Caller"/> (spec 04 §6.2).</summary>
public sealed class CallerResolver(SystemDb system, IOptions<AuthOptions> options, TimeProvider clock, ILogger<CallerResolver> log)
{
    public const string OrgHeader = "X-CostLive-Org";
    private readonly AuthOptions _options = options.Value;

    public async Task<Caller?> ResolveAsync(ClaimsPrincipal principal, string? requestedOrg, CancellationToken ct)
    {
        if (principal.Identity?.IsAuthenticated != true) return null;
        switch (principal.FindFirstValue(CostLiveClaims.Kind))
        {
            case "device":
                return new Caller(CallerKind.Device, GuidClaim(principal, CostLiveClaims.Org), null, null,
                    principal.FindFirstValue(CostLiveClaims.Name) ?? "Connector", null,
                    ProjectScope: GuidClaim(principal, CostLiveClaims.Project), DeviceId: GuidClaim(principal, CostLiveClaims.Device));
            case "share":
                return new Caller(CallerKind.Share, GuidClaim(principal, CostLiveClaims.Org), null, null,
                    principal.FindFirstValue(CostLiveClaims.Name) ?? "Contractor", null,
                    ProjectScope: GuidClaim(principal, CostLiveClaims.Project), ShareLinkId: GuidClaim(principal, CostLiveClaims.Share),
                    CanComment: principal.FindFirstValue(CostLiveClaims.CanComment) == "true",
                    CanProposeRates: principal.FindFirstValue(CostLiveClaims.CanPropose) == "true");
        }

        var subject = principal.FindFirstValue("sub");
        if (string.IsNullOrEmpty(subject)) return null;

        await using var db = system.Create();
        var user = await FindOrProvisionAsync(db, principal, subject, ct);
        if (user is null) return null;

        var memberships = await db.OrganizationMembers.AsNoTracking()
            .Where(m => m.UserId == user.Id)
            .OrderBy(m => m.CreatedAt).ThenBy(m => m.OrganizationId)
            .ToListAsync(ct);
        var chosen = Guid.TryParse(requestedOrg, out var wanted)
            ? memberships.FirstOrDefault(m => m.OrganizationId == wanted) ?? memberships.FirstOrDefault()
            : memberships.FirstOrDefault();
        return new Caller(CallerKind.User, chosen?.OrganizationId, OrgRoles.Parse(chosen?.Role), user.Id, user.DisplayName, user.Email);
    }

    private async Task<User?> FindOrProvisionAsync(CostLiveDbContext db, ClaimsPrincipal principal, string subject, CancellationToken ct)
    {
        // Dev tokens carry users.id as the subject.
        if (_options.IsDev) return Guid.TryParse(subject, out var id) ? await db.Users.SingleOrDefaultAsync(u => u.Id == id, ct) : null;

        var user = await db.Users.SingleOrDefaultAsync(u => u.IdpSubject == subject, ct);
        if (user is not null) return user;

        var email = principal.FindFirstValue(_options.EmailClaim)?.Trim().ToLowerInvariant();
        var name = principal.FindFirstValue(_options.NameClaim)?.Trim();
        if (!string.IsNullOrEmpty(email))
        {
            user = await db.Users.SingleOrDefaultAsync(u => u.Email.ToLower() == email, ct);
            if (user is not null && user.IdpSubject is null)
            {
                user.IdpSubject = subject;
                await db.SaveChangesAsync(ct);
                log.LogInformation("Linked user {UserId} to identity provider subject {Subject}", user.Id, subject);
                return user;
            }
            if (user is not null) return null; // email taken by another subject
        }

        user = new User
        {
            Id = Guid.CreateVersion7(),
            Email = string.IsNullOrEmpty(email) ? $"{subject}@users.invalid" : email,
            DisplayName = string.IsNullOrEmpty(name) ? (email ?? subject) : name,
            IdpSubject = subject,
            CreatedAt = clock.GetUtcNow(),
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        log.LogInformation("Created user {UserId} for identity provider subject {Subject}", user.Id, subject);
        return user;
    }

    private static Guid? GuidClaim(ClaimsPrincipal p, string type) => Guid.TryParse(p.FindFirstValue(type), out var g) ? g : null;
}
