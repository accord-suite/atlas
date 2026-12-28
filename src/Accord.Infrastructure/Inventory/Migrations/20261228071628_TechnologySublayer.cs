using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accord.Infrastructure.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class TechnologySublayer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<short>(
                name: "technology_sublayer",
                table: "component_profiles",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_component_profiles_technology_sublayer",
                table: "component_profiles",
                sql: "technology_sublayer IS NULL OR technology_sublayer BETWEEN 1 AND 2");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_component_profiles_technology_sublayer",
                table: "component_profiles");

            migrationBuilder.DropColumn(
                name: "technology_sublayer",
                table: "component_profiles");
        }
    }
}
