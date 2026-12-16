using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CostLive.Api.Data.Migrations
{
    /// <summary>LP4: metro location factors, public index values, project escalation basis (spec 03, spec 12 §5.1 v1).</summary>
    public partial class MarketData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "escalation_basis",
                table: "projects",
                type: "text",
                nullable: false,
                defaultValue: "flat");

            migrationBuilder.AddColumn<string>(
                name: "basis",
                table: "location_factors",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "coverage",
                table: "location_factors",
                type: "numeric(6,3)",
                precision: 6,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "labor_factor",
                table: "location_factors",
                type: "numeric(6,4)",
                precision: 6,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "labor_share",
                table: "location_factors",
                type: "numeric(6,4)",
                precision: 6,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "source_note",
                table: "location_factors",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "state",
                table: "location_factors",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "cost_index_values",
                columns: table => new
                {
                    series_id = table.Column<string>(type: "text", nullable: false),
                    period = table.Column<DateOnly>(type: "date", nullable: false),
                    value = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cost_index_values", x => new { x.series_id, x.period });
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_projects_escalation_basis",
                table: "projects",
                sql: "escalation_basis IN ('flat', 'market')");

            // Reference data, same in fresh and existing databases (spec 03 MarketData).
            migrationBuilder.Sql(LocationFactorsSql);
            migrationBuilder.Sql(IndexValuesSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM location_factors WHERE region_code LIKE 'US-CBSA-%';");

            migrationBuilder.DropTable(
                name: "cost_index_values");

            migrationBuilder.DropCheckConstraint(
                name: "ck_projects_escalation_basis",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "escalation_basis",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "basis",
                table: "location_factors");

            migrationBuilder.DropColumn(
                name: "coverage",
                table: "location_factors");

            migrationBuilder.DropColumn(
                name: "labor_factor",
                table: "location_factors");

            migrationBuilder.DropColumn(
                name: "labor_share",
                table: "location_factors");

            migrationBuilder.DropColumn(
                name: "source_note",
                table: "location_factors");

            migrationBuilder.DropColumn(
                name: "state",
                table: "location_factors");
        }
    }
}
