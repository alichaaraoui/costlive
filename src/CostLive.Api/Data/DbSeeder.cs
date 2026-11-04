using CostLive.Engine;
using Microsoft.EntityFrameworkCore;

namespace CostLive.Api.Data;

/// <summary>Idempotent Development/test seed (spec 03 §3). Fills an empty database only.</summary>
public static class DbSeeder
{
    public static readonly Guid DemoOrgId = Guid.Parse("00000000-0000-0000-0000-00000000d001");
    public static readonly Guid DemoUserId = Guid.Parse("00000000-0000-0000-0000-00000000a001");
    public const string DemoUserEmail = "demo@costlive.local";
    /// <summary>M11: Demo Firm's architect (dev sign-in, fake driver default).</summary>
    public static readonly Guid DemoArchitectId = Guid.Parse("00000000-0000-0000-0000-00000000a002");
    public const string DemoArchitectEmail = "architect@costlive.local";
    public static readonly Guid DemoProjectId = Guid.Parse("00000000-0000-0000-0000-00000000b001");
    public static readonly Guid SampleLibraryId = Guid.Parse("00000000-0000-0000-0000-00000000c001");
    /// <summary>M10: version 1 of the SAMPLE library (fixed so migration RatesAndReporting and the seeder agree).</summary>
    public static readonly Guid SampleLibraryV1Id = Guid.Parse("00000000-0000-0000-0000-00000000c101");
    /// <summary>Cost index date of SAMPLE v1: rates are illustrative "as of" this date.</summary>
    public static readonly DateOnly SampleCostIndexDate = new(2026, 1, 1);
    public const string SampleSourceNote = "SAMPLE: illustrative rates (spec 02 appendix A), not from any licensed source";

    /// <summary>Demo Building budget (spec 03 §3): the M9 base model (≈ $9.90M) is Under; adding Level 5 goes Over.</summary>
    public const decimal DemoBudget = 10_500_000.00m;

    private static readonly (Guid Id, string Code, string Name, decimal Factor)[] LocationFactors =
    [
        (Guid.Parse("00000000-0000-0000-0000-00000000e001"), "US-NAT", "National average", 1.0000m),
        (Guid.Parse("00000000-0000-0000-0000-00000000e002"), "US-NC-CLT", "Charlotte, NC", 0.9200m),
        (Guid.Parse("00000000-0000-0000-0000-00000000e003"), "US-NY-NYC", "New York, NY", 1.3200m),
        (Guid.Parse("00000000-0000-0000-0000-00000000e004"), "US-CA-SF", "San Francisco, CA", 1.2800m),
        (Guid.Parse("00000000-0000-0000-0000-00000000e005"), "US-TX-AUS", "Austin, TX", 0.9400m),
    ];

    public static async Task SeedAsync(CostLiveDbContext db, TimeProvider clock, CancellationToken ct = default)
    {
        if (await db.Organizations.AnyAsync(ct)) return;

        var now = clock.GetUtcNow();

        db.Organizations.Add(new Organization { Id = DemoOrgId, Name = "Demo Firm", Slug = "demo", CreatedAt = now });
        // M11: the owner and an architect, both usable with dev sign-in (spec 04 §6).
        db.Users.Add(new User { Id = DemoUserId, Email = DemoUserEmail, DisplayName = "Demo User", CreatedAt = now });
        db.Users.Add(new User { Id = DemoArchitectId, Email = DemoArchitectEmail, DisplayName = "Avery Architect", CreatedAt = now });
        db.OrganizationMembers.Add(new OrganizationMember { OrganizationId = DemoOrgId, UserId = DemoUserId, Role = "owner", CreatedAt = now });
        db.OrganizationMembers.Add(new OrganizationMember { OrganizationId = DemoOrgId, UserId = DemoArchitectId, Role = "architect", CreatedAt = now });

        foreach (var (id, code, name, factor) in LocationFactors)
            db.LocationFactors.Add(new LocationFactor { Id = id, RegionCode = code, Name = name, Factor = factor, IsSample = true });

        db.CostLibraries.Add(new CostLibrary
        {
            Id = SampleLibraryId,
            OrganizationId = null,
            Name = SampleLibrary.Name,
            Source = "sample",
            IsSample = true,
            CreatedAt = now,
        });
        db.CostLibraryVersions.Add(new CostLibraryVersion
        {
            Id = SampleLibraryV1Id,
            CostLibraryId = SampleLibraryId,
            Version = 1,
            CostIndexDate = SampleCostIndexDate,
            SourceNote = SampleSourceNote,
            IsSample = true,
            CreatedAt = now,
        });
        db.CostItems.AddRange(SampleLibrary.Items.Select(i => new CostItemEntity
            {
                Id = Guid.CreateVersion7(),
                CostLibraryId = SampleLibraryId,
                CostLibraryVersionId = SampleLibraryV1Id,
                Code = i.Code,
                Uniformat = i.Uniformat,
                Description = i.Description,
                Unit = i.Unit.ToString(),
                Rate = i.Rate,
                WasteFactor = i.WasteFactor,
                CarbonFactor = i.CarbonFactor,
                Notes = "SAMPLE",
            }));

        foreach (var r in SampleLibrary.Rules)
        {
            db.MappingRules.Add(new MappingRuleEntity
            {
                Id = r.Id,
                OrganizationId = DemoOrgId,
                ProjectId = null,
                CostLibraryId = SampleLibraryId,
                Category = r.Category,
                TypeNameEquals = r.TypeNameEquals,
                TypeNameContains = r.TypeNameContains,
                FamilyNameContains = r.FamilyNameContains,
                ParamKey = r.ParamKey,
                ParamValue = r.ParamValue,
                MaterialContains = r.MaterialContains,
                LayerFunction = r.LayerFunction,
                RoomFinish = r.RoomFinish?.ToString(),
                QuantitySource = r.Quantity.ToString(),
                CostItemCode = r.CostItemCode,
                Priority = r.Priority,
                CreatedAt = now,
            });
        }

        db.Projects.Add(new Project
        {
            Id = DemoProjectId,
            OrganizationId = DemoOrgId,
            Name = "Demo Building",
            BuildingType = "mixed-use",
            CostLibraryId = SampleLibraryId,
            CostLibraryVersionId = SampleLibraryV1Id,
            LocationFactorId = LocationFactors[1].Id,
            Budget = DemoBudget,
            CreatedAt = now,
            UpdatedAt = now,
        });

        foreach (var m in SampleLibrary.Markups)
            db.Markups.Add(new MarkupEntity { Id = Guid.CreateVersion7(), ProjectId = DemoProjectId, Name = m.Name, Percent = m.Percent, SortOrder = m.SortOrder });

        await db.SaveChangesAsync(ct);

        // Rules were inserted with explicit ids; move the identity past them.
        await db.Database.ExecuteSqlRawAsync(
            "SELECT setval(pg_get_serial_sequence('mapping_rules', 'id'), (SELECT MAX(id) FROM mapping_rules))", ct);
    }
}
