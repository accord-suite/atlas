using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accord.Infrastructure.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class InventoryProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "component_profiles",
                columns: table => new
                {
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hostname_or_fqdn = table.Column<string>(type: "text", nullable: true),
                    ip_or_subnet = table.Column<string>(type: "text", nullable: true),
                    os_platform = table.Column<string>(type: "text", nullable: true),
                    hosting_location = table.Column<string>(type: "text", nullable: true),
                    patch_window = table.Column<string>(type: "text", nullable: true),
                    monitoring_url = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_component_profiles", x => x.node_id);
                    table.ForeignKey(
                        name: "FK_component_profiles_nodes_node_id",
                        column: x => x.node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "integration_profiles",
                columns: table => new
                {
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    interface_type = table.Column<string>(type: "text", nullable: true),
                    direction = table.Column<string>(type: "text", nullable: true),
                    frequency = table.Column<string>(type: "text", nullable: true),
                    volume = table.Column<string>(type: "text", nullable: true),
                    data_format = table.Column<string>(type: "text", nullable: true),
                    assessment_score = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    sla_window = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_integration_profiles", x => x.node_id);
                    table.ForeignKey(
                        name: "FK_integration_profiles_nodes_node_id",
                        column: x => x.node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "vendors",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    contact_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    contact_email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    notes = table.Column<string>(type: "text", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vendors", x => x.id);
                    table.CheckConstraint("ck_vendors_name", "length(trim(name)) > 0");
                    table.ForeignKey(
                        name: "FK_vendors_users_deleted_by_user_id",
                        column: x => x.deleted_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "application_profiles",
                columns: table => new
                {
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vendor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    has_support_contract = table.Column<bool>(type: "boolean", nullable: false),
                    deployment_method = table.Column<string>(type: "text", nullable: true),
                    target_state = table.Column<string>(type: "text", nullable: true),
                    assessment_score = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    technical_fit = table.Column<string>(type: "text", nullable: true),
                    standards_status = table.Column<string>(type: "text", nullable: true),
                    is_centrally_managed = table.Column<bool>(type: "boolean", nullable: false),
                    waf_enabled = table.Column<bool>(type: "boolean", nullable: true),
                    internet_facing = table.Column<bool>(type: "boolean", nullable: true),
                    data_residency = table.Column<string>(type: "text", nullable: true),
                    rto = table.Column<string>(type: "text", nullable: true),
                    rpo = table.Column<string>(type: "text", nullable: true),
                    ticket_category_queue = table.Column<string>(type: "text", nullable: true),
                    support_tier = table.Column<string>(type: "text", nullable: true),
                    aliases = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_application_profiles", x => x.node_id);
                    table.ForeignKey(
                        name: "FK_application_profiles_nodes_node_id",
                        column: x => x.node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_application_profiles_vendors_vendor_id",
                        column: x => x.vendor_id,
                        principalTable: "vendors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_application_profiles_vendor_id",
                table: "application_profiles",
                column: "vendor_id");

            migrationBuilder.CreateIndex(
                name: "IX_vendors_deleted_by_user_id",
                table: "vendors",
                column: "deleted_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_vendors_name",
                table: "vendors",
                column: "name",
                unique: true,
                filter: "deleted_at IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "application_profiles");

            migrationBuilder.DropTable(
                name: "component_profiles");

            migrationBuilder.DropTable(
                name: "integration_profiles");

            migrationBuilder.DropTable(
                name: "vendors");
        }
    }
}
