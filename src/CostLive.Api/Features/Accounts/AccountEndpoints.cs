using System.Net.Mail;
using System.Text.RegularExpressions;
using CostLive.Api.Auth;
using CostLive.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CostLive.Api.Features;

/// <summary>Sign-in, the current user, organizations, team and invites (spec 04 §6.5).</summary>
public static partial class AccountEndpoints
{
    public static readonly TimeSpan InviteLifetime = TimeSpan.FromDays(14);

    public static void MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/auth/config", (IOptions<AuthOptions> options) =>
        {
            var o = options.Value;
            return o.IsDev
                ? new AuthConfig("dev", null, null, null, null)
                : new AuthConfig("oidc", o.Authority ?? o.Issuer, o.ClientId, o.Scope, o.Audience);
        }).AllowAnonymous();

        MapDevSignIn(app);
        MapMe(app);
        MapTeam(app);
        MapInvites(app);
    }

    private static void MapDevSignIn(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/dev/users", async (IOptions<AuthOptions> options, SystemDb system, CancellationToken ct) =>
        {
            if (!options.Value.IsDev) return Results.NotFound();
            await using var db = system.Create();
            var rows = await db.OrganizationMembers.AsNoTracking()
                .Join(db.Users, m => m.UserId, u => u.Id, (m, u) => new { m, u })
                .Join(db.Organizations, x => x.m.OrganizationId, o => o.Id, (x, o) => new { x.u, x.m, o })
                .OrderBy(x => x.o.Name).ThenByDescending(x => x.m.Role == "owner").ThenBy(x => x.u.Email)
                .Select(x => new DevUser(x.u.Email, x.u.DisplayName, x.o.Name, x.m.Role))
                .ToListAsync(ct);
            return Results.Ok(rows);
        }).AllowAnonymous();

        app.MapPost("/api/dev/sign-in", async (DevSignIn req, IOptions<AuthOptions> options, SystemDb system, DevTokenIssuer issuer,
            TimeProvider clock, CancellationToken ct) =>
        {
            if (!options.Value.IsDev) return Results.NotFound();
            var email = (req.Email ?? "").Trim().ToLowerInvariant();
            await using var db = system.Create();
            var user = await db.Users.SingleOrDefaultAsync(u => u.Email.ToLower() == email, ct);
            if (user is null)
            {
                // Dev only: someone with a pending invite can sign in to accept it.
                var invited = await db.Invites.AnyAsync(i => i.Email == email && i.AcceptedAt == null && i.RevokedAt == null && i.ExpiresAt > clock.GetUtcNow(), ct);
                if (!invited) return Results.Problem(statusCode: 404, title: "Unknown user", detail: $"No dev user {email}");
                user = new User { Id = Guid.CreateVersion7(), Email = email, DisplayName = email.Split('@')[0], CreatedAt = clock.GetUtcNow() };
                db.Users.Add(user);
                await db.SaveChangesAsync(ct);
            }
            var (token, expires) = issuer.Issue(user);
            return Results.Ok(new DevSignInResult(token, expires, new SignedInUser(user.Id, user.Email, user.DisplayName)));
        }).AllowAnonymous();
    }

    private static void MapMe(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/me", async (Caller caller, SystemDb system, CancellationToken ct) =>
        {
            if (caller.Kind != CallerKind.User) return Results.Forbid();
            return Results.Ok(await MeAsync(system, caller.UserId!.Value, caller.OrganizationId, ct));
        });

        app.MapPost("/api/organizations", async (CreateOrganization req, Caller caller, SystemDb system, TimeProvider clock, CancellationToken ct) =>
        {
            if (caller.Kind != CallerKind.User) return Results.Forbid();
            var name = (req.Name ?? "").Trim();
            if (name.Length is 0 or > 120) return Invalid("name", "Name is required (at most 120 characters)");

            await using var db = system.Create();
            var slugBase = Slug(name);
            var slug = slugBase;
            for (var n = 2; await db.Organizations.AnyAsync(o => o.Slug == slug, ct); n++) slug = $"{slugBase}-{n}";

            var now = clock.GetUtcNow();
            var org = new Organization { Id = Guid.CreateVersion7(), Name = name, Slug = slug, CreatedAt = now };
            db.Organizations.Add(org);
            db.OrganizationMembers.Add(new OrganizationMember { OrganizationId = org.Id, UserId = caller.UserId!.Value, Role = "owner", CreatedAt = now });
            Audit.Record(db, org.Id, now, "organization", org.Id.ToString(), "create", null, new { name, slug }, caller.UserId);
            await db.SaveChangesAsync(ct);
            return Results.Created("/api/me", await MeAsync(system, caller.UserId.Value, org.Id, ct));
        });
    }

    private static void MapTeam(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/org");

        g.MapGet("/members", async (Caller caller, CostLiveDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var members = await db.OrganizationMembers.AsNoTracking().Include(m => m.User)
                .Where(m => m.OrganizationId == caller.Org)
                .OrderBy(m => m.CreatedAt).ToListAsync(ct);
            var now = clock.GetUtcNow();
            var invites = await db.Invites.AsNoTracking()
                .Where(i => i.OrganizationId == caller.Org && i.AcceptedAt == null && i.RevokedAt == null && i.ExpiresAt > now)
                .OrderBy(i => i.CreatedAt).ToListAsync(ct);
            return Results.Ok(members.Select(ToDto).Concat(invites.Select(ToDto)).ToList());
        }).RequireMember(OrgRole.Viewer);

        g.MapPatch("/members/{userId:guid}", async (Guid userId, UpdateMember req, Caller caller, CostLiveDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var role = OrgRoles.Parse(req.Role);
            if (role is null) return Invalid("role", "Role is owner, architect or viewer");
            var member = await db.OrganizationMembers.Include(m => m.User).SingleOrDefaultAsync(m => m.OrganizationId == caller.Org && m.UserId == userId, ct);
            if (member is null) return Results.NotFound();
            if (member.Role == "owner" && role != OrgRole.Owner && await LastOwnerAsync(db, caller.Org, ct))
                return Conflict("The organization needs at least one owner");
            var before = member.Role;
            member.Role = OrgRoles.Name(role.Value);
            Audit.Record(db, caller.Org, clock.GetUtcNow(), "membership", userId.ToString(), "update", new { role = before }, new { role = member.Role });
            await db.SaveChangesAsync(ct);
            return Results.Ok(ToDto(member));
        }).RequireMember(OrgRole.Owner);

        g.MapDelete("/members/{userId:guid}", async (Guid userId, Caller caller, CostLiveDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var member = await db.OrganizationMembers.SingleOrDefaultAsync(m => m.OrganizationId == caller.Org && m.UserId == userId, ct);
            if (member is null) return Results.NotFound();
            if (member.Role == "owner" && await LastOwnerAsync(db, caller.Org, ct)) return Conflict("The organization needs at least one owner");
            db.OrganizationMembers.Remove(member);
            Audit.Record(db, caller.Org, clock.GetUtcNow(), "membership", userId.ToString(), "delete", new { role = member.Role }, null);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).RequireMember(OrgRole.Owner);

        g.MapPost("/invites", async (CreateInvite req, Caller caller, CostLiveDbContext db, IOptions<AppOptions> appOptions,
            IInviteNotifier notifier, TimeProvider clock, CancellationToken ct) =>
        {
            var email = (req.Email ?? "").Trim().ToLowerInvariant();
            var role = OrgRoles.Parse(req.Role);
            var errors = new Dictionary<string, string[]>();
            if (!MailAddress.TryCreate(email, out _) || email.Length > 254) errors["email"] = ["Enter a valid email address"];
            if (role is null) errors["role"] = ["Role is owner, architect or viewer"];
            if (errors.Count > 0) return Results.ValidationProblem(errors);
            if (await db.OrganizationMembers.AnyAsync(m => m.OrganizationId == caller.Org && m.User!.Email.ToLower() == email, ct))
                return Conflict($"{email} is already a member");

            var now = clock.GetUtcNow();
            // A new invite replaces any pending one for the same address.
            await db.Invites.Where(i => i.OrganizationId == caller.Org && i.Email == email && i.AcceptedAt == null && i.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.RevokedAt, now), ct);
            var (token, hash, _) = OpaqueTokens.Create(OpaqueTokens.InvitePrefix);
            var invite = new Invite
            {
                Id = Guid.CreateVersion7(), OrganizationId = caller.Org, Email = email, Role = OrgRoles.Name(role!.Value),
                TokenHash = hash, CreatedAt = now, CreatedBy = caller.UserId, ExpiresAt = now + InviteLifetime,
            };
            db.Invites.Add(invite);
            Audit.Record(db, caller.Org, now, "invite", invite.Id.ToString(), "create", null, new { email, role = invite.Role });
            await db.SaveChangesAsync(ct);

            var orgName = await db.Organizations.Where(o => o.Id == caller.Org).Select(o => o.Name).SingleAsync(ct);
            var url = appOptions.Value.Link($"invite/{token}");
            await notifier.InviteCreatedAsync(orgName, email, invite.Role, url, ct);
            return Results.Created($"/api/org/invites/{invite.Id}", new InviteCreated(ToDto(invite), url));
        }).RequireMember(OrgRole.Owner);

        g.MapDelete("/invites/{inviteId:guid}", async (Guid inviteId, Caller caller, CostLiveDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var invite = await db.Invites.SingleOrDefaultAsync(i => i.Id == inviteId && i.OrganizationId == caller.Org, ct);
            if (invite is null) return Results.NotFound();
            if (invite.RevokedAt is null && invite.AcceptedAt is null)
            {
                invite.RevokedAt = clock.GetUtcNow();
                Audit.Record(db, caller.Org, invite.RevokedAt.Value, "invite", inviteId.ToString(), "delete", new { invite.Email, invite.Role }, null);
                await db.SaveChangesAsync(ct);
            }
            return Results.NoContent();
        }).RequireMember(OrgRole.Owner);
    }

    private static void MapInvites(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/invites/{token}", async (string token, SystemDb system, TimeProvider clock, CancellationToken ct) =>
        {
            await using var db = system.Create();
            var invite = await FindInviteAsync(db, token, ct);
            if (invite is null) return Results.NotFound();
            var orgName = await db.Organizations.Where(o => o.Id == invite.OrganizationId).Select(o => o.Name).SingleAsync(ct);
            return Results.Ok(new InvitePreview(orgName, invite.Email, invite.Role, invite.ExpiresAt, Status(invite, clock.GetUtcNow())));
        }).AllowAnonymous();

        app.MapPost("/api/invites/{token}/accept", async (string token, Caller caller, SystemDb system, TimeProvider clock, CancellationToken ct) =>
        {
            if (caller.Kind != CallerKind.User) return Results.Forbid();
            await using var db = system.Create();
            var invite = await FindInviteAsync(db, token, ct);
            if (invite is null) return Results.NotFound();
            var now = clock.GetUtcNow();
            var status = Status(invite, now);
            if (status != "pending") return Conflict($"This invite is {status}");
            if (!string.Equals(invite.Email, caller.Email, StringComparison.OrdinalIgnoreCase))
                return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Wrong account",
                    detail: $"This invite is for {invite.Email}. Sign in with that address.");

            var existing = await db.OrganizationMembers.SingleOrDefaultAsync(m => m.OrganizationId == invite.OrganizationId && m.UserId == caller.UserId, ct);
            if (existing is null)
                db.OrganizationMembers.Add(new OrganizationMember { OrganizationId = invite.OrganizationId, UserId = caller.UserId!.Value, Role = invite.Role, CreatedAt = now });
            invite.AcceptedAt = now;
            invite.AcceptedBy = caller.UserId;
            Audit.Record(db, invite.OrganizationId, now, "membership", caller.UserId!.Value.ToString(), "create", null,
                new { invite.Email, invite.Role, invite = invite.Id }, caller.UserId);
            await db.SaveChangesAsync(ct);
            return Results.Ok(await MeAsync(system, caller.UserId.Value, invite.OrganizationId, ct));
        });
    }

    internal static async Task<Me> MeAsync(SystemDb system, Guid userId, Guid? current, CancellationToken ct)
    {
        await using var db = system.Create();
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId, ct);
        var orgs = await db.OrganizationMembers.AsNoTracking()
            .Where(m => m.UserId == userId)
            .Join(db.Organizations, m => m.OrganizationId, o => o.Id, (m, o) => new { m, o })
            .OrderBy(x => x.m.CreatedAt).ThenBy(x => x.o.Id)
            .Select(x => new OrgMembership(x.o.Id, x.o.Name, x.o.Slug, x.m.Role))
            .ToListAsync(ct);
        var chosen = orgs.FirstOrDefault(o => o.Id == current) ?? orgs.FirstOrDefault();
        return new Me(user.Id, user.Email, user.DisplayName, chosen, orgs);
    }

    private static Task<Invite?> FindInviteAsync(CostLiveDbContext db, string token, CancellationToken ct)
    {
        if (!token.StartsWith(OpaqueTokens.InvitePrefix, StringComparison.Ordinal)) return Task.FromResult<Invite?>(null);
        var hash = OpaqueTokens.Hash(token);
        return db.Invites.SingleOrDefaultAsync(i => i.TokenHash == hash, ct);
    }

    private static string Status(Invite i, DateTimeOffset now) =>
        i.AcceptedAt is not null ? "accepted" : i.RevokedAt is not null ? "revoked" : i.ExpiresAt <= now ? "expired" : "pending";

    private static async Task<bool> LastOwnerAsync(CostLiveDbContext db, Guid org, CancellationToken ct) =>
        await db.OrganizationMembers.CountAsync(m => m.OrganizationId == org && m.Role == "owner", ct) <= 1;

    private static MemberDto ToDto(OrganizationMember m) =>
        new(m.UserId, m.UserId, m.User?.Email ?? "", m.User?.DisplayName ?? "", m.Role, false, null, m.CreatedAt);

    private static MemberDto ToDto(Invite i) => new(i.Id, null, i.Email, i.Email, i.Role, true, i.CreatedAt, null);

    internal static IResult Invalid(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    internal static IResult Conflict(string detail) =>
        Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Conflict", detail: detail);

    private static string Slug(string name)
    {
        var s = NonSlug().Replace(name.ToLowerInvariant(), "-").Trim('-');
        return s.Length == 0 ? "firm" : s[..Math.Min(s.Length, 48)];
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonSlug();
}
