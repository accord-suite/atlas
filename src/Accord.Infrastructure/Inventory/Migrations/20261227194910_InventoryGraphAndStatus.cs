using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accord.Infrastructure.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class InventoryGraphAndStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dependency_edges",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    edge_severity = table.Column<short>(type: "smallint", nullable: false),
                    approval_status = table.Column<short>(type: "smallint", nullable: false),
                    notes = table.Column<string>(type: "text", nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    relationship_type = table.Column<short>(type: "smallint", nullable: false),
                    request_direction = table.Column<short>(type: "smallint", nullable: false),
                    network_protocol = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    network_port = table.Column<int>(type: "integer", nullable: true),
                    ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ended_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dependency_edges", x => x.id);
                    table.CheckConstraint("ck_dependency_edges_approval", "approval_status BETWEEN 0 AND 2");
                    table.CheckConstraint("ck_dependency_edges_direction", "request_direction BETWEEN 0 AND 3");
                    table.CheckConstraint("ck_dependency_edges_nodes", "source_node_id <> target_node_id");
                    table.CheckConstraint("ck_dependency_edges_port", "network_port IS NULL OR network_port BETWEEN 1 AND 65535");
                    table.CheckConstraint("ck_dependency_edges_relationship", "relationship_type BETWEEN 1 AND 2");
                    table.CheckConstraint("ck_dependency_edges_severity", "edge_severity BETWEEN 1 AND 2");
                    table.ForeignKey(
                        name: "FK_dependency_edges_nodes_source_node_id",
                        column: x => x.source_node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dependency_edges_nodes_target_node_id",
                        column: x => x.target_node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dependency_edges_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dependency_edges_users_ended_by_user_id",
                        column: x => x.ended_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "node_statuses",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    status_source = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_effective = table.Column<bool>(type: "boolean", nullable: false),
                    effective_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    effective_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_node_statuses", x => x.id);
                    table.CheckConstraint("ck_node_statuses_effective_source", "NOT is_effective OR status_source = 'Effective'");
                    table.CheckConstraint("ck_node_statuses_source_type", "length(trim(status_source)) > 0");
                    table.CheckConstraint("ck_node_statuses_status", "status BETWEEN 0 AND 2");
                    table.ForeignKey(
                        name: "FK_node_statuses_nodes_node_id",
                        column: x => x.node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_dependency_edges_active_endpoints",
                table: "dependency_edges",
                columns: new[] { "source_node_id", "target_node_id", "relationship_type" },
                unique: true,
                filter: "ended_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_dependency_edges_created_by_user_id",
                table: "dependency_edges",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_dependency_edges_ended_by_user_id",
                table: "dependency_edges",
                column: "ended_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_dependency_edges_source_node_id",
                table: "dependency_edges",
                column: "source_node_id",
                filter: "ended_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_dependency_edges_target_node_id",
                table: "dependency_edges",
                column: "target_node_id",
                filter: "ended_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_node_statuses_node_id",
                table: "node_statuses",
                column: "node_id",
                unique: true,
                filter: "is_effective AND effective_to IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_node_statuses_node_id_effective_from",
                table: "node_statuses",
                columns: new[] { "node_id", "effective_from" });

            migrationBuilder.CreateIndex(
                name: "IX_node_statuses_node_id_status_source_source_id",
                table: "node_statuses",
                columns: new[] { "node_id", "status_source", "source_id" },
                unique: true,
                filter: "NOT is_effective AND effective_to IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dependency_edges");

            migrationBuilder.DropTable(
                name: "node_statuses");
        }
    }
}
