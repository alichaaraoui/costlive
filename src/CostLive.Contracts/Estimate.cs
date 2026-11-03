namespace CostLive.Contracts;

public sealed record MarkupLine(string Name, decimal Percent, decimal Amount);

public sealed record LineDto(
    string CostItemCode,
    string Description,
    string Unit,
    decimal Quantity,
    decimal UnitRate,
    decimal Total,
    int ElementCount,
    IReadOnlyList<long> ElementIds,
    bool IsAllowance,
    decimal? CarbonKgCo2e = null,
    string? Source = null);

/// <summary>How a line was priced (spec 02 §12). Null on v1 payloads means "Type".</summary>
public static class LineSources
{
    public const string Type = "Type";
    public const string Assembly = "Assembly";
    public const string Room = "Room";
    public const string Allowance = "Allowance";
}

public sealed record DivisionDto(
    string Code,
    string Name,
    decimal Total,
    IReadOnlyList<LineDto> Lines,
    decimal? CarbonKgCo2e = null);

public sealed record UnpricedTypeDto(
    string Category,
    string FamilyName,
    string TypeName,
    int Count,
    IReadOnlyList<long> ElementIds,
    IReadOnlyList<MappingSuggestionDto>? Suggestions = null);

/// <summary>Auto-mapping proposal for an unpriced type (spec 02 §15). Confidence is 0..1.</summary>
public sealed record MappingSuggestionDto(string CostItemCode, string Description, double Confidence, string Reason);

public enum DesignStage { Concept, SchematicDesign, DesignDevelopment, ConstructionDocuments }

/// <summary>Accuracy range for the stage (spec 02 §13). Percents are fractions: −0.15 / +0.20.</summary>
public sealed record CostRangeDto(DesignStage Stage, decimal Low, decimal High, decimal LowPercent, decimal HighPercent);

public enum BudgetStatus { None, Under, Near, Over }

public sealed record CarbonDto(decimal TotalKgCo2e, decimal? KgCo2ePerSf, bool IsSampleData);

/// <summary>A Revit design option set and the cost of each option in it (spec 02 §14).</summary>
public sealed record OptionSetDto(string Name, IReadOnlyList<OptionDto> Options);

public sealed record OptionDto(
    string Name,
    bool IsPrimary,
    decimal Total,
    decimal DeltaVsPrimary,
    int ElementCount,
    IReadOnlyList<DivisionDeltaDto> Divisions);

public sealed record DivisionDeltaDto(string Code, string Name, decimal Delta);

/// <summary>Sent on the update whose total crosses the budget line or the "near" band (UC3).</summary>
public sealed record BudgetAlertDto(Guid ProjectId, long Revision, BudgetStatus Status, decimal TotalCost, decimal Budget, decimal Variance, DateTimeOffset At);

/// <summary>Heatmap pushed to the connector: element ids grouped into color buckets, cheapest first (spec 06 §12).</summary>
public sealed record HeatmapDto(Guid ProjectId, string Metric, IReadOnlyList<HeatmapBucketDto> Buckets);

public sealed record HeatmapBucketDto(string Color, decimal From, decimal To, IReadOnlyList<long> ElementIds);

public sealed record ChangeSummary(string Description, decimal DeltaCost, DateTimeOffset At);

public sealed record EstimateDto(
    Guid ProjectId,
    long Revision,
    DateTimeOffset ComputedAt,
    bool IsSampleData,
    decimal DirectCost,
    IReadOnlyList<MarkupLine> Markups,
    decimal TotalCost,
    double GrossFloorAreaSf,
    decimal? CostPerSf,
    decimal? Budget,
    decimal? Variance,
    double PricedCoverage,
    int ElementCount,
    IReadOnlyList<DivisionDto> Divisions,
    IReadOnlyList<LineDto> TopDrivers,
    IReadOnlyList<UnpricedTypeDto> Unpriced,
    IReadOnlyList<string> Warnings,
    ChangeSummary? LastChange,
    CostRangeDto? Range = null,
    BudgetStatus? BudgetStatus = null,
    CarbonDto? Carbon = null,
    IReadOnlyList<OptionSetDto>? OptionSets = null,
    string? LibraryName = null,
    DateOnly? CostIndexDate = null)
{
    public static EstimateDto Empty(Guid projectId, DateTimeOffset at, bool isSampleData, decimal? budget) =>
        new(projectId, 0, at, isSampleData, 0m, [], 0m, 0, null, budget, budget is null ? null : -budget,
            1.0, 0, [], [], [], [], null);
}
