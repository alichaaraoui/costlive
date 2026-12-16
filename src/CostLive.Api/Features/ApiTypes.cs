using CostLive.Contracts;

namespace CostLive.Api.Features;

// REST-only types (spec 04 §2). Mirrored in web/src/types/api.ts.

public sealed record LocationFactorDto(Guid Id, string RegionCode, string Name, decimal Factor, bool IsSample,
    string? State = null, decimal? LaborFactor = null, decimal? LaborShare = null, string? Basis = null, string? SourceNote = null);   // LP4

/// <summary>LP4: how a project's escalation is computed (spec 02 §17). <c>KnownThrough</c> null = no index data for the cost index date.</summary>
public sealed record MarketEscalationDto(string Basis, DateOnly? KnownThrough, decimal? KnownPercent, IReadOnlyList<string> Series);

public sealed record CostLibraryDto(Guid Id, string Name, string Source, bool IsSample);

public sealed record CostItemDto(string Code, string Uniformat, string Description, string Unit, decimal Rate, decimal WasteFactor, decimal? CarbonFactor = null);

public sealed record ProjectSummary(
    Guid Id, string Name, string? BuildingType, decimal TotalCost, decimal? CostPerSf, DateTimeOffset UpdatedAt, ConnectorStatus Connector);

public sealed record ProjectDetail(
    Guid Id, string Name, string? BuildingType, decimal? Budget, double? GfaOverrideSf,
    LocationFactorDto LocationFactor, CostLibraryDto CostLibrary, ConnectorStatus Connector,
    DesignStage DesignStage = DesignStage.SchematicDesign, decimal BudgetNearPercent = 0.03m,
    LibraryVersionDto? LibraryVersion = null, DateOnly? EscalationMidpoint = null, decimal? EscalationRate = null,   // M10
    string EscalationBasis = "flat", MarketEscalationDto? MarketEscalation = null);   // LP4

public sealed record CreateProject(string Name, string? BuildingType, Guid LocationFactorId, Guid CostLibraryId, decimal? Budget);

public sealed record UpdateProject(
    string? Name, decimal? Budget, bool? ClearBudget, double? GfaOverrideSf, bool? ClearGfaOverride,
    Guid? LocationFactorId, Guid? CostLibraryId,
    DesignStage? DesignStage = null, decimal? BudgetNearPercent = null,
    DateOnly? EscalationMidpoint = null, decimal? EscalationRate = null, bool? ClearEscalation = null,   // M10: spec 02 §17
    string? EscalationBasis = null);   // LP4: flat | market

public sealed record TimelinePoint(DateTimeOffset At, long Revision, decimal TotalCost, decimal DeltaCost, string Description, string Kind);

public sealed record MarkupDto(string Name, decimal Percent, int SortOrder);

public sealed record MappingRuleDto(
    long Id, string Scope, string Category, string? TypeNameEquals, string? TypeNameContains, string? FamilyNameContains,
    string? ParamKey, string? ParamValue, string QuantitySource, string CostItemCode, int Priority,
    string? MaterialContains = null, string? LayerFunction = null, string? RoomFinish = null);

public sealed record CreateMappingRule(string Category, string TypeNameEquals, string CostItemCode, string QuantitySource);
