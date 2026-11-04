using CostLive.Api.Pricing;
using System.Globalization;
using CostLive.Api.Auth;
using CostLive.Api.Data;
using CostLive.Api.Live;
using CostLive.Contracts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CostLive.Api.Features;

/// <summary>Share links, comments, proposed rates and project rate overrides (spec 04 §10, UC8).</summary>
public static class SharingEndpoints
{
    public const int MaxCommentLength = 2_000;
    public const int MaxNameLength = 80;
    public const int DefaultShareDays = 30;

    public static void MapSharingEndpoints(this IEndpointRouteBuilder app)
    {
        MapShareLinks(app);
        MapComments(app);
        MapProposals(app);
        MapOverrides(app);
    }

    private static void MapShareLinks(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projects/{id:guid}/share-links").ForProject(ProjectAccess.Write);

        g.MapGet("", async (Guid id, CostLiveDbContext db, CancellationToken ct) =>
            Results.Ok((await db.ShareLinks.AsNoTracking().Where(l => l.ProjectId == id).OrderByDescending(l => l.CreatedAt).ToListAsync(ct))
                .Select(ToDto)));

        g.MapPost("", async (Guid id, CreateShareLink req, Caller caller, CostLiveDbContext db, IOptions<AppOptions> appOptions,
            TimeProvider clock, CancellationToken ct) =>
        {
            var label = (req.Label ?? "").Trim();
            var errors = new Dictionary<string, string[]>();
            if (label.Length is 0 or > MaxNameLength) errors["label"] = [$"Label is required (at most {MaxNameLength} characters)"];
            if (req.ExpiresInDays is < 0 or > 365) errors["expiresInDays"] = ["Expiry is 1–365 days, or 0 for never"];
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            var now = clock.GetUtcNow();
            var days = req.ExpiresInDays ?? DefaultShareDays;
            var (token, hash, prefix) = OpaqueTokens.Create(OpaqueTokens.SharePrefix);
            var link = new ShareLink
            {
                Id = Guid.CreateVersion7(), OrganizationId = caller.Org, ProjectId = id, Label = label, TokenHash = hash, Prefix = prefix,
                CanComment = req.CanComment, CanProposeRates = req.CanProposeRates,
                ExpiresAt = days == 0 ? null : now.AddDays(days), CreatedAt = now, CreatedBy = caller.UserId,
            };
            db.ShareLinks.Add(link);
            Audit.Record(db, caller.Org, now, "share_link", link.Id.ToString(), "create", null,
                new { projectId = id, label, link.CanComment, link.CanProposeRates, link.ExpiresAt, prefix });
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/projects/{id}/share-links/{link.Id}",
                new ShareLinkCreated(ToDto(link), appOptions.Value.Link($"share/{token}"), token));
        });

        g.MapDelete("/{linkId:guid}", async (Guid id, Guid linkId, Caller caller, CostLiveDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var link = await db.ShareLinks.SingleOrDefaultAsync(l => l.Id == linkId && l.ProjectId == id, ct);
            if (link is null) return Results.NotFound();
            if (link.RevokedAt is null)
            {
                link.RevokedAt = clock.GetUtcNow();
                Audit.Record(db, caller.Org, link.RevokedAt.Value, "share_link", linkId.ToString(), "delete", new { link.Label, link.Prefix }, null);
                await db.SaveChangesAsync(ct);
            }
            return Results.NoContent();
        });

        app.MapGet("/api/share/session", async (Caller caller, CostLiveDbContext db, CancellationToken ct) =>
        {
            var link = await db.ShareLinks.AsNoTracking().SingleOrDefaultAsync(l => l.Id == caller.ShareLinkId, ct);
            if (link is null) return Results.NotFound();
            var project = await db.Projects.AsNoTracking().Where(p => p.Id == link.ProjectId).Select(p => p.Name).SingleAsync(ct);
            var org = await db.Organizations.AsNoTracking().Where(o => o.Id == link.OrganizationId).Select(o => o.Name).SingleAsync(ct);
            return Results.Ok(new ShareSession(link.ProjectId, project, org, link.Label, link.CanComment, link.CanProposeRates, link.ExpiresAt));
        }).RequireAuthorization(Access.SharePolicy);
    }

    private static void MapComments(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projects/{id:guid}/comments");

        g.MapGet("", async (Guid id, CostLiveDbContext db, CancellationToken ct) =>
            Results.Ok((await db.ProjectComments.AsNoTracking().Where(c => c.ProjectId == id).OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).ToListAsync(ct))
                .Select(ToDto))).ForProject(ProjectAccess.Shared);

        g.MapPost("", async (Guid id, CreateComment req, Caller caller, CostLiveDbContext db, IHubContext<LiveHub> hub,
            TimeProvider clock, CancellationToken ct) =>
        {
            var body = (req.Body ?? "").Trim();
            var errors = new Dictionary<string, string[]>();
            if (!CommentTargets.IsValid(req.TargetKind)) errors["targetKind"] = ["Target is project, division or line"];
            else if (req.TargetKind != CommentTargets.Project && string.IsNullOrWhiteSpace(req.TargetCode)) errors["targetCode"] = ["Say which division or line"];
            if (body.Length is 0 or > MaxCommentLength) errors["body"] = [$"Write a comment (at most {MaxCommentLength:N0} characters)"];
            if (req.AuthorName?.Trim().Length > MaxNameLength) errors["authorName"] = [$"Name is at most {MaxNameLength} characters"];
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            var (author, kind) = Author(caller, req.AuthorName);
            var comment = new ProjectComment
            {
                Id = Guid.CreateVersion7(), OrganizationId = caller.Org, ProjectId = id, TargetKind = req.TargetKind,
                TargetCode = req.TargetKind == CommentTargets.Project ? null : req.TargetCode!.Trim(), Body = body,
                AuthorName = author, AuthorKind = kind, AuthorUserId = caller.UserId, ShareLinkId = caller.ShareLinkId,
                CreatedAt = clock.GetUtcNow(),
            };
            db.ProjectComments.Add(comment);
            await db.SaveChangesAsync(ct);
            var dto = ToDto(comment);
            await hub.Clients.Group(Groups.Project(id)).SendAsync(HubNames.CommentAdded, dto, ct);
            return Results.Created($"/api/projects/{id}/comments/{comment.Id}", dto);
        }).ForProject(ProjectAccess.Comment);
    }

    private static void MapProposals(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projects/{id:guid}/rate-proposals");

        g.MapGet("", async (Guid id, CostLiveDbContext db, CancellationToken ct) =>
            Results.Ok((await db.RateProposals.AsNoTracking().Where(p => p.ProjectId == id).OrderByDescending(p => p.CreatedAt).ToListAsync(ct))
                .Select(ToDto))).ForProject(ProjectAccess.Shared);

        g.MapPost("", async (Guid id, CreateRateProposal req, Caller caller, CostLiveDbContext db, IHubContext<LiveHub> hub,
            TimeProvider clock, CancellationToken ct) =>
        {
            var code = (req.CostItemCode ?? "").Trim();
            var errors = new Dictionary<string, string[]>();
            if (req.ProposedRate <= 0 || req.ProposedRate >= 100_000_000m) errors["proposedRate"] = ["Proposed rate must be greater than 0"];
            if (req.Note?.Trim().Length > MaxCommentLength) errors["note"] = [$"Note is at most {MaxCommentLength:N0} characters"];
            if (req.AuthorName?.Trim().Length > MaxNameLength) errors["authorName"] = [$"Name is at most {MaxNameLength} characters"];
            var project = await db.Projects.AsNoTracking().SingleAsync(p => p.Id == id, ct);
            var item = await db.CostItems.AsNoTracking().SingleOrDefaultAsync(i => i.CostLibraryVersionId == project.CostLibraryVersionId && i.Code == code, ct);
            if (item is null) errors["costItemCode"] = [$"Cost item {code} is not in this project's rates"];
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            // Current and proposed rates are local rates (location factor included), the rate the share view shows.
            var factor = await db.LocationFactors.AsNoTracking().Where(f => f.Id == project.LocationFactorId).Select(f => f.Factor).SingleAsync(ct);
            var current = await db.ProjectRateOverrides.AsNoTracking().Where(o => o.ProjectId == id && o.CostItemCode == code)
                .Select(o => (decimal?)o.Rate).SingleOrDefaultAsync(ct) ?? RateOverrides.ToLocalRate(item!.Rate, factor);
            var (author, kind) = Author(caller, req.AuthorName);
            var proposal = new RateProposal
            {
                Id = Guid.CreateVersion7(), OrganizationId = caller.Org, ProjectId = id, CostItemCode = item!.Code,
                Description = item.Description, Unit = item.Unit, CurrentRate = current, ProposedRate = Math.Round(req.ProposedRate, 4),
                Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim(), Status = ProposalStatuses.Pending,
                AuthorName = author, AuthorKind = kind, AuthorUserId = caller.UserId, ShareLinkId = caller.ShareLinkId,
                CreatedAt = clock.GetUtcNow(),
            };
            db.RateProposals.Add(proposal);
            await db.SaveChangesAsync(ct);
            var dto = ToDto(proposal);
            await hub.Clients.Group(Groups.Project(id)).SendAsync(HubNames.RateProposalUpdated, dto, ct);
            return Results.Created($"/api/projects/{id}/rate-proposals/{proposal.Id}", dto);
        }).ForProject(ProjectAccess.Propose);

        g.MapPost("/{proposalId:guid}/accept", (Guid id, Guid proposalId, DecideProposal? req, Caller caller, CostLiveDbContext db,
                LivePipeline pipeline, IHubContext<LiveHub> hub, TimeProvider clock, CancellationToken ct) =>
            DecideAsync(id, proposalId, accept: true, req?.Note, caller, db, pipeline, hub, clock, ct)).ForProject(ProjectAccess.Write);

        g.MapPost("/{proposalId:guid}/reject", (Guid id, Guid proposalId, DecideProposal? req, Caller caller, CostLiveDbContext db,
                LivePipeline pipeline, IHubContext<LiveHub> hub, TimeProvider clock, CancellationToken ct) =>
            DecideAsync(id, proposalId, accept: false, req?.Note, caller, db, pipeline, hub, clock, ct)).ForProject(ProjectAccess.Write);
    }

    private static async Task<IResult> DecideAsync(Guid id, Guid proposalId, bool accept, string? note, Caller caller, CostLiveDbContext db,
        LivePipeline pipeline, IHubContext<LiveHub> hub, TimeProvider clock, CancellationToken ct)
    {
        var proposal = await db.RateProposals.SingleOrDefaultAsync(p => p.Id == proposalId && p.ProjectId == id, ct);
        if (proposal is null) return Results.NotFound();
        if (proposal.Status != ProposalStatuses.Pending) return AccountEndpoints.Conflict($"This proposal was already {proposal.Status}");
        if (note?.Trim().Length > MaxCommentLength) return AccountEndpoints.Invalid("note", $"Note is at most {MaxCommentLength:N0} characters");

        var now = clock.GetUtcNow();
        var before = new { proposal.Status, proposal.CostItemCode, proposal.CurrentRate, proposal.ProposedRate };
        proposal.Status = accept ? ProposalStatuses.Accepted : ProposalStatuses.Rejected;
        proposal.DecidedAt = now;
        proposal.DecidedBy = caller.UserId;
        proposal.DecidedByName = caller.DisplayName;
        proposal.DecisionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();

        decimal? previousOverride = null;
        if (accept)
        {
            var existing = await db.ProjectRateOverrides.SingleOrDefaultAsync(o => o.ProjectId == id && o.CostItemCode == proposal.CostItemCode, ct);
            previousOverride = existing?.Rate;
            if (existing is null)
            {
                existing = new ProjectRateOverride { Id = Guid.CreateVersion7(), ProjectId = id, CostItemCode = proposal.CostItemCode };
                db.ProjectRateOverrides.Add(existing);
            }
            existing.Rate = proposal.ProposedRate;
            existing.Note = proposal.Note ?? $"Proposed by {proposal.AuthorName}";
            existing.SourceProposalId = proposal.Id;
            existing.CreatedAt = now;
            existing.CreatedBy = caller.UserId;
        }
        Audit.Record(db, caller.Org, now, "rate_proposal", proposal.Id.ToString(), accept ? "accept" : "reject", before,
            new { proposal.Status, proposal.CostItemCode, proposal.ProposedRate, previousOverride, proposal.AuthorName, note = proposal.DecisionNote });
        await db.SaveChangesAsync(ct);

        if (accept)
        {
            var description = $"Rate {proposal.CostItemCode} {Money(proposal.CurrentRate)} → {Money(proposal.ProposedRate)} (accepted from {proposal.AuthorName})";
            await pipeline.ApplyPricingChangeAsync(id, description, ct);
        }
        var dto = ToDto(proposal);
        await hub.Clients.Group(Groups.Project(id)).SendAsync(HubNames.RateProposalUpdated, dto, ct);
        return Results.Ok(dto);
    }

    private static void MapOverrides(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projects/{id:guid}/rate-overrides");

        g.MapGet("", async (Guid id, CostLiveDbContext db, CancellationToken ct) =>
        {
            var project = await db.Projects.AsNoTracking().SingleAsync(p => p.Id == id, ct);
            var factor = await db.LocationFactors.AsNoTracking().Where(f => f.Id == project.LocationFactorId).Select(f => f.Factor).SingleAsync(ct);
            var rows = await db.ProjectRateOverrides.AsNoTracking().Where(o => o.ProjectId == id)
                .Join(db.CostItems.Where(i => i.CostLibraryVersionId == project.CostLibraryVersionId), o => o.CostItemCode, i => i.Code,
                    (o, i) => new { o, i })
                .OrderBy(x => x.o.CostItemCode)
                .ToListAsync(ct);
            return Results.Ok(rows.Select(x =>
                new RateOverrideDto(x.o.CostItemCode, x.i.Description, x.i.Unit, RateOverrides.ToLocalRate(x.i.Rate, factor), x.o.Rate, x.o.Note, x.o.SourceProposalId, x.o.CreatedAt)));
        }).ForProject(ProjectAccess.Read);

        g.MapDelete("/{code}", async (Guid id, string code, Caller caller, CostLiveDbContext db, LivePipeline pipeline,
            TimeProvider clock, CancellationToken ct) =>
        {
            var row = await db.ProjectRateOverrides.SingleOrDefaultAsync(o => o.ProjectId == id && o.CostItemCode == code, ct);
            if (row is null) return Results.NotFound();
            db.ProjectRateOverrides.Remove(row);
            Audit.Record(db, caller.Org, clock.GetUtcNow(), "rate_override", $"{id}:{code}", "delete", new { code, row.Rate, row.SourceProposalId }, null);
            await db.SaveChangesAsync(ct);
            await pipeline.ApplyPricingChangeAsync(id, $"Rate override removed: {code}", ct);
            return Results.NoContent();
        }).ForProject(ProjectAccess.Write);
    }

    private static (string Name, string Kind) Author(Caller caller, string? requested) => caller.Kind == CallerKind.Share
        ? (string.IsNullOrWhiteSpace(requested) ? caller.DisplayName : requested.Trim(), AuthorKinds.Guest)
        : (caller.DisplayName, AuthorKinds.Member);

    private static string Money(decimal v) => v.ToString("$#,##0.00##", CultureInfo.InvariantCulture);

    private static ShareLinkDto ToDto(ShareLink l) =>
        new(l.Id, l.ProjectId, l.Label, l.Prefix, l.CanComment, l.CanProposeRates, l.ExpiresAt, l.CreatedAt, l.LastUsedAt, l.RevokedAt);

    internal static ProjectCommentDto ToDto(ProjectComment c) =>
        new(c.Id, c.ProjectId, c.TargetKind, c.TargetCode, c.Body, c.AuthorName, c.AuthorKind, c.CreatedAt);

    internal static RateProposalDto ToDto(RateProposal p) =>
        new(p.Id, p.ProjectId, p.CostItemCode, p.Description, p.Unit, p.CurrentRate, p.ProposedRate, p.Note, p.Status,
            p.AuthorName, p.AuthorKind, p.CreatedAt, p.DecidedAt, p.DecidedByName, p.DecisionNote);
}
