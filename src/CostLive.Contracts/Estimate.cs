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
    bool IsAllowance);

public sealed record DivisionDto(string Code, string Name, decimal Total, IReadOnlyList<LineDto> Lines);

public sealed record UnpricedTypeDto(
    string Category,
    string FamilyName,
    string TypeName,
    int Count,
    IReadOnlyList<long> ElementIds);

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
    ChangeSummary? LastChange)
{
    public static EstimateDto Empty(Guid projectId, DateTimeOffset at, bool isSampleData, decimal? budget) =>
        new(projectId, 0, at, isSampleData, 0m, [], 0m, 0, null, budget, budget is null ? null : -budget,
            1.0, 0, [], [], [], [], null);
}
