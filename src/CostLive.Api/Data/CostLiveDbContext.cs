using Microsoft.EntityFrameworkCore;

namespace CostLive.Api.Data;

public sealed class CostLiveDbContext(DbContextOptions<CostLiveDbContext> options) : DbContext(options)
{
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<User> Users => Set<User>();
    public DbSet<LocationFactor> LocationFactors => Set<LocationFactor>();
    public DbSet<CostLibrary> CostLibraries => Set<CostLibrary>();
    public DbSet<CostItemEntity> CostItems => Set<CostItemEntity>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<MarkupEntity> Markups => Set<MarkupEntity>();
    public DbSet<MappingRuleEntity> MappingRules => Set<MappingRuleEntity>();
    public DbSet<ModelEntity> Models => Set<ModelEntity>();
    public DbSet<ElementEntity> Elements => Set<ElementEntity>();
    public DbSet<ChangeEvent> ChangeEvents => Set<ChangeEvent>();
    public DbSet<EstimateSnapshot> EstimateSnapshots => Set<EstimateSnapshot>();
    public DbSet<AuditLogEntry> AuditLog => Set<AuditLogEntry>();
    public DbSet<CostLibraryVersion> CostLibraryVersions => Set<CostLibraryVersion>();
    public DbSet<RateImport> RateImports => Set<RateImport>();
    public DbSet<EstimateMilestone> EstimateMilestones => Set<EstimateMilestone>();
    public DbSet<Benchmark> Benchmarks => Set<Benchmark>();
    public DbSet<CostIndexValue> CostIndexValues => Set<CostIndexValue>();
    public DbSet<OrganizationMember> OrganizationMembers => Set<OrganizationMember>();
    public DbSet<Invite> Invites => Set<Invite>();
    public DbSet<DeviceToken> DeviceTokens => Set<DeviceToken>();
    public DbSet<ShareLink> ShareLinks => Set<ShareLink>();
    public DbSet<ProjectComment> ProjectComments => Set<ProjectComment>();
    public DbSet<RateProposal> RateProposals => Set<RateProposal>();
    public DbSet<ProjectRateOverride> ProjectRateOverrides => Set<ProjectRateOverride>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        // Spec 03 §1: money numeric(14,2), rates numeric(12,4), percents/factors numeric(6,4).
        b.Entity<Organization>(e =>
        {
            e.ToTable("organizations");
            e.HasIndex(x => x.Slug).IsUnique();
        });

        b.Entity<User>(e =>
        {
            e.ToTable("users");
            e.HasIndex(x => x.Email).IsUnique();
            e.HasIndex(x => x.IdpSubject).IsUnique();
            e.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
        });

        // M11 accounts and sharing (spec 03).
        b.Entity<OrganizationMember>(e =>
        {
            e.ToTable("organization_members", t => t.HasCheckConstraint("ck_organization_members_role", "role IN ('owner', 'architect', 'viewer')"));
            e.HasKey(x => new { x.OrganizationId, x.UserId });
            e.HasIndex(x => x.UserId);
            e.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Invite>(e =>
        {
            e.ToTable("invites", t => t.HasCheckConstraint("ck_invites_role", "role IN ('owner', 'architect', 'viewer')"));
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => new { x.OrganizationId, x.Email });
            e.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.AcceptedBy).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<DeviceToken>(e =>
        {
            e.ToTable("device_tokens");
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => x.OrganizationId);
            e.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<ShareLink>(e =>
        {
            e.ToTable("share_links");
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => x.ProjectId);
            e.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<ProjectComment>(e =>
        {
            e.ToTable("project_comments", t => t.HasCheckConstraint("ck_project_comments_target", "target_kind IN ('project', 'division', 'line')"));
            e.HasIndex(x => new { x.ProjectId, x.CreatedAt });
            e.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.AuthorUserId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<ShareLink>().WithMany().HasForeignKey(x => x.ShareLinkId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<RateProposal>(e =>
        {
            e.ToTable("rate_proposals", t => t.HasCheckConstraint("ck_rate_proposals_status", "status IN ('pending', 'accepted', 'rejected')"));
            e.HasIndex(x => new { x.ProjectId, x.CreatedAt });
            e.Property(x => x.CurrentRate).HasPrecision(12, 4);
            e.Property(x => x.ProposedRate).HasPrecision(12, 4);
            e.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.AuthorUserId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.DecidedBy).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<ShareLink>().WithMany().HasForeignKey(x => x.ShareLinkId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<ProjectRateOverride>(e =>
        {
            e.ToTable("project_rate_overrides");
            e.HasIndex(x => new { x.ProjectId, x.CostItemCode }).IsUnique();
            e.Property(x => x.Rate).HasPrecision(12, 4);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<RateProposal>().WithMany().HasForeignKey(x => x.SourceProposalId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<LocationFactor>(e =>
        {
            e.ToTable("location_factors");
            e.HasIndex(x => x.RegionCode).IsUnique();
            e.Property(x => x.Factor).HasPrecision(6, 4);
            e.Property(x => x.LaborFactor).HasPrecision(6, 4);
            e.Property(x => x.LaborShare).HasPrecision(6, 4);
            e.Property(x => x.Coverage).HasPrecision(6, 3);
        });

        b.Entity<CostIndexValue>(e =>
        {
            e.ToTable("cost_index_values");
            e.HasKey(x => new { x.SeriesId, x.Period });
            e.Property(x => x.Value).HasPrecision(12, 4);
        });

        b.Entity<CostLibrary>(e =>
        {
            e.ToTable("cost_libraries");
            e.Property(x => x.Currency).HasColumnType("char(3)").HasDefaultValue("USD");
            e.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
            e.HasMany(x => x.Items).WithOne().HasForeignKey(x => x.CostLibraryId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<CostLibrary>().WithMany().HasForeignKey(x => x.BasedOnLibraryId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<CostLibraryVersion>(e =>
        {
            e.ToTable("cost_library_versions");
            e.HasIndex(x => new { x.CostLibraryId, x.Version }).IsUnique();
            e.HasOne(x => x.CostLibrary).WithMany().HasForeignKey(x => x.CostLibraryId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy);
        });

        b.Entity<CostItemEntity>(e =>
        {
            e.ToTable("cost_items");
            e.HasIndex(x => new { x.CostLibraryVersionId, x.Code }).IsUnique();
            e.HasIndex(x => x.CostLibraryId);
            e.HasOne<CostLibraryVersion>().WithMany().HasForeignKey(x => x.CostLibraryVersionId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Rate).HasPrecision(12, 4);
            e.Property(x => x.WasteFactor).HasPrecision(6, 4).HasDefaultValue(0m);
            e.Property(x => x.CarbonFactor).HasPrecision(12, 4);
        });

        b.Entity<Project>(e =>
        {
            e.ToTable("projects", t => t.HasCheckConstraint("ck_projects_escalation_basis", "escalation_basis IN ('flat', 'market')"));
            e.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
            e.HasOne(x => x.CostLibrary).WithMany().HasForeignKey(x => x.CostLibraryId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.LocationFactor).WithMany().HasForeignKey(x => x.LocationFactorId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.CostLibraryVersion).WithMany().HasForeignKey(x => x.CostLibraryVersionId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.EscalationRate).HasPrecision(6, 4);
            e.Property(x => x.Budget).HasPrecision(14, 2);
            e.Property(x => x.DesignStage).HasDefaultValue("SchematicDesign");
            e.Property(x => x.EscalationBasis).HasDefaultValue("flat");
            // Default for existing rows; the sentinel makes EF always send the value, so an explicit 0 is kept.
            e.Property(x => x.BudgetNearPercent).HasPrecision(6, 4).HasDefaultValue(0.03m).HasSentinel(-1m);
            e.Property(x => x.CurrentRevision).HasDefaultValue(0L);
        });

        b.Entity<MarkupEntity>(e =>
        {
            e.ToTable("markups");
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Percent).HasPrecision(6, 4);
        });

        b.Entity<MappingRuleEntity>(e =>
        {
            e.ToTable("mapping_rules", t =>
            {
                t.HasCheckConstraint("ck_mapping_rules_param_pair", "(param_key IS NULL) = (param_value IS NULL)");
                t.HasCheckConstraint("ck_mapping_rules_layer_function", "layer_function IS NULL OR material_contains IS NOT NULL");
                t.HasCheckConstraint("ck_mapping_rules_room_finish", "room_finish IS NULL OR room_finish IN ('Floor', 'Wall', 'Ceiling', 'Base')");
            });
            e.Property(x => x.Id).UseIdentityByDefaultColumn();
            e.HasIndex(x => new { x.OrganizationId, x.CostLibraryId });
            e.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<CostLibrary>().WithMany().HasForeignKey(x => x.CostLibraryId);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy);
        });

        b.Entity<ModelEntity>(e =>
        {
            e.ToTable("models", t => t.HasCheckConstraint("ck_models_host", "host IN ('Revit', 'Rhino')"));
            e.HasIndex(x => new { x.ProjectId, x.ModelKey }).IsUnique();
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.LastSequence).HasDefaultValue(0L);
            e.Property(x => x.Host).HasDefaultValue(CostLive.Contracts.ConnectorHosts.Revit);
        });

        b.Entity<ElementEntity>(e =>
        {
            e.ToTable("elements");
            e.HasKey(x => new { x.ModelId, x.Key });
            e.HasIndex(x => x.ProjectId);
            e.HasIndex(x => new { x.ProjectId, x.Category, x.TypeName });
            e.HasOne<ModelEntity>().WithMany().HasForeignKey(x => x.ModelId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Params).HasColumnType("jsonb");
            e.Property(x => x.Layers).HasColumnType("jsonb");
        });

        b.Entity<ChangeEvent>(e =>
        {
            e.ToTable("change_events");
            e.Property(x => x.Id).UseIdentityByDefaultColumn();
            e.HasIndex(x => new { x.ProjectId, x.At }).IsDescending(false, true);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<ModelEntity>().WithMany().HasForeignKey(x => x.ModelId).OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.DeltaCost).HasPrecision(14, 2);
            e.Property(x => x.TotalAfter).HasPrecision(14, 2);
        });

        b.Entity<EstimateSnapshot>(e =>
        {
            e.ToTable("estimate_snapshots");
            e.Property(x => x.Id).UseIdentityByDefaultColumn();
            e.HasIndex(x => new { x.ProjectId, x.ComputedAt }).IsDescending(false, true);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.DirectCost).HasPrecision(14, 2);
            e.Property(x => x.TotalCost).HasPrecision(14, 2);
            e.Property(x => x.CostPerSf).HasPrecision(14, 2);
            e.Property(x => x.Payload).HasColumnType("jsonb");
        });

        b.Entity<RateImport>(e =>
        {
            e.ToTable("rate_imports");
            e.HasIndex(x => new { x.OrganizationId, x.CreatedAt });
            e.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
            e.HasOne<CostLibrary>().WithMany().HasForeignKey(x => x.CostLibraryId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<CostLibraryVersion>().WithMany().HasForeignKey(x => x.CommittedVersionId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy);
            e.Property(x => x.Payload).HasColumnType("jsonb");
        });

        b.Entity<EstimateMilestone>(e =>
        {
            e.ToTable("estimate_milestones");
            e.HasIndex(x => new { x.ProjectId, x.FrozenAt });
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<CostLibraryVersion>().WithMany().HasForeignKey(x => x.CostLibraryVersionId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.FrozenBy);
            e.Property(x => x.TotalCost).HasPrecision(14, 2);
            e.Property(x => x.CostPerSf).HasPrecision(14, 2);
            e.Property(x => x.Payload).HasColumnType("jsonb");
        });

        b.Entity<Benchmark>(e =>
        {
            e.ToTable("benchmarks");
            e.HasIndex(x => x.BuildingType).IsUnique();
            e.Property(x => x.LowPerSf).HasPrecision(14, 2);
            e.Property(x => x.MedianPerSf).HasPrecision(14, 2);
            e.Property(x => x.HighPerSf).HasPrecision(14, 2);
            e.HasData(SampleBenchmarks.All);
        });

        b.Entity<AuditLogEntry>(e =>
        {
            e.ToTable("audit_log");
            e.Property(x => x.Id).UseIdentityByDefaultColumn();
            e.Property(x => x.Before).HasColumnType("jsonb");
            e.Property(x => x.After).HasColumnType("jsonb");
        });
    }
}
