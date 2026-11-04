using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CostLive.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class EstimateDepth : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "budget_near_percent",
                table: "projects",
                type: "numeric(6,4)",
                precision: 6,
                scale: 4,
                nullable: false,
                defaultValue: 0.03m);

            migrationBuilder.AddColumn<string>(
                name: "design_stage",
                table: "projects",
                type: "text",
                nullable: false,
                defaultValue: "SchematicDesign");

            migrationBuilder.AddColumn<string>(
                name: "layer_function",
                table: "mapping_rules",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "material_contains",
                table: "mapping_rules",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "room_finish",
                table: "mapping_rules",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "design_option_set",
                table: "elements",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "layers",
                table: "elements",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "carbon_factor",
                table: "cost_items",
                type: "numeric(12,4)",
                precision: 12,
                scale: 4,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_mapping_rules_layer_function",
                table: "mapping_rules",
                sql: "layer_function IS NULL OR material_contains IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_mapping_rules_room_finish",
                table: "mapping_rules",
                sql: "room_finish IS NULL OR room_finish IN ('Floor', 'Wall', 'Ceiling', 'Base')");

            // --- SAMPLE reference data (spec 03 §4) -----------------------------------------------------------
            // Existing databases only: on a fresh database these tables are empty here and DbSeeder fills them
            // from SampleLibrary after migrations run. Frozen copy of spec 02 appendices A and B as of M9.
            migrationBuilder.Sql("""
            UPDATE cost_items SET carbon_factor = 260.0000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'A1010.10';
            UPDATE cost_items SET carbon_factor = 4.0000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'A1030.10';
            UPDATE cost_items SET carbon_factor = 7.0000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'B1010.10';
            UPDATE cost_items SET carbon_factor = 320.0000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'B1010.30';
            UPDATE cost_items SET carbon_factor = 30.0000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'B1010.40';
            UPDATE cost_items SET carbon_factor = 28.0000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'B1010.50';
            UPDATE cost_items SET carbon_factor = 300.0000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'B1010.60';
            UPDATE cost_items SET carbon_factor = 18.0000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'B2010.10';
            UPDATE cost_items SET carbon_factor = 9.0000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'B2010.20';
            UPDATE cost_items SET carbon_factor = 14.0000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'B2010.30';
            UPDATE cost_items SET carbon_factor = 12.0000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'B2010.40';
            UPDATE cost_items SET carbon_factor = 180.0000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'B2020.10';
            UPDATE cost_items SET carbon_factor = 30.0000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'B2020.20';
            UPDATE cost_items SET carbon_factor = 420.0000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'B2020.30';
            UPDATE cost_items SET carbon_factor = 350.0000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'B2030.10';
            UPDATE cost_items SET carbon_factor = 6.0000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'B3010.10';
            UPDATE cost_items SET carbon_factor = 9.0000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'B3010.20';
            UPDATE cost_items SET carbon_factor = 3.2000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'C1010.10';
            UPDATE cost_items SET carbon_factor = 8.0000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'C1010.20';
            UPDATE cost_items SET carbon_factor = 75.0000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'C1020.10';
            UPDATE cost_items SET carbon_factor = 140.0000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'C1020.20';
            UPDATE cost_items SET carbon_factor = 2500.0000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'C2010.10';
            UPDATE cost_items SET carbon_factor = 12.0000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'C2010.20';
            UPDATE cost_items SET carbon_factor = 1.6000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'C3030.10';
            UPDATE cost_items SET carbon_factor = 2.2000 WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'C3030.20';
            UPDATE cost_items SET rate = 9.0000, description = 'Plumbing allowance (piping and equipment; fixtures priced separately)'
             WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'D20.ALW' AND rate = 14.0000;
            """);

            migrationBuilder.Sql("""
            INSERT INTO cost_items (id, cost_library_id, code, uniformat, description, unit, rate, waste_factor, carbon_factor, notes)
            SELECT gen_random_uuid(), '00000000-0000-0000-0000-00000000c001', v.code, v.uniformat, v.description, v.unit, v.rate, v.waste, v.carbon, 'SAMPLE'
            FROM (VALUES
                ('A1030.11', 'A1030', 'Slab on grade concrete, cast-in-place', 'CY', 600.0000, 0.0300, 240.0000),
                ('A1030.12', 'A1030', 'Vapor retarder under slab', 'SF', 0.8500, 0.0500, 0.1500),
                ('B1010.11', 'B1010', 'Elevated slab concrete, formed and reinforced', 'CY', 875.0000, 0.0300, 300.0000),
                ('B1010.12', 'B1010', 'Composite floor deck, steel', 'SF', 5.2500, 0.0300, 3.6000),
                ('B1020.10', 'B1020', 'Roof deck, steel', 'SF', 4.5000, 0.0300, 3.2000),
                ('B2010.11', 'B2010', 'Cast-in-place concrete wall', 'CY', 950.0000, 0.0300, 290.0000),
                ('B2010.21', 'B2010', 'CMU backup wall, 8 in', 'SF', 14.0000, 0.0500, 7.5000),
                ('B2010.31', 'B2010', 'Brick veneer, 4 in', 'SF', 20.0000, 0.0500, 5.0000),
                ('B2010.41', 'B2010', 'Metal panel cladding, insulated', 'SF', 26.0000, 0.0500, 6.5000),
                ('B2010.51', 'B2010', 'Rigid insulation, wall, 2 in', 'SF', 3.7500, 0.0500, 1.8000),
                ('B2010.61', 'B2010', 'Air and vapor barrier, fluid-applied', 'SF', 2.2500, 0.0500, 0.4000),
                ('B2010.71', 'B2010', 'Metal stud framing, exterior wall, 6 in', 'SF', 6.5000, 0.0500, 1.6000),
                ('B2010.72', 'B2010', 'Gypsum board, exterior wall inside face', 'SF', 3.2500, 0.0800, 0.9000),
                ('B2010.73', 'B2010', 'Mineral wool batt insulation, exterior wall', 'SF', 1.9000, 0.0500, 0.7000),
                ('B2020.21', 'B2020', 'Curtain wall panel, glazed', 'SF', 52.0000, 0.0200, 22.0000),
                ('B2020.22', 'B2020', 'Curtain wall panel, spandrel', 'SF', 38.0000, 0.0200, 14.0000),
                ('B2020.23', 'B2020', 'Curtain wall mullion, aluminum', 'LF', 42.0000, 0.0200, 9.0000),
                ('B2020.24', 'B2020', 'Curtain wall perimeter, anchors and sealant', 'SF', 14.0000, 0.0200, 1.5000),
                ('B2020.29', 'B2020', 'Curtain wall panel, generic', 'SF', 45.0000, 0.0200, NULL),
                ('B3010.11', 'B3010', 'Roof membrane, TPO', 'SF', 7.5000, 0.0500, 1.2000),
                ('B3010.21', 'B3010', 'Roof panels, standing seam metal', 'SF', 15.0000, 0.0500, 6.0000),
                ('B3010.51', 'B3010', 'Roof insulation, rigid polyiso', 'SF', 4.2500, 0.0500, 2.0000),
                ('C1010.11', 'C1010', 'Metal stud framing, partition', 'SF', 5.0000, 0.0500, 1.2000),
                ('C1010.12', 'C1010', 'Gypsum board, partition face', 'SF', 3.2500, 0.0800, 0.9000),
                ('C1010.13', 'C1010', 'Mineral wool batt insulation, partition', 'SF', 1.7500, 0.0500, 0.6000),
                ('C1010.21', 'C1010', 'CMU partition, 8 in', 'SF', 22.0000, 0.0500, 7.5000),
                ('C3010.10', 'C3010', 'Paint, walls, two coats', 'SF', 1.6000, 0.0000, 0.1500),
                ('C3010.20', 'C3010', 'Ceramic wall tile', 'SF', 18.0000, 0.0800, 2.8000),
                ('C3020.10', 'C3020', 'Carpet tile', 'SF', 6.5000, 0.0500, 2.6000),
                ('C3020.20', 'C3020', 'Porcelain floor tile', 'SF', 16.0000, 0.0800, 3.1000),
                ('C3020.30', 'C3020', 'Luxury vinyl tile', 'SF', 7.2500, 0.0500, 1.9000),
                ('C3020.40', 'C3020', 'Sealed concrete floor', 'SF', 1.7500, 0.0000, 0.1000),
                ('C3020.50', 'C3020', 'Rubber base, 4 in', 'LF', 4.2500, 0.0500, 0.4000),
                ('C3020.60', 'C3020', 'Porcelain tile base', 'LF', 14.0000, 0.0800, 0.8000),
                ('C3030.30', 'C3030', 'Paint, exposed ceiling structure', 'SF', 2.1000, 0.0000, 0.2000),
                ('D2010.10', 'D2010', 'Water closet, wall-hung', 'EA', 1650.0000, 0.0000, 95.0000),
                ('D2010.20', 'D2010', 'Lavatory, countertop', 'EA', 1100.0000, 0.0000, 60.0000),
                ('D2010.30', 'D2010', 'Sink, stainless steel', 'EA', 1350.0000, 0.0000, 70.0000),
                ('D2010.90', 'D2010', 'Plumbing fixture, generic', 'EA', 1200.0000, 0.0000, NULL),
                ('E1090.10', 'E1090', 'Specialty equipment, generic', 'EA', 4500.0000, 0.0000, NULL),
                ('E2010.10', 'E2010', 'Casework, base cabinet', 'EA', 1650.0000, 0.0000, 110.0000),
                ('E2010.20', 'E2010', 'Casework, upper cabinet', 'EA', 950.0000, 0.0000, 60.0000),
                ('E2010.90', 'E2010', 'Casework, generic', 'EA', 1200.0000, 0.0000, NULL),
                ('G1010.10', 'G1010', 'Site grading, fine grade', 'SF', 1.2500, 0.0000, 0.3000),
                ('G2040.10', 'G2040', 'Site furnishings, bicycle rack', 'EA', 1800.0000, 0.0000, 120.0000)
            ) AS v(code, uniformat, description, unit, rate, waste, carbon)
            WHERE EXISTS (SELECT 1 FROM cost_libraries WHERE id = '00000000-0000-0000-0000-00000000c001')
            ON CONFLICT (cost_library_id, code) DO NOTHING;
            """);

            // Curtain wall hosts now price only the perimeter: panels and mullions are priced separately (spec 02 appendix B rule 1).
            migrationBuilder.Sql("""
            UPDATE mapping_rules SET cost_item_code = 'B2020.24'
             WHERE id = 1 AND organization_id = '00000000-0000-0000-0000-00000000d001' AND project_id IS NULL AND cost_item_code = 'B2020.20';
            """);

            // New firm-wide rules for Demo Firm, inserted in sample-id order so the identity keeps their tie-break order.
            migrationBuilder.Sql("""
            INSERT INTO mapping_rules (organization_id, project_id, cost_library_id, category, type_name_contains, family_name_contains,
                                       param_key, param_value, material_contains, layer_function, room_finish, quantity_source,
                                       cost_item_code, priority, created_at)
            SELECT '00000000-0000-0000-0000-00000000d001', NULL, '00000000-0000-0000-0000-00000000c001', v.category, v.type_contains, v.family_contains, v.param_key, v.param_value,
                   v.material_contains, v.layer_function, v.room_finish, v.quantity_source, v.code, v.priority, now()
            FROM (VALUES
                (30, 'OST_Walls', NULL, NULL, NULL, NULL, 'Brick', NULL, NULL, 'Area', 'B2010.31', 100),
                (31, 'OST_Walls', NULL, NULL, NULL, NULL, 'Metal Panel', NULL, NULL, 'Area', 'B2010.41', 100),
                (32, 'OST_Walls', NULL, NULL, NULL, NULL, 'Air Barrier', NULL, NULL, 'Area', 'B2010.61', 100),
                (33, 'OST_Walls', NULL, NULL, NULL, NULL, 'Vapor', NULL, NULL, 'Area', 'B2010.61', 100),
                (34, 'OST_Walls', NULL, NULL, NULL, NULL, 'Rigid', NULL, NULL, 'Area', 'B2010.51', 100),
                (35, 'OST_Walls', NULL, NULL, 'Function', 'Exterior', 'Masonry Units', NULL, NULL, 'Area', 'B2010.21', 100),
                (36, 'OST_Walls', NULL, NULL, 'Function', 'Interior', 'Masonry Units', NULL, NULL, 'Area', 'C1010.21', 100),
                (37, 'OST_Walls', NULL, NULL, 'Function', 'Exterior', 'Stud', NULL, NULL, 'Area', 'B2010.71', 100),
                (38, 'OST_Walls', NULL, NULL, 'Function', 'Interior', 'Stud', NULL, NULL, 'Area', 'C1010.11', 100),
                (39, 'OST_Walls', NULL, NULL, 'Function', 'Exterior', 'Gypsum', NULL, NULL, 'Area', 'B2010.72', 100),
                (40, 'OST_Walls', NULL, NULL, 'Function', 'Interior', 'Gypsum', NULL, NULL, 'Area', 'C1010.12', 100),
                (41, 'OST_Walls', NULL, NULL, 'Function', 'Exterior', 'Mineral Wool', NULL, NULL, 'Area', 'B2010.73', 100),
                (42, 'OST_Walls', NULL, NULL, 'Function', 'Interior', 'Mineral Wool', NULL, NULL, 'Area', 'C1010.13', 100),
                (43, 'OST_Walls', NULL, NULL, NULL, NULL, 'Cast-in-Place', NULL, NULL, 'Volume', 'B2010.11', 100),
                (44, 'OST_Floors', 'Slab on Grade', NULL, NULL, NULL, 'Cast-in-Place', NULL, NULL, 'Volume', 'A1030.11', 100),
                (45, 'OST_Floors', NULL, NULL, NULL, NULL, 'Cast-in-Place', NULL, NULL, 'Volume', 'B1010.11', 100),
                (46, 'OST_Floors', NULL, NULL, NULL, NULL, 'Vapor', NULL, NULL, 'Area', 'A1030.12', 100),
                (47, 'OST_Floors', NULL, NULL, NULL, NULL, 'Deck', NULL, NULL, 'Area', 'B1010.12', 100),
                (48, 'OST_Roofs', NULL, NULL, NULL, NULL, 'TPO', NULL, NULL, 'Area', 'B3010.11', 100),
                (49, 'OST_Roofs', NULL, NULL, NULL, NULL, 'Standing Seam', NULL, NULL, 'Area', 'B3010.21', 100),
                (50, 'OST_Roofs', NULL, NULL, NULL, NULL, 'Rigid', NULL, NULL, 'Area', 'B3010.51', 100),
                (51, 'OST_Roofs', NULL, NULL, NULL, NULL, 'Deck', NULL, NULL, 'Area', 'B1020.10', 100),
                (52, 'OST_Roofs', NULL, NULL, NULL, NULL, 'Cast-in-Place', NULL, NULL, 'Volume', 'B1010.11', 100),
                (53, 'OST_CurtainWallPanels', 'Glazed', NULL, NULL, NULL, NULL, NULL, NULL, 'Area', 'B2020.21', 100),
                (54, 'OST_CurtainWallPanels', 'Spandrel', NULL, NULL, NULL, NULL, NULL, NULL, 'Area', 'B2020.22', 100),
                (55, 'OST_CurtainWallPanels', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 'Area', 'B2020.29', 10),
                (56, 'OST_CurtainWallMullions', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 'Length', 'B2020.23', 10),
                (57, 'OST_Casework', 'Base', NULL, NULL, NULL, NULL, NULL, NULL, 'Count', 'E2010.10', 100),
                (58, 'OST_Casework', 'Upper', NULL, NULL, NULL, NULL, NULL, NULL, 'Count', 'E2010.20', 100),
                (59, 'OST_Casework', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 'Count', 'E2010.90', 10),
                (60, 'OST_PlumbingFixtures', NULL, 'Toilet', NULL, NULL, NULL, NULL, NULL, 'Count', 'D2010.10', 100),
                (61, 'OST_PlumbingFixtures', NULL, 'Lavatory', NULL, NULL, NULL, NULL, NULL, 'Count', 'D2010.20', 100),
                (62, 'OST_PlumbingFixtures', NULL, 'Sink', NULL, NULL, NULL, NULL, NULL, 'Count', 'D2010.30', 100),
                (63, 'OST_PlumbingFixtures', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 'Count', 'D2010.90', 10),
                (64, 'OST_SpecialityEquipment', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 'Count', 'E1090.10', 10),
                (65, 'OST_Toposolid', NULL, NULL, NULL, NULL, NULL, NULL, NULL, 'Area', 'G1010.10', 10),
                (66, 'OST_Rooms', NULL, NULL, NULL, NULL, 'Carpet', NULL, 'Floor', 'Area', 'C3020.10', 100),
                (67, 'OST_Rooms', NULL, NULL, NULL, NULL, 'Porcelain', NULL, 'Floor', 'Area', 'C3020.20', 100),
                (68, 'OST_Rooms', NULL, NULL, NULL, NULL, 'LVT', NULL, 'Floor', 'Area', 'C3020.30', 100),
                (69, 'OST_Rooms', NULL, NULL, NULL, NULL, 'Vinyl', NULL, 'Floor', 'Area', 'C3020.30', 100),
                (70, 'OST_Rooms', NULL, NULL, NULL, NULL, 'Sealed Concrete', NULL, 'Floor', 'Area', 'C3020.40', 100),
                (71, 'OST_Rooms', NULL, NULL, NULL, NULL, 'Paint', NULL, 'Wall', 'Area', 'C3010.10', 100),
                (72, 'OST_Rooms', NULL, NULL, NULL, NULL, 'Tile', NULL, 'Wall', 'Area', 'C3010.20', 100),
                (73, 'OST_Rooms', NULL, NULL, NULL, NULL, 'Rubber', NULL, 'Base', 'Length', 'C3020.50', 100),
                (74, 'OST_Rooms', NULL, NULL, NULL, NULL, 'Tile', NULL, 'Base', 'Length', 'C3020.60', 100),
                (75, 'OST_Rooms', NULL, NULL, NULL, NULL, 'Paint', NULL, 'Ceiling', 'Area', 'C3030.30', 100)
            ) AS v(sample_id, category, type_contains, family_contains, param_key, param_value, material_contains, layer_function,
                   room_finish, quantity_source, code, priority)
            WHERE EXISTS (SELECT 1 FROM organizations WHERE id = '00000000-0000-0000-0000-00000000d001')
              AND EXISTS (SELECT 1 FROM cost_libraries WHERE id = '00000000-0000-0000-0000-00000000c001')
            ORDER BY v.sample_id;
            """);

            // The M9 Demo Building prices at ≈ $9.90M: move the seeded budget so the base model is Under again (spec 03 §3).
            migrationBuilder.Sql("""
            UPDATE projects SET budget = 10500000.00 WHERE id = '00000000-0000-0000-0000-00000000b001' AND budget = 9800000.00;
            """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

            migrationBuilder.Sql("""
            UPDATE projects SET budget = 9800000.00 WHERE id = '00000000-0000-0000-0000-00000000b001' AND budget = 10500000.00;
            DELETE FROM mapping_rules
             WHERE organization_id = '00000000-0000-0000-0000-00000000d001' AND project_id IS NULL
               AND (material_contains IS NOT NULL OR room_finish IS NOT NULL
                    OR category IN ('OST_CurtainWallPanels', 'OST_CurtainWallMullions', 'OST_Casework', 'OST_PlumbingFixtures',
                                    'OST_SpecialityEquipment', 'OST_Toposolid'));
            UPDATE mapping_rules SET cost_item_code = 'B2020.20'
             WHERE id = 1 AND organization_id = '00000000-0000-0000-0000-00000000d001' AND project_id IS NULL AND cost_item_code = 'B2020.24';
            DELETE FROM cost_items WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code IN ('A1030.11', 'A1030.12', 'B1010.11', 'B1010.12', 'B1020.10', 'B2010.11', 'B2010.21', 'B2010.31', 'B2010.41', 'B2010.51', 'B2010.61', 'B2010.71', 'B2010.72', 'B2010.73', 'B2020.21', 'B2020.22', 'B2020.23', 'B2020.24', 'B2020.29', 'B3010.11', 'B3010.21', 'B3010.51', 'C1010.11', 'C1010.12', 'C1010.13', 'C1010.21', 'C3010.10', 'C3010.20', 'C3020.10', 'C3020.20', 'C3020.30', 'C3020.40', 'C3020.50', 'C3020.60', 'C3030.30', 'D2010.10', 'D2010.20', 'D2010.30', 'D2010.90', 'E1090.10', 'E2010.10', 'E2010.20', 'E2010.90', 'G1010.10', 'G2040.10');
            UPDATE cost_items SET rate = 14.0000, description = 'Plumbing allowance'
             WHERE cost_library_id = '00000000-0000-0000-0000-00000000c001' AND code = 'D20.ALW' AND rate = 9.0000;
            """);

            migrationBuilder.DropCheckConstraint(
                name: "ck_mapping_rules_layer_function",
                table: "mapping_rules");

            migrationBuilder.DropCheckConstraint(
                name: "ck_mapping_rules_room_finish",
                table: "mapping_rules");

            migrationBuilder.DropColumn(
                name: "budget_near_percent",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "design_stage",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "layer_function",
                table: "mapping_rules");

            migrationBuilder.DropColumn(
                name: "material_contains",
                table: "mapping_rules");

            migrationBuilder.DropColumn(
                name: "room_finish",
                table: "mapping_rules");

            migrationBuilder.DropColumn(
                name: "design_option_set",
                table: "elements");

            migrationBuilder.DropColumn(
                name: "layers",
                table: "elements");

            migrationBuilder.DropColumn(
                name: "carbon_factor",
                table: "cost_items");
        }
    }
}
