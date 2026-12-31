using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accord.Infrastructure.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class InventoryReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "needs_approval",
                table: "nodes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "actor_role",
                table: "inventory_audit_records",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            // Only upgrade the existing demo set. Empty databases are seeded by the initializer.
            migrationBuilder.Sql("""
                INSERT INTO users (id, display_name, external_subject_id)
                SELECT '20000000-0000-0000-0000-000000000005', 'Impersonated IT analyst', 'analyst'
                WHERE EXISTS (SELECT 1 FROM users WHERE id = '20000000-0000-0000-0000-000000000001'
                    AND external_subject_id = 'admin' AND deleted_at IS NULL)
                  AND NOT EXISTS (SELECT 1 FROM users WHERE external_subject_id = 'analyst'
                    OR id = '20000000-0000-0000-0000-000000000005');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "needs_approval",
                table: "nodes");

            migrationBuilder.DropColumn(
                name: "actor_role",
                table: "inventory_audit_records");
        }
    }
}
