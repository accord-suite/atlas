using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accord.Infrastructure.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class InventoryDisplayContracts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "custom_field_definitions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_node_kind = table.Column<short>(type: "smallint", nullable: false),
                    key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    label = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    data_type = table.Column<short>(type: "smallint", nullable: false),
                    options_json = table.Column<string>(type: "jsonb", nullable: true),
                    section_group = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    is_required = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_custom_field_definitions", x => x.id);
                    table.CheckConstraint("ck_custom_fields_kind", "target_node_kind BETWEEN 1 AND 6");
                    table.CheckConstraint("ck_custom_fields_options", "options_json IS NULL OR jsonb_typeof(options_json) = 'array'");
                    table.CheckConstraint("ck_custom_fields_type", "data_type BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_custom_field_definitions_users_deleted_by_user_id",
                        column: x => x.deleted_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ui_label_overrides",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    taxonomy_preset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entity_key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    singular_label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    plural_label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ui_label_overrides", x => x.id);
                    table.ForeignKey(
                        name: "FK_ui_label_overrides_taxonomy_presets_taxonomy_preset_id",
                        column: x => x.taxonomy_preset_id,
                        principalTable: "taxonomy_presets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_custom_field_definitions_deleted_by_user_id",
                table: "custom_field_definitions",
                column: "deleted_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_custom_field_definitions_target_node_kind_key",
                table: "custom_field_definitions",
                columns: new[] { "target_node_kind", "key" },
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ui_label_overrides_taxonomy_preset_id_entity_key",
                table: "ui_label_overrides",
                columns: new[] { "taxonomy_preset_id", "entity_key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "custom_field_definitions");

            migrationBuilder.DropTable(
                name: "ui_label_overrides");
        }
    }
}
