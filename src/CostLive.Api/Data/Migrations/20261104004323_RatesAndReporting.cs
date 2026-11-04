using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace CostLive.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class RatesAndReporting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_cost_items_cost_library_id_code",
                table: "cost_items");

            migrationBuilder.AddColumn<Guid>(
                name: "cost_library_version_id",
                table: "projects",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<DateOnly>(
                name: "escalation_midpoint",
                table: "projects",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "escalation_rate",
                table: "projects",
                type: "numeric(6,4)",
                precision: 6,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "based_on_library_id",
                table: "cost_libraries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "cost_library_version_id",
                table: "cost_items",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateTable(
                name: "benchmarks",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    building_type = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    low_per_sf = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    median_per_sf = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    high_per_sf = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    is_sample = table.Column<bool>(type: "boolean", nullable: false),
                    source_note = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_benchmarks", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "cost_library_versions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cost_library_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    cost_index_date = table.Column<DateOnly>(type: "date", nullable: false),
                    source_note = table.Column<string>(type: "text", nullable: false),
                    is_sample = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cost_library_versions", x => x.id);
                    table.ForeignKey(
                        name: "fk_cost_library_versions_cost_libraries_cost_library_id",
                        column: x => x.cost_library_id,
                        principalTable: "cost_libraries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_cost_library_versions_users_created_by",
                        column: x => x.created_by,
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "estimate_milestones",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    stage = table.Column<string>(type: "text", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    total_cost = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    cost_per_sf = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    cost_library_version_id = table.Column<Guid>(type: "uuid", nullable: true),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    frozen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    frozen_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_estimate_milestones", x => x.id);
                    table.ForeignKey(
                        name: "fk_estimate_milestones_cost_library_versions_cost_library_vers",
                        column: x => x.cost_library_version_id,
                        principalTable: "cost_library_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_estimate_milestones_projects_project_id",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_estimate_milestones_users_frozen_by",
                        column: x => x.frozen_by,
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "rate_imports",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cost_library_id = table.Column<Guid>(type: "uuid", nullable: false),
                    base_version_id = table.Column<Guid>(type: "uuid", nullable: true),
                    file_name = table.Column<string>(type: "text", nullable: false),
                    mode = table.Column<string>(type: "text", nullable: false),
                    cost_index_date = table.Column<DateOnly>(type: "date", nullable: false),
                    source_note = table.Column<string>(type: "text", nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    committed_version_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rate_imports", x => x.id);
                    table.ForeignKey(
                        name: "fk_rate_imports_cost_libraries_cost_library_id",
                        column: x => x.cost_library_id,
                        principalTable: "cost_libraries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_rate_imports_cost_library_versions_committed_version_id",
                        column: x => x.committed_version_id,
                        principalTable: "cost_library_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_rate_imports_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_rate_imports_users_created_by",
                        column: x => x.created_by,
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.InsertData(
                table: "benchmarks",
                columns: new[] { "id", "building_type", "high_per_sf", "is_sample", "low_per_sf", "median_per_sf", "name", "source_note" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-0000000f0001"), "office", 380m, true, 210m, 280m, "Office", "SAMPLE: illustrative national $/SF ranges for the prototype, not from any licensed source" },
                    { new Guid("00000000-0000-0000-0000-0000000f0002"), "mixed-use", 340m, true, 200m, 255m, "Mixed-use", "SAMPLE: illustrative national $/SF ranges for the prototype, not from any licensed source" },
                    { new Guid("00000000-0000-0000-0000-0000000f0003"), "multifamily", 300m, true, 170m, 225m, "Multifamily residential", "SAMPLE: illustrative national $/SF ranges for the prototype, not from any licensed source" },
                    { new Guid("00000000-0000-0000-0000-0000000f0004"), "retail", 260m, true, 140m, 190m, "Retail", "SAMPLE: illustrative national $/SF ranges for the prototype, not from any licensed source" },
                    { new Guid("00000000-0000-0000-0000-0000000f0005"), "k12-school", 420m, true, 260m, 320m, "K-12 school", "SAMPLE: illustrative national $/SF ranges for the prototype, not from any licensed source" },
                    { new Guid("00000000-0000-0000-0000-0000000f0006"), "higher-ed", 560m, true, 320m, 420m, "Higher education", "SAMPLE: illustrative national $/SF ranges for the prototype, not from any licensed source" },
                    { new Guid("00000000-0000-0000-0000-0000000f0007"), "healthcare", 850m, true, 450m, 600m, "Healthcare", "SAMPLE: illustrative national $/SF ranges for the prototype, not from any licensed source" },
                    { new Guid("00000000-0000-0000-0000-0000000f0008"), "laboratory", 950m, true, 500m, 680m, "Laboratory", "SAMPLE: illustrative national $/SF ranges for the prototype, not from any licensed source" },
                    { new Guid("00000000-0000-0000-0000-0000000f0009"), "hotel", 450m, true, 250m, 330m, "Hotel", "SAMPLE: illustrative national $/SF ranges for the prototype, not from any licensed source" },
                    { new Guid("00000000-0000-0000-0000-0000000f000a"), "warehouse", 180m, true, 90m, 130m, "Warehouse", "SAMPLE: illustrative national $/SF ranges for the prototype, not from any licensed source" },
                    { new Guid("00000000-0000-0000-0000-0000000f000b"), "civic", 520m, true, 300m, 400m, "Civic and cultural", "SAMPLE: illustrative national $/SF ranges for the prototype, not from any licensed source" }
                });

            // --- Existing data (spec 03 §4) -------------------------------------------------------------------------
            // Every library becomes version 1 of itself; items and projects point at it. The SAMPLE library's v1 has
            // the fixed id DbSeeder uses. A fresh database has no rows here and DbSeeder writes the same data.
            migrationBuilder.Sql("""
                INSERT INTO cost_library_versions (id, cost_library_id, version, cost_index_date, source_note, is_sample, created_at, created_by)
                SELECT CASE WHEN l.id = '00000000-0000-0000-0000-00000000c001' THEN '00000000-0000-0000-0000-00000000c101'::uuid ELSE gen_random_uuid() END,
                       l.id, 1,
                       CASE WHEN l.id = '00000000-0000-0000-0000-00000000c001' THEN DATE '2026-01-01' ELSE (l.created_at AT TIME ZONE 'UTC')::date END,
                       CASE WHEN l.is_sample THEN 'SAMPLE: illustrative rates (spec 02 appendix A), not from any licensed source'
                            ELSE 'Version 1 (existing items when versioning was added)' END,
                       l.is_sample, l.created_at, NULL
                FROM cost_libraries l;

                UPDATE cost_items i SET cost_library_version_id = v.id
                FROM cost_library_versions v WHERE v.cost_library_id = i.cost_library_id;

                UPDATE projects p SET cost_library_version_id = v.id
                FROM cost_library_versions v WHERE v.cost_library_id = p.cost_library_id;

                ALTER TABLE cost_items ALTER COLUMN cost_library_version_id DROP DEFAULT;
                ALTER TABLE projects ALTER COLUMN cost_library_version_id DROP DEFAULT;
                """);

            migrationBuilder.CreateIndex(
                name: "ix_projects_cost_library_version_id",
                table: "projects",
                column: "cost_library_version_id");

            migrationBuilder.CreateIndex(
                name: "ix_cost_libraries_based_on_library_id",
                table: "cost_libraries",
                column: "based_on_library_id");

            migrationBuilder.CreateIndex(
                name: "ix_cost_items_cost_library_id",
                table: "cost_items",
                column: "cost_library_id");

            migrationBuilder.CreateIndex(
                name: "ix_cost_items_cost_library_version_id_code",
                table: "cost_items",
                columns: new[] { "cost_library_version_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_benchmarks_building_type",
                table: "benchmarks",
                column: "building_type",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cost_library_versions_cost_library_id_version",
                table: "cost_library_versions",
                columns: new[] { "cost_library_id", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cost_library_versions_created_by",
                table: "cost_library_versions",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_estimate_milestones_cost_library_version_id",
                table: "estimate_milestones",
                column: "cost_library_version_id");

            migrationBuilder.CreateIndex(
                name: "ix_estimate_milestones_frozen_by",
                table: "estimate_milestones",
                column: "frozen_by");

            migrationBuilder.CreateIndex(
                name: "ix_estimate_milestones_project_id_frozen_at",
                table: "estimate_milestones",
                columns: new[] { "project_id", "frozen_at" });

            migrationBuilder.CreateIndex(
                name: "ix_rate_imports_committed_version_id",
                table: "rate_imports",
                column: "committed_version_id");

            migrationBuilder.CreateIndex(
                name: "ix_rate_imports_cost_library_id",
                table: "rate_imports",
                column: "cost_library_id");

            migrationBuilder.CreateIndex(
                name: "ix_rate_imports_created_by",
                table: "rate_imports",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_rate_imports_organization_id_created_at",
                table: "rate_imports",
                columns: new[] { "organization_id", "created_at" });

            migrationBuilder.AddForeignKey(
                name: "fk_cost_items_cost_library_versions_cost_library_version_id",
                table: "cost_items",
                column: "cost_library_version_id",
                principalTable: "cost_library_versions",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "fk_cost_libraries_cost_libraries_based_on_library_id",
                table: "cost_libraries",
                column: "based_on_library_id",
                principalTable: "cost_libraries",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_projects_cost_library_versions_cost_library_version_id",
                table: "projects",
                column: "cost_library_version_id",
                principalTable: "cost_library_versions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_cost_items_cost_library_versions_cost_library_version_id",
                table: "cost_items");

            migrationBuilder.DropForeignKey(
                name: "fk_cost_libraries_cost_libraries_based_on_library_id",
                table: "cost_libraries");

            migrationBuilder.DropForeignKey(
                name: "fk_projects_cost_library_versions_cost_library_version_id",
                table: "projects");

            migrationBuilder.DropTable(
                name: "benchmarks");

            migrationBuilder.DropTable(
                name: "estimate_milestones");

            migrationBuilder.DropTable(
                name: "rate_imports");

            migrationBuilder.DropTable(
                name: "cost_library_versions");

            migrationBuilder.DropIndex(
                name: "ix_projects_cost_library_version_id",
                table: "projects");

            migrationBuilder.DropIndex(
                name: "ix_cost_libraries_based_on_library_id",
                table: "cost_libraries");

            migrationBuilder.DropIndex(
                name: "ix_cost_items_cost_library_id",
                table: "cost_items");

            migrationBuilder.DropIndex(
                name: "ix_cost_items_cost_library_version_id_code",
                table: "cost_items");

            migrationBuilder.DropColumn(
                name: "cost_library_version_id",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "escalation_midpoint",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "escalation_rate",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "based_on_library_id",
                table: "cost_libraries");

            migrationBuilder.DropColumn(
                name: "cost_library_version_id",
                table: "cost_items");

            migrationBuilder.CreateIndex(
                name: "ix_cost_items_cost_library_id_code",
                table: "cost_items",
                columns: new[] { "cost_library_id", "code" },
                unique: true);
        }
    }
}
