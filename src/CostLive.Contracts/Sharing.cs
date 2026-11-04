namespace CostLive.Contracts;

// M11 (spec 01 §8): comments and proposed rate changes on a shared project. Additive, schema v1.
// Sent by REST and by the hub events CommentAdded / RateProposalUpdated to group project:{id}.

/// <summary>What a comment is about: the whole estimate, a division (UniFormat code) or a line (cost item code).</summary>
public static class CommentTargets
{
    public const string Project = "project";
    public const string Division = "division";
    public const string Line = "line";

    public static bool IsValid(string? kind) => kind is Project or Division or Line;
}

public static class AuthorKinds
{
    /// <summary>A signed-in member of the project's organization.</summary>
    public const string Member = "member";
    /// <summary>A contractor on a share link, without an account.</summary>
    public const string Guest = "guest";
}

public static class ProposalStatuses
{
    public const string Pending = "pending";
    public const string Accepted = "accepted";
    public const string Rejected = "rejected";
}

public sealed record ProjectCommentDto(
    Guid Id,
    Guid ProjectId,
    string TargetKind,
    string? TargetCode,
    string Body,
    string AuthorName,
    string AuthorKind,
    DateTimeOffset CreatedAt);

public sealed record RateProposalDto(
    Guid Id,
    Guid ProjectId,
    string CostItemCode,
    string Description,
    string Unit,
    decimal CurrentRate,
    decimal ProposedRate,
    string? Note,
    string Status,
    string AuthorName,
    string AuthorKind,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DecidedAt = null,
    string? DecidedBy = null,
    string? DecisionNote = null);
