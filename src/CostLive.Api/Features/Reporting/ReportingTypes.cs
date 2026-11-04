namespace CostLive.Api.Features;

// M10 REST-only types (spec 04 §7–9). Mirrored in web/src/types/api.ts.

/// <summary>One immutable version of a cost library. <c>IsPinned</c> is relative to the project in the request, if any.</summary>
public sealed record LibraryVersionDto(
    Guid Id, Guid LibraryId, string LibraryName, int Version, string Label, DateOnly CostIndexDate, string SourceNote,
    int ItemCount, DateTimeOffset CreatedAt, Guid? CreatedBy, bool IsPinned, bool IsLatest, bool IsSample);

/// <summary>PUT /api/projects/{id}/library-version: pin (or upgrade to) a version; re-prices.</summary>
public sealed record PinLibraryVersion(Guid VersionId);

public static class ImportModes
{
    /// <summary>The sheet is the whole library: items missing from it are removed.</summary>
    public const string Replace = "replace";
    /// <summary>The sheet updates and adds items; items missing from it are kept.</summary>
    public const string Merge = "merge";
}

public static class IssueSeverity
{
    public const string Error = "error";
    public const string Warning = "warning";
}

/// <summary>A validation finding. <c>Row</c> is the Excel row number; 0 = the sheet as a whole.</summary>
public sealed record RateImportIssue(int Row, string Column, string Severity, string Message);

/// <summary>A parsed sheet row. <c>Status</c>: <c>added</c> | <c>changed</c> | <c>unchanged</c> | <c>invalid</c>.</summary>
public sealed record RateImportRow(
    int Row, string? Code, string? Uniformat, string? Description, string? Unit, decimal? Rate, decimal? WasteFactor,
    decimal? CarbonFactor, string? Notes, string Status, decimal? OldRate, IReadOnlyList<RateImportIssue> Issues);

public sealed record RemovedItemDto(string Code, string Description, string Unit, decimal Rate);

/// <summary>
/// Result of POST /api/cost-libraries/{id}/imports: everything the commit would do, nothing applied yet.
/// <c>TargetLibraryId</c> is null when the commit will create the organization's own copy of a shared library.
/// </summary>
public sealed record RateImportPreview(
    Guid ImportId, Guid LibraryId, Guid? TargetLibraryId, string TargetLibraryName, int? BaseVersion, int NewVersion,
    string FileName, string Mode, DateOnly CostIndexDate, string SourceNote,
    int Rows, int Added, int Changed, int Unchanged, int Removed, int ErrorCount, int WarningCount, bool CanCommit,
    IReadOnlyList<RateImportRow> Items, IReadOnlyList<RemovedItemDto> RemovedItems, IReadOnlyList<RateImportIssue> Issues);

/// <summary>Milestone stage: a <see cref="CostLive.Contracts.DesignStage"/> name or <c>Custom</c>.</summary>
public static class MilestoneStages
{
    public const string Custom = "Custom";

    public static bool IsValid(string? stage) =>
        stage == Custom || (stage is not null && Enum.TryParse<CostLive.Contracts.DesignStage>(stage, ignoreCase: false, out var s) && Enum.IsDefined(s));
}

public sealed record MilestoneDto(
    Guid Id, string Name, string Stage, long Revision, decimal TotalCost, decimal? CostPerSf, DateTimeOffset FrozenAt,
    Guid? FrozenBy, string? LibraryName, bool IsSampleData);

public sealed record CreateMilestone(string Name, string Stage);

/// <summary>One side of a comparison: a milestone or the live estimate (<c>Id = "current"</c>).</summary>
public sealed record ComparedEstimate(string Id, string Name, string Stage, long Revision, decimal TotalCost, decimal? CostPerSf, DateTimeOffset At);

public sealed record LineComparison(string CostItemCode, string Description, string Unit, decimal QuantityA, decimal QuantityB, decimal A, decimal B, decimal Delta);

public sealed record DivisionComparison(string Code, string Name, decimal A, decimal B, decimal Delta, IReadOnlyList<LineComparison> Lines);

public sealed record MarkupComparison(string Name, decimal A, decimal B, decimal Delta);

public sealed record MilestoneComparison(
    ComparedEstimate A, ComparedEstimate B, decimal DirectDelta, decimal TotalDelta,
    IReadOnlyList<DivisionComparison> Divisions, IReadOnlyList<MarkupComparison> Markups);

/// <summary>National SAMPLE $/SF range for a building type.</summary>
public sealed record BenchmarkDto(string BuildingType, string Name, decimal LowPerSf, decimal MedianPerSf, decimal HighPerSf, bool IsSample, string SourceNote);

/// <summary>
/// The project's benchmark: the national range × the project's location factor, and where the current $/SF sits.
/// <c>Position</c>: <c>below</c> | <c>within</c> | <c>above</c>, null without a $/SF.
/// </summary>
public sealed record ProjectBenchmarkDto(
    string BuildingType, string Name, decimal LowPerSf, decimal MedianPerSf, decimal HighPerSf, decimal LocationFactor,
    bool IsSample, string SourceNote, decimal? ProjectCostPerSf, string? Position);
