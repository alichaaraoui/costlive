namespace CostLive.Api.Features;

// REST-only types for accounts, team, devices and sharing (spec 04 §6.5, §10). Mirrored in web/src/types/api.ts.

public sealed record AuthConfig(string Mode, string? Authority, string? ClientId, string? Scope, string? Audience);

public sealed record DevUser(string Email, string DisplayName, string? OrganizationName, string? Role);

public sealed record DevSignIn(string Email);

public sealed record SignedInUser(Guid Id, string Email, string DisplayName);

public sealed record DevSignInResult(string AccessToken, DateTimeOffset ExpiresAt, SignedInUser User);

public sealed record OrgMembership(Guid Id, string Name, string Slug, string Role);

public sealed record Me(Guid Id, string Email, string DisplayName, OrgMembership? Organization, IReadOnlyList<OrgMembership> Organizations);

public sealed record CreateOrganization(string Name);

public sealed record MemberDto(
    Guid Id, Guid? UserId, string Email, string Name, string Role, bool IsPending,
    DateTimeOffset? InvitedAt = null, DateTimeOffset? JoinedAt = null);

public sealed record CreateInvite(string Email, string Role);

public sealed record InviteCreated(MemberDto Member, string Url);

public sealed record InvitePreview(string OrganizationName, string Email, string Role, DateTimeOffset ExpiresAt, string Status);

public sealed record UpdateMember(string Role);

public sealed record DeviceTokenDto(
    Guid Id, string Name, Guid? ProjectId, string? ProjectName, string Prefix, DateTimeOffset CreatedAt,
    string? CreatedBy, DateTimeOffset? LastUsedAt, DateTimeOffset? RevokedAt);

public sealed record CreateDeviceToken(string Name, Guid? ProjectId);

public sealed record DeviceTokenCreated(DeviceTokenDto Device, string Token);

public sealed record ShareLinkDto(
    Guid Id, Guid ProjectId, string Label, string Prefix, bool CanComment, bool CanProposeRates,
    DateTimeOffset? ExpiresAt, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt, DateTimeOffset? RevokedAt);

public sealed record CreateShareLink(string Label, int? ExpiresInDays, bool CanComment, bool CanProposeRates);

public sealed record ShareLinkCreated(ShareLinkDto Link, string Url, string Token);

public sealed record ShareSession(
    Guid ProjectId, string ProjectName, string OrganizationName, string Label, bool CanComment, bool CanProposeRates, DateTimeOffset? ExpiresAt);

public sealed record CreateComment(string TargetKind, string? TargetCode, string Body, string? AuthorName);

public sealed record CreateRateProposal(string CostItemCode, decimal ProposedRate, string? Note, string? AuthorName);

public sealed record DecideProposal(string? Note);

public sealed record RateOverrideDto(
    string CostItemCode, string Description, string Unit, decimal LibraryRate, decimal Rate, string? Note, Guid? ProposalId, DateTimeOffset CreatedAt);
