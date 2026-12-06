using CostLive.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CostLive.Api.Data.Migrations
{
    /// <summary>
    /// M19 residential wood frame SAMPLE data (spec 02 appendices A and B: items B1010.20 … C1010.30, rules 80–92).
    /// Data only, so the model snapshot is unchanged. Existing databases only: a fresh database is empty here and
    /// DbSeeder fills it from SampleLibrary. Frozen copy as of M19.
    /// </summary>
    [DbContext(typeof(CostLiveDbContext))]
    [Migration("20261206230000_WoodFrameSamples")]
    public partial class WoodFrameSamples : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
            INSERT INTO cost_items (id, cost_library_id, cost_library_version_id, code, uniformat, description, unit, rate,
                                    waste_factor, carbon_factor, notes)
            SELECT gen_random_uuid(), '00000000-0000-0000-0000-00000000c001', '00000000-0000-0000-0000-00000000c101',
                   v.code, v.uniformat, v.description, v.unit, v.rate, v.waste, v.carbon, 'SAMPLE'
            FROM (VALUES
                ('B1010.20', 'B1010', 'Floor framing, wood I-joists with 3/4 in subfloor', 'SF', 14.5000, 0.0800, 2.4000),
                ('B1010.45', 'B1010', 'Wood column, glulam or heavy timber post', 'LF', 68.0000, 0.0500, 2.0000),
                ('B1010.55', 'B1010', 'Wood beam, glulam', 'LF', 92.0000, 0.0500, 3.5000),
                ('B2010.80', 'B2010', 'Exterior wall, 2x6 wood studs, sheathing, batt insulation, board-and-batten siding', 'SF', 36.0000, 0.0800, 4.5000),
                ('B2010.85', 'B2010', 'Exterior wall, natural stone veneer on backup', 'SF', 68.0000, 0.0800, 18.0000),
                ('B2020.40', 'B2020', 'Window, aluminum-clad wood, residential', 'EA', 1950.0000, 0.0000, 110.0000),
                ('B2020.45', 'B2020', 'Window, picture, aluminum-clad wood, large', 'EA', 4200.0000, 0.0000, 240.0000),
                ('B2030.20', 'B2030', 'Exterior door, wood entry', 'EA', 6500.0000, 0.0000, 180.0000),
                ('B2030.30', 'B2030', 'Garage door, insulated sectional', 'EA', 4800.0000, 0.0000, 320.0000),
                ('B2030.40', 'B2030', 'Exterior door, sliding glass, multi-panel', 'EA', 9500.0000, 0.0000, 410.0000),
                ('B3010.25', 'B3010', 'Roof, standing seam metal on wood rafters and sheathing', 'SF', 34.0000, 0.0800, 11.0000),
                ('B3010.30', 'B3010', 'Roof, architectural asphalt shingles on wood trusses', 'SF', 17.0000, 0.0800, 7.0000),
                ('C1010.30', 'C1010', 'Partition, gypsum on 2x4 wood studs', 'SF', 9.5000, 0.0800, 1.5000)
            ) AS v(code, uniformat, description, unit, rate, waste, carbon)
            WHERE EXISTS (SELECT 1 FROM cost_library_versions WHERE id = '00000000-0000-0000-0000-00000000c101')
            ON CONFLICT DO NOTHING;
            """);

            migrationBuilder.Sql("""
            INSERT INTO mapping_rules (organization_id, project_id, cost_library_id, category, type_name_contains, family_name_contains,
                                       param_key, param_value, quantity_source, cost_item_code, priority, created_at)
            SELECT '00000000-0000-0000-0000-00000000d001', NULL, '00000000-0000-0000-0000-00000000c001', v.category, v.type_contains,
                   v.family_contains, v.param_key, v.param_value, v.quantity_source, v.code, 100, now()
            FROM (VALUES
                (80, 'OST_Walls', 'Stone', NULL, NULL, NULL, 'Area', 'B2010.85'),
                (81, 'OST_Walls', NULL, 'Wood', 'Function', 'Exterior', 'Area', 'B2010.80'),
                (82, 'OST_Walls', NULL, 'Wood', 'Function', 'Interior', 'Area', 'C1010.30'),
                (83, 'OST_Floors', NULL, 'Wood', NULL, NULL, 'Area', 'B1010.20'),
                (84, 'OST_StructuralColumns', NULL, 'Wood', NULL, NULL, 'Length', 'B1010.45'),
                (85, 'OST_StructuralFraming', NULL, 'Wood', NULL, NULL, 'Length', 'B1010.55'),
                (86, 'OST_Roofs', 'Metal', 'Wood', NULL, NULL, 'Area', 'B3010.25'),
                (87, 'OST_Roofs', 'Shingle', NULL, NULL, NULL, 'Area', 'B3010.30'),
                (88, 'OST_Windows', 'Picture', NULL, NULL, NULL, 'Count', 'B2020.45'),
                (89, 'OST_Windows', 'Clad', NULL, NULL, NULL, 'Count', 'B2020.40'),
                (90, 'OST_Doors', 'Entry', NULL, NULL, NULL, 'Count', 'B2030.20'),
                (91, 'OST_Doors', 'Garage', NULL, NULL, NULL, 'Count', 'B2030.30'),
                (92, 'OST_Doors', 'Sliding', NULL, NULL, NULL, 'Count', 'B2030.40')
            ) AS v(sample_id, category, type_contains, family_contains, param_key, param_value, quantity_source, code)
            WHERE EXISTS (SELECT 1 FROM organizations WHERE id = '00000000-0000-0000-0000-00000000d001')
              AND EXISTS (SELECT 1 FROM cost_libraries WHERE id = '00000000-0000-0000-0000-00000000c001')
              AND NOT EXISTS (SELECT 1 FROM mapping_rules r
                               WHERE r.organization_id = '00000000-0000-0000-0000-00000000d001' AND r.project_id IS NULL
                                 AND r.category = v.category AND r.cost_item_code = v.code)
            ORDER BY v.sample_id;
            """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
            DELETE FROM mapping_rules
             WHERE organization_id = '00000000-0000-0000-0000-00000000d001' AND project_id IS NULL
               AND cost_item_code IN ('B2010.85', 'B2010.80', 'C1010.30', 'B1010.20', 'B1010.45', 'B1010.55', 'B3010.25',
                                      'B3010.30', 'B2020.45', 'B2020.40', 'B2030.20', 'B2030.30', 'B2030.40');
            DELETE FROM cost_items
             WHERE cost_library_version_id = '00000000-0000-0000-0000-00000000c101'
               AND code IN ('B2010.85', 'B2010.80', 'C1010.30', 'B1010.20', 'B1010.45', 'B1010.55', 'B3010.25',
                            'B3010.30', 'B2020.45', 'B2020.40', 'B2030.20', 'B2030.30', 'B2030.40');
            """);
        }
    }
}
