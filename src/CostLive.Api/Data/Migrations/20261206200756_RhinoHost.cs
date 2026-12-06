using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CostLive.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class RhinoHost : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "design_stage_set_by_user",
                table: "projects",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "host",
                table: "models",
                type: "text",
                nullable: false,
                defaultValue: "Revit");

            migrationBuilder.AddCheckConstraint(
                name: "ck_models_host",
                table: "models",
                sql: "host IN ('Revit', 'Rhino')");

            // A stage other than the default can only have come from a user (PATCH), so Concept never replaces it.
            migrationBuilder.Sql("""
            UPDATE projects SET design_stage_set_by_user = true WHERE design_stage <> 'SchematicDesign';
            """);

            // --- SAMPLE reference data (spec 03 §4) -----------------------------------------------------------
            // Existing databases only: a fresh database is empty here and DbSeeder fills it from SampleLibrary.
            // Frozen copy of spec 02 appendix B rules 76–79 as of M19; they reuse existing SAMPLE items.
            migrationBuilder.Sql("""
            INSERT INTO mapping_rules (organization_id, project_id, cost_library_id, category, type_name_contains, quantity_source,
                                       cost_item_code, priority, created_at)
            SELECT '00000000-0000-0000-0000-00000000d001', NULL, '00000000-0000-0000-0000-00000000c001', v.category, v.type_contains,
                   'Area', v.code, 100, now()
            FROM (VALUES
                (76, 'OST_Floors', 'Mass slab', 'B1010.10'),
                (77, 'OST_Walls', 'Mass facade', 'B2010.90'),
                (78, 'OST_CurtainWallPanels', 'Mass glazing', 'B2020.20'),
                (79, 'OST_Roofs', 'Mass roof', 'B3010.10')
            ) AS v(sample_id, category, type_contains, code)
            WHERE EXISTS (SELECT 1 FROM organizations WHERE id = '00000000-0000-0000-0000-00000000d001')
              AND EXISTS (SELECT 1 FROM cost_libraries WHERE id = '00000000-0000-0000-0000-00000000c001')
              AND NOT EXISTS (SELECT 1 FROM mapping_rules r
                               WHERE r.organization_id = '00000000-0000-0000-0000-00000000d001' AND r.project_id IS NULL
                                 AND r.category = v.category AND r.type_name_contains = v.type_contains)
            ORDER BY v.sample_id;
            """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
            DELETE FROM mapping_rules
             WHERE organization_id = '00000000-0000-0000-0000-00000000d001' AND project_id IS NULL AND priority = 100
               AND (category, type_name_contains, cost_item_code) IN (('OST_Floors', 'Mass slab', 'B1010.10'),
                    ('OST_Walls', 'Mass facade', 'B2010.90'), ('OST_CurtainWallPanels', 'Mass glazing', 'B2020.20'),
                    ('OST_Roofs', 'Mass roof', 'B3010.10'));
            """);

            migrationBuilder.DropCheckConstraint(
                name: "ck_models_host",
                table: "models");

            migrationBuilder.DropColumn(
                name: "design_stage_set_by_user",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "host",
                table: "models");
        }
    }
}
