using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accord.Infrastructure.Demo.Migrations
{
    /// <inheritdoc />
    public partial class InitialDemo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "demo_nodes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    layer = table.Column<int>(type: "integer", nullable: false),
                    is_database = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_demo_nodes", x => x.id);
                    table.CheckConstraint("ck_demo_nodes_layer", "layer BETWEEN 1 AND 3");
                });

            migrationBuilder.CreateTable(
                name: "demo_schema_version",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_demo_schema_version", x => x.id);
                    table.CheckConstraint("ck_demo_schema_version_id", "id = 1");
                    table.CheckConstraint("ck_demo_schema_version_positive", "version > 0");
                });

            migrationBuilder.CreateTable(
                name: "demo_settings",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    outage_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_demo_settings", x => x.id);
                    table.CheckConstraint("ck_demo_settings_id", "id = 1");
                });

            migrationBuilder.CreateTable(
                name: "demo_dependencies",
                columns: table => new
                {
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    severity = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_demo_dependencies", x => new { x.source_id, x.target_id });
                    table.CheckConstraint("ck_demo_dependencies_self", "source_id <> target_id");
                    table.CheckConstraint("ck_demo_dependencies_severity", "severity IN ('Hard', 'Soft')");
                    table.ForeignKey(
                        name: "FK_demo_dependencies_demo_nodes_source_id",
                        column: x => x.source_id,
                        principalTable: "demo_nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_demo_dependencies_demo_nodes_target_id",
                        column: x => x.target_id,
                        principalTable: "demo_nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "demo_node_group_permissions",
                columns: table => new
                {
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    group_key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    access_level = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_demo_node_group_permissions", x => new { x.node_id, x.group_key });
                    table.CheckConstraint("ck_demo_group_access", "access_level BETWEEN 1 AND 4");
                    table.CheckConstraint("ck_demo_group_key", "group_key = 'partners'");
                    table.ForeignKey(
                        name: "FK_demo_node_group_permissions_demo_nodes_node_id",
                        column: x => x.node_id,
                        principalTable: "demo_nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "demo_outages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    severity = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    resolved_by = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_demo_outages", x => x.id);
                    table.CheckConstraint("ck_demo_outages_resolution", "(resolved_at IS NULL) = (resolved_by IS NULL)");
                    table.CheckConstraint("ck_demo_outages_severity", "severity IN ('Degraded', 'Outage')");
                    table.CheckConstraint("ck_demo_outages_title", "length(trim(title)) > 0");
                    table.ForeignKey(
                        name: "FK_demo_outages_demo_nodes_node_id",
                        column: x => x.node_id,
                        principalTable: "demo_nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "demo_incident_updates",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    incident_id = table.Column<Guid>(type: "uuid", nullable: false),
                    message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_demo_incident_updates", x => x.id);
                    table.CheckConstraint("ck_demo_incident_update_message", "length(trim(message)) > 0");
                    table.ForeignKey(
                        name: "FK_demo_incident_updates_demo_outages_incident_id",
                        column: x => x.incident_id,
                        principalTable: "demo_outages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_demo_dependencies_target_id",
                table: "demo_dependencies",
                column: "target_id");

            migrationBuilder.CreateIndex(
                name: "demo_incident_updates_timeline_idx",
                table: "demo_incident_updates",
                columns: new[] { "incident_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "demo_nodes_database_idx",
                table: "demo_nodes",
                column: "is_database",
                unique: true,
                filter: "is_database");

            migrationBuilder.Sql("CREATE UNIQUE INDEX demo_nodes_name_idx ON demo_nodes (lower(name));");

            migrationBuilder.CreateIndex(
                name: "demo_outages_active_idx",
                table: "demo_outages",
                column: "node_id",
                filter: "resolved_at IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "demo_dependencies");

            migrationBuilder.DropTable(
                name: "demo_incident_updates");

            migrationBuilder.DropTable(
                name: "demo_node_group_permissions");

            migrationBuilder.DropTable(
                name: "demo_schema_version");

            migrationBuilder.DropTable(
                name: "demo_settings");

            migrationBuilder.DropTable(
                name: "demo_outages");

            migrationBuilder.DropTable(
                name: "demo_nodes");
        }
    }
}
