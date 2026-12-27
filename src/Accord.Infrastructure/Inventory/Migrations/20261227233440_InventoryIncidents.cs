using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accord.Infrastructure.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class InventoryIncidents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dispatch_control_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    aggregate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dispatch_control_records", x => x.id);
                    table.CheckConstraint("ck_dispatch_control_records_event_type", "length(trim(event_type)) > 0");
                });

            migrationBuilder.CreateTable(
                name: "outages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    outage_type = table.Column<short>(type: "smallint", nullable: false),
                    severity = table.Column<short>(type: "smallint", nullable: false),
                    frequency = table.Column<short>(type: "smallint", nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    resolved_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outages", x => x.id);
                    table.CheckConstraint("ck_outages_frequency", "frequency BETWEEN 1 AND 3");
                    table.CheckConstraint("ck_outages_severity", "severity BETWEEN 1 AND 3");
                    table.CheckConstraint("ck_outages_title", "length(trim(title)) > 0");
                    table.CheckConstraint("ck_outages_type", "outage_type BETWEEN 1 AND 2");
                    table.CheckConstraint("ck_outages_window", "ends_at IS NULL OR ends_at > starts_at");
                    table.ForeignKey(
                        name: "FK_outages_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outages_users_deleted_by_user_id",
                        column: x => x.deleted_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outages_users_resolved_by_user_id",
                        column: x => x.resolved_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "outage_components",
                columns: table => new
                {
                    outage_id = table.Column<Guid>(type: "uuid", nullable: false),
                    node_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outage_components", x => new { x.outage_id, x.node_id });
                    table.ForeignKey(
                        name: "FK_outage_components_nodes_node_id",
                        column: x => x.node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outage_components_outages_outage_id",
                        column: x => x.outage_id,
                        principalTable: "outages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "outage_health_check_requests",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    outage_id = table.Column<Guid>(type: "uuid", nullable: false),
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outage_health_check_requests", x => x.id);
                    table.ForeignKey(
                        name: "FK_outage_health_check_requests_nodes_node_id",
                        column: x => x.node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outage_health_check_requests_outages_outage_id",
                        column: x => x.outage_id,
                        principalTable: "outages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outage_health_check_requests_users_requested_by_user_id",
                        column: x => x.requested_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "outage_impact_snapshots",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    outage_id = table.Column<Guid>(type: "uuid", nullable: false),
                    root_node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    impacted_node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    hop_distance = table.Column<int>(type: "integer", nullable: false),
                    is_not_actually_affected = table.Column<bool>(type: "boolean", nullable: false),
                    corrected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    corrected_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outage_impact_snapshots", x => x.id);
                    table.CheckConstraint("ck_outage_impact_snapshots_hop", "hop_distance >= 0");
                    table.CheckConstraint("ck_outage_impact_snapshots_status", "status BETWEEN 0 AND 2");
                    table.ForeignKey(
                        name: "FK_outage_impact_snapshots_nodes_impacted_node_id",
                        column: x => x.impacted_node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outage_impact_snapshots_nodes_root_node_id",
                        column: x => x.root_node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outage_impact_snapshots_outages_outage_id",
                        column: x => x.outage_id,
                        principalTable: "outages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outage_impact_snapshots_users_corrected_by_user_id",
                        column: x => x.corrected_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "outage_updates",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    outage_id = table.Column<Guid>(type: "uuid", nullable: false),
                    message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outage_updates", x => x.id);
                    table.CheckConstraint("ck_outage_updates_message", "length(trim(message)) > 0");
                    table.ForeignKey(
                        name: "FK_outage_updates_outages_outage_id",
                        column: x => x.outage_id,
                        principalTable: "outages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outage_updates_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "outage_health_check_responses",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    responded_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    result = table.Column<short>(type: "smallint", nullable: false),
                    comments = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    responded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outage_health_check_responses", x => x.id);
                    table.CheckConstraint("ck_outage_health_check_responses_comments", "comments IS NULL OR length(comments) <= 2000");
                    table.CheckConstraint("ck_outage_health_check_responses_result", "result BETWEEN 1 AND 2");
                    table.ForeignKey(
                        name: "FK_outage_health_check_responses_outage_health_check_requests_~",
                        column: x => x.request_id,
                        principalTable: "outage_health_check_requests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outage_health_check_responses_users_responded_by_user_id",
                        column: x => x.responded_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_dispatch_control_records_created_at_id",
                table: "dispatch_control_records",
                columns: new[] { "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_outage_components_node_id",
                table: "outage_components",
                column: "node_id");

            migrationBuilder.CreateIndex(
                name: "IX_outage_health_check_requests_node_id",
                table: "outage_health_check_requests",
                column: "node_id");

            migrationBuilder.CreateIndex(
                name: "IX_outage_health_check_requests_outage_id_node_id",
                table: "outage_health_check_requests",
                columns: new[] { "outage_id", "node_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_outage_health_check_requests_requested_by_user_id",
                table: "outage_health_check_requests",
                column: "requested_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_outage_health_check_responses_request_id_responded_by_user_~",
                table: "outage_health_check_responses",
                columns: new[] { "request_id", "responded_by_user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_outage_health_check_responses_responded_by_user_id",
                table: "outage_health_check_responses",
                column: "responded_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_outage_impact_snapshots_corrected_by_user_id",
                table: "outage_impact_snapshots",
                column: "corrected_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_outage_impact_snapshots_impacted_node_id",
                table: "outage_impact_snapshots",
                column: "impacted_node_id");

            migrationBuilder.CreateIndex(
                name: "IX_outage_impact_snapshots_outage_id_impacted_node_id",
                table: "outage_impact_snapshots",
                columns: new[] { "outage_id", "impacted_node_id" });

            migrationBuilder.CreateIndex(
                name: "IX_outage_impact_snapshots_outage_id_root_node_id_impacted_nod~",
                table: "outage_impact_snapshots",
                columns: new[] { "outage_id", "root_node_id", "impacted_node_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_outage_impact_snapshots_root_node_id",
                table: "outage_impact_snapshots",
                column: "root_node_id");

            migrationBuilder.CreateIndex(
                name: "IX_outage_updates_created_by_user_id",
                table: "outage_updates",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_outage_updates_outage_id_created_at",
                table: "outage_updates",
                columns: new[] { "outage_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_outages_created_by_user_id",
                table: "outages",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_outages_deleted_by_user_id",
                table: "outages",
                column: "deleted_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_outages_resolved_at",
                table: "outages",
                column: "resolved_at");

            migrationBuilder.CreateIndex(
                name: "IX_outages_resolved_by_user_id",
                table: "outages",
                column: "resolved_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_outages_starts_at",
                table: "outages",
                column: "starts_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dispatch_control_records");

            migrationBuilder.DropTable(
                name: "outage_components");

            migrationBuilder.DropTable(
                name: "outage_health_check_responses");

            migrationBuilder.DropTable(
                name: "outage_impact_snapshots");

            migrationBuilder.DropTable(
                name: "outage_updates");

            migrationBuilder.DropTable(
                name: "outage_health_check_requests");

            migrationBuilder.DropTable(
                name: "outages");
        }
    }
}
