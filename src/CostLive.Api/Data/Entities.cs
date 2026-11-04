namespace CostLive.Api.Data;

// Table shapes are defined in docs/specs/03-database.md. Change them only via skill ef-migration.

public sealed class Organization
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string Slug { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class User
{
    public Guid Id { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Email { get; set; }
    public required string DisplayName { get; set; }
    public required string Role { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class LocationFactor
{
    public Guid Id { get; set; }
    public required string RegionCode { get; set; }
    public required string Name { get; set; }
    public decimal Factor { get; set; }
    public bool IsSample { get; set; }
}

public sealed class CostLibrary
{
    public Guid Id { get; set; }
    public Guid? OrganizationId { get; set; }
    public required string Name { get; set; }
    public required string Source { get; set; }
    public bool IsSample { get; set; }
    public string Currency { get; set; } = "USD";
    public DateTimeOffset CreatedAt { get; set; }
    public List<CostItemEntity> Items { get; set; } = [];
}

public sealed class CostItemEntity
{
    public Guid Id { get; set; }
    public Guid CostLibraryId { get; set; }
    public required string Code { get; set; }
    public required string Uniformat { get; set; }
    public required string Description { get; set; }
    public required string Unit { get; set; }
    public decimal Rate { get; set; }
    public decimal WasteFactor { get; set; }
    /// <summary>kgCO2e (A1–A3) per unit; null when unknown (spec 02 §12).</summary>
    public decimal? CarbonFactor { get; set; }
    public string? Notes { get; set; }
}

public sealed class Project
{
    public Guid Id { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Name { get; set; }
    public string? BuildingType { get; set; }
    public Guid CostLibraryId { get; set; }
    public CostLibrary? CostLibrary { get; set; }
    public Guid LocationFactorId { get; set; }
    public LocationFactor? LocationFactor { get; set; }
    public decimal? Budget { get; set; }
    public double? GfaOverrideSf { get; set; }
    /// <summary><see cref="CostLive.Contracts.DesignStage"/> name; drives the estimate range (spec 02 §13).</summary>
    public string DesignStage { get; set; } = nameof(CostLive.Contracts.DesignStage.SchematicDesign);
    /// <summary>Budget "near" band as a fraction, 0.03 = within 3% under budget (spec 02 §13).</summary>
    public decimal BudgetNearPercent { get; set; } = Engine.PricingContext.DefaultBudgetNearPercent;
    public long CurrentRevision { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class MarkupEntity
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public required string Name { get; set; }
    public decimal Percent { get; set; }
    public int SortOrder { get; set; }
}

public sealed class MappingRuleEntity
{
    public long Id { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid? ProjectId { get; set; }
    public Guid CostLibraryId { get; set; }
    public required string Category { get; set; }
    public string? TypeNameEquals { get; set; }
    public string? TypeNameContains { get; set; }
    public string? FamilyNameContains { get; set; }
    public string? ParamKey { get; set; }
    public string? ParamValue { get; set; }
    /// <summary>Layer rules: layer material contains; finish rules: finish text contains (spec 02 §10).</summary>
    public string? MaterialContains { get; set; }
    /// <summary>Layer rules only: <see cref="CostLive.Contracts.LayerFunctions"/> name.</summary>
    public string? LayerFunction { get; set; }
    /// <summary>Finish rules only: <c>Floor</c> | <c>Wall</c> | <c>Ceiling</c> | <c>Base</c>.</summary>
    public string? RoomFinish { get; set; }
    public required string QuantitySource { get; set; }
    public required string CostItemCode { get; set; }
    public int Priority { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class ModelEntity
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public required string ModelKey { get; set; }
    public required string Title { get; set; }
    public string? RevitVersion { get; set; }
    public string? ConnectorVersion { get; set; }
    public long LastSequence { get; set; }
    public DateTimeOffset? LastSeenAt { get; set; }
}

public sealed class ElementEntity
{
    public Guid ModelId { get; set; }
    public required string Key { get; set; }
    public Guid ProjectId { get; set; }
    public long ElementId { get; set; }
    public required string Category { get; set; }
    public required string FamilyName { get; set; }
    public required string TypeName { get; set; }
    public string? Level { get; set; }
    public string? Phase { get; set; }
    public bool IsDemolished { get; set; }
    public string? DesignOption { get; set; }
    public string? DesignOptionSet { get; set; }
    public required string OptionKind { get; set; }
    public double AreaSf { get; set; }
    public double VolumeCf { get; set; }
    public double LengthLf { get; set; }
    public int Count { get; set; }
    public string? Params { get; set; }   // jsonb
    public string? Layers { get; set; }   // jsonb, LayerDto[] (spec 01 §7.1)
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class ChangeEvent
{
    public long Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid? ModelId { get; set; }
    public long Revision { get; set; }
    public long? Sequence { get; set; }
    public required string Kind { get; set; }
    public required string Description { get; set; }
    public int UpsertCount { get; set; }
    public int RemovedCount { get; set; }
    public decimal DeltaCost { get; set; }
    public decimal TotalAfter { get; set; }
    public DateTimeOffset At { get; set; }
}

public sealed class EstimateSnapshot
{
    public long Id { get; set; }
    public Guid ProjectId { get; set; }
    public long Revision { get; set; }
    public DateTimeOffset ComputedAt { get; set; }
    public decimal DirectCost { get; set; }
    public decimal TotalCost { get; set; }
    public double GfaSf { get; set; }
    public decimal? CostPerSf { get; set; }
    public required string Payload { get; set; }   // jsonb
}

public sealed class AuditLogEntry
{
    public long Id { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid? UserId { get; set; }
    public DateTimeOffset At { get; set; }
    public required string Entity { get; set; }
    public required string EntityId { get; set; }
    public required string Action { get; set; }
    public string? Before { get; set; }   // jsonb
    public string? After { get; set; }    // jsonb
}

public static class ChangeKinds
{
    public const string Snapshot = "snapshot";
    public const string Delta = "delta";
    public const string Pricing = "pricing";
}
