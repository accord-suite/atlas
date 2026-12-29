using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accord.Infrastructure.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class ComponentCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "component_type_id",
                table: "nodes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "environment_name",
                table: "nodes",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "fit_id",
                table: "nodes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "lifecycle_option_id",
                table: "nodes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "management_id",
                table: "nodes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "solution_type_id",
                table: "nodes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "technical_contact",
                table: "nodes",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "component_options",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    group = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    behavior = table.Column<short>(type: "smallint", nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_component_options", x => x.id);
                    table.CheckConstraint("ck_component_options_behavior", "COALESCE((\"group\" = 'kind' AND behavior BETWEEN 1 AND 6) OR (\"group\" = 'environment' AND behavior BETWEEN 1 AND 4) OR (\"group\" = 'lifecycle' AND behavior BETWEEN 0 AND 3) OR (\"group\" IN ('component_type', 'management', 'solution_type', 'fit') AND behavior IS NULL), false)");
                    table.CheckConstraint("ck_component_options_group", "\"group\" IN ('kind', 'environment', 'component_type', 'management', 'solution_type', 'lifecycle', 'fit')");
                    table.CheckConstraint("ck_component_options_name", "length(trim(name)) > 0");
                });

            migrationBuilder.CreateIndex(
                name: "IX_nodes_component_type_id",
                table: "nodes",
                column: "component_type_id");

            migrationBuilder.CreateIndex(
                name: "IX_nodes_fit_id",
                table: "nodes",
                column: "fit_id");

            migrationBuilder.CreateIndex(
                name: "IX_nodes_lifecycle_option_id",
                table: "nodes",
                column: "lifecycle_option_id");

            migrationBuilder.CreateIndex(
                name: "IX_nodes_management_id",
                table: "nodes",
                column: "management_id");

            migrationBuilder.CreateIndex(
                name: "IX_nodes_solution_type_id",
                table: "nodes",
                column: "solution_type_id");

            migrationBuilder.CreateIndex(
                name: "IX_component_options_group_name",
                table: "component_options",
                columns: new[] { "group", "name" },
                unique: true);

            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX "IX_component_options_normalized_name"
                    ON component_options ("group", lower(btrim(name)));
                CREATE UNIQUE INDEX "IX_component_options_fixed_behavior"
                    ON component_options ("group", behavior)
                    WHERE "group" IN ('kind', 'environment');
                INSERT INTO component_options (id, "group", name, behavior, sort_order, is_active)
                SELECT CASE WHEN value."group" = 'lifecycle' AND value.name = 'Mature'
                    THEN '019b0000-0000-7000-8000-000000000001'::uuid ELSE gen_random_uuid() END,
                    value."group", value.name, value.behavior, value.sort_order, true
                FROM (VALUES
                    ('kind', 'Technology component', 1, 1),
                    ('kind', 'User application', 2, 2),
                    ('kind', 'Automated process', 3, 3),
                    ('kind', 'Manual process', 4, 4),
                    ('kind', 'Business service', 5, 5),
                    ('kind', 'Business capability', 6, 6),
                    ('environment', 'Production', 1, 1),
                    ('environment', 'Staging', 2, 2),
                    ('environment', 'Test', 3, 3),
                    ('environment', 'Development', 4, 4),
                    ('component_type', 'Web Application', NULL, 1),
                    ('component_type', 'Desktop Application', NULL, 2),
                    ('component_type', 'Mobile Application', NULL, 3),
                    ('component_type', 'Server', NULL, 4),
                    ('component_type', 'ETL - Automated', NULL, 5),
                    ('component_type', 'Background System', NULL, 6),
                    ('component_type', 'Web API', NULL, 7),
                    ('component_type', 'Network', NULL, 8),
                    ('component_type', 'Database', NULL, 9),
                    ('component_type', 'File Share', NULL, 10),
                    ('component_type', 'Certificate', NULL, 11),
                    ('component_type', 'ETL - Manual with Tooling', NULL, 12),
                    ('component_type', 'ETL - Manual', NULL, 13),
                    ('component_type', 'App Catalogue', NULL, 14),
                    ('component_type', 'Web Server (IIS)', NULL, 15),
                    ('component_type', 'Web Server (Apache)', NULL, 16),
                    ('component_type', 'SFTP Server', NULL, 17),
                    ('component_type', 'SaaS Cloud Host', NULL, 18),
                    ('component_type', 'Application User', NULL, 19),
                    ('management', 'Managed', NULL, 1),
                    ('management', 'Unmanaged', NULL, 2),
                    ('management', 'Unknown', NULL, 3),
                    ('solution_type', 'Vendor Software', NULL, 1),
                    ('solution_type', 'Customized Vendor Software', NULL, 2),
                    ('solution_type', 'In-House Software', NULL, 3),
                    ('solution_type', 'Batch Script', NULL, 4),
                    ('lifecycle', 'Pre-Release', 0, 1),
                    ('lifecycle', 'Growth', 1, 2),
                    ('lifecycle', 'Mature', 1, 3),
                    ('lifecycle', 'Deprecated', 2, 4),
                    ('lifecycle', 'End of Life', 3, 5),
                    ('fit', 'Good Fit', NULL, 1),
                    ('fit', 'OK Fit', NULL, 2),
                    ('fit', 'Poor Fit', NULL, 3)
                ) AS value("group", name, behavior, sort_order);
                UPDATE nodes node SET lifecycle_option_id = option.id
                FROM component_options option
                WHERE option."group" = 'lifecycle' AND option.name =
                    CASE node.lifecycle_stage
                        WHEN 0 THEN 'Pre-Release' WHEN 1 THEN 'Mature'
                        WHEN 2 THEN 'Deprecated' WHEN 3 THEN 'End of Life'
                    END;
                UPDATE nodes node SET management_id = option.id
                FROM application_profiles profile, component_options option
                WHERE profile.node_id = node.id AND option."group" = 'management'
                    AND option.name = CASE WHEN profile.is_centrally_managed THEN 'Managed' ELSE 'Unknown' END;
                UPDATE nodes node SET fit_id = option.id
                FROM application_profiles profile, component_options option
                WHERE profile.node_id = node.id AND option."group" = 'fit'
                    AND lower(btrim(option.name)) = lower(btrim(profile.technical_fit));
                """);

            migrationBuilder.AddForeignKey(
                name: "FK_nodes_component_options_component_type_id",
                table: "nodes",
                column: "component_type_id",
                principalTable: "component_options",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_nodes_component_options_fit_id",
                table: "nodes",
                column: "fit_id",
                principalTable: "component_options",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_nodes_component_options_lifecycle_option_id",
                table: "nodes",
                column: "lifecycle_option_id",
                principalTable: "component_options",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_nodes_component_options_management_id",
                table: "nodes",
                column: "management_id",
                principalTable: "component_options",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_nodes_component_options_solution_type_id",
                table: "nodes",
                column: "solution_type_id",
                principalTable: "component_options",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP INDEX "IX_component_options_normalized_name";
                DROP INDEX "IX_component_options_fixed_behavior";
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_nodes_component_options_component_type_id",
                table: "nodes");

            migrationBuilder.DropForeignKey(
                name: "FK_nodes_component_options_fit_id",
                table: "nodes");

            migrationBuilder.DropForeignKey(
                name: "FK_nodes_component_options_lifecycle_option_id",
                table: "nodes");

            migrationBuilder.DropForeignKey(
                name: "FK_nodes_component_options_management_id",
                table: "nodes");

            migrationBuilder.DropForeignKey(
                name: "FK_nodes_component_options_solution_type_id",
                table: "nodes");

            migrationBuilder.DropTable(
                name: "component_options");

            migrationBuilder.DropIndex(
                name: "IX_nodes_component_type_id",
                table: "nodes");

            migrationBuilder.DropIndex(
                name: "IX_nodes_fit_id",
                table: "nodes");

            migrationBuilder.DropIndex(
                name: "IX_nodes_lifecycle_option_id",
                table: "nodes");

            migrationBuilder.DropIndex(
                name: "IX_nodes_management_id",
                table: "nodes");

            migrationBuilder.DropIndex(
                name: "IX_nodes_solution_type_id",
                table: "nodes");

            migrationBuilder.DropColumn(
                name: "component_type_id",
                table: "nodes");

            migrationBuilder.DropColumn(
                name: "environment_name",
                table: "nodes");

            migrationBuilder.DropColumn(
                name: "fit_id",
                table: "nodes");

            migrationBuilder.DropColumn(
                name: "lifecycle_option_id",
                table: "nodes");

            migrationBuilder.DropColumn(
                name: "management_id",
                table: "nodes");

            migrationBuilder.DropColumn(
                name: "solution_type_id",
                table: "nodes");

            migrationBuilder.DropColumn(
                name: "technical_contact",
                table: "nodes");
        }
    }
}
