using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accord.Infrastructure.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class InitialInventory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    display_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    external_subject_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_users", x => x.id);
                    table.CheckConstraint("ck_users_display_name", "length(trim(display_name)) > 0");
                    table.ForeignKey(
                        name: "FK_users_users_deleted_by_user_id",
                        column: x => x.deleted_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "org_units",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    parent_org_unit_id = table.Column<Guid>(type: "uuid", nullable: true),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_org_units", x => x.id);
                    table.CheckConstraint("ck_org_units_name", "length(trim(name)) > 0");
                    table.CheckConstraint("ck_org_units_parent", "parent_org_unit_id IS NULL OR parent_org_unit_id <> id");
                    table.ForeignKey(
                        name: "FK_org_units_org_units_parent_org_unit_id",
                        column: x => x.parent_org_unit_id,
                        principalTable: "org_units",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_org_units_users_deleted_by_user_id",
                        column: x => x.deleted_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "groups",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    external_source_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    can_create_nodes = table.Column<bool>(type: "boolean", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_groups", x => x.id);
                    table.CheckConstraint("ck_groups_name", "length(trim(name)) > 0");
                    table.ForeignKey(
                        name: "FK_groups_org_units_org_unit_id",
                        column: x => x.org_unit_id,
                        principalTable: "org_units",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_groups_users_deleted_by_user_id",
                        column: x => x.deleted_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "nodes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    architecture_layer = table.Column<short>(type: "smallint", nullable: false),
                    node_kind = table.Column<short>(type: "smallint", nullable: false),
                    environment = table.Column<short>(type: "smallint", nullable: false),
                    lifecycle_stage = table.Column<short>(type: "smallint", nullable: false),
                    org_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    public_display_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    description = table.Column<string>(type: "text", nullable: true),
                    criticality_tier = table.Column<short>(type: "smallint", nullable: false),
                    visibility_tier = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)0),
                    data_classification = table.Column<short>(type: "smallint", nullable: true),
                    auth_method = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    hosting_type = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    service_url = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    documentation_url = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    knowledgebase_url = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    code_repo_url = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    custom_attributes = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    last_verified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_nodes", x => x.id);
                    table.CheckConstraint("ck_nodes_classification", "data_classification IS NULL OR data_classification BETWEEN 0 AND 3");
                    table.CheckConstraint("ck_nodes_criticality", "criticality_tier BETWEEN 1 AND 4");
                    table.CheckConstraint("ck_nodes_custom_attributes", "jsonb_typeof(custom_attributes) = 'object'");
                    table.CheckConstraint("ck_nodes_environment", "environment BETWEEN 1 AND 4");
                    table.CheckConstraint("ck_nodes_layer_kind", "(architecture_layer = 1 AND node_kind = 1) OR (architecture_layer = 2 AND node_kind IN (2, 3, 4)) OR (architecture_layer = 3 AND node_kind IN (5, 6))");
                    table.CheckConstraint("ck_nodes_lifecycle", "lifecycle_stage BETWEEN 0 AND 3");
                    table.CheckConstraint("ck_nodes_name", "length(trim(name)) > 0");
                    table.CheckConstraint("ck_nodes_visibility", "visibility_tier BETWEEN 0 AND 2");
                    table.ForeignKey(
                        name: "FK_nodes_org_units_org_unit_id",
                        column: x => x.org_unit_id,
                        principalTable: "org_units",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nodes_users_deleted_by_user_id",
                        column: x => x.deleted_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "group_members",
                columns: table => new
                {
                    group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_group_members", x => new { x.group_id, x.user_id });
                    table.ForeignKey(
                        name: "FK_group_members_groups_group_id",
                        column: x => x.group_id,
                        principalTable: "groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_group_members_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "node_group_permissions",
                columns: table => new
                {
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    access_level = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_node_group_permissions", x => new { x.node_id, x.group_id });
                    table.CheckConstraint("ck_node_group_permissions_access", "access_level BETWEEN 1 AND 4");
                    table.ForeignKey(
                        name: "FK_node_group_permissions_groups_group_id",
                        column: x => x.group_id,
                        principalTable: "groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_node_group_permissions_nodes_node_id",
                        column: x => x.node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "node_owners",
                columns: table => new
                {
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_type = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_node_owners", x => new { x.node_id, x.user_id, x.owner_type });
                    table.CheckConstraint("ck_node_owners_type", "owner_type BETWEEN 1 AND 2");
                    table.ForeignKey(
                        name: "FK_node_owners_nodes_node_id",
                        column: x => x.node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_node_owners_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_group_members_user_id",
                table: "group_members",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_groups_deleted_by_user_id",
                table: "groups",
                column: "deleted_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_groups_external_source_key",
                table: "groups",
                column: "external_source_key",
                unique: true,
                filter: "deleted_at IS NULL AND external_source_key IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_groups_org_unit_id",
                table: "groups",
                column: "org_unit_id");

            migrationBuilder.CreateIndex(
                name: "IX_node_group_permissions_group_id",
                table: "node_group_permissions",
                column: "group_id");

            migrationBuilder.CreateIndex(
                name: "IX_node_owners_user_id",
                table: "node_owners",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_nodes_custom_attributes",
                table: "nodes",
                column: "custom_attributes")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.CreateIndex(
                name: "IX_nodes_deleted_by_user_id",
                table: "nodes",
                column: "deleted_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_nodes_org_unit_id",
                table: "nodes",
                column: "org_unit_id");

            migrationBuilder.CreateIndex(
                name: "IX_org_units_deleted_by_user_id",
                table: "org_units",
                column: "deleted_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_org_units_parent_org_unit_id",
                table: "org_units",
                column: "parent_org_unit_id");

            migrationBuilder.CreateIndex(
                name: "IX_users_deleted_by_user_id",
                table: "users",
                column: "deleted_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_users_external_subject_id",
                table: "users",
                column: "external_subject_id",
                unique: true,
                filter: "deleted_at IS NULL AND external_subject_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "group_members");

            migrationBuilder.DropTable(
                name: "node_group_permissions");

            migrationBuilder.DropTable(
                name: "node_owners");

            migrationBuilder.DropTable(
                name: "groups");

            migrationBuilder.DropTable(
                name: "nodes");

            migrationBuilder.DropTable(
                name: "org_units");

            migrationBuilder.DropTable(
                name: "users");
        }
    }
}
