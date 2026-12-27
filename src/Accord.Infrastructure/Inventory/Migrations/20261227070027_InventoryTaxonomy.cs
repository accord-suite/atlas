using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accord.Infrastructure.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class InventoryTaxonomy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "taxonomy_presets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    version = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    is_built_in = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_taxonomy_presets", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lookup_options",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    taxonomy_preset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    option_group = table.Column<short>(type: "smallint", nullable: false),
                    code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    domain = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    display_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lookup_options", x => x.id);
                    table.CheckConstraint("ck_lookup_options_group", "option_group BETWEEN 1 AND 3");
                    table.ForeignKey(
                        name: "FK_lookup_options_taxonomy_presets_taxonomy_preset_id",
                        column: x => x.taxonomy_preset_id,
                        principalTable: "taxonomy_presets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "node_framework_tags",
                columns: table => new
                {
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lookup_option_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_node_framework_tags", x => new { x.node_id, x.lookup_option_id });
                    table.ForeignKey(
                        name: "FK_node_framework_tags_lookup_options_lookup_option_id",
                        column: x => x.lookup_option_id,
                        principalTable: "lookup_options",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_node_framework_tags_nodes_node_id",
                        column: x => x.node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_lookup_options_taxonomy_preset_id_option_group_code",
                table: "lookup_options",
                columns: new[] { "taxonomy_preset_id", "option_group", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_node_framework_tags_lookup_option_id",
                table: "node_framework_tags",
                column: "lookup_option_id");

            migrationBuilder.CreateIndex(
                name: "IX_taxonomy_presets_code",
                table: "taxonomy_presets",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_taxonomy_presets_is_active",
                table: "taxonomy_presets",
                column: "is_active",
                unique: true,
                filter: "is_active");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "node_framework_tags");

            migrationBuilder.DropTable(
                name: "lookup_options");

            migrationBuilder.DropTable(
                name: "taxonomy_presets");
        }
    }
}
