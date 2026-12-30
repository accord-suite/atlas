using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accord.Infrastructure.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class HostingTypeRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_dependency_edges_active_relationship",
                table: "dependency_edges");

            migrationBuilder.CreateTable(
                name: "hosting_type_rules",
                columns: table => new
                {
                    host_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hosted_type_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_hosting_type_rules", x => new { x.host_type_id, x.hosted_type_id });
                    table.ForeignKey(
                        name: "FK_hosting_type_rules_component_options_host_type_id",
                        column: x => x.host_type_id,
                        principalTable: "component_options",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_hosting_type_rules_component_options_hosted_type_id",
                        column: x => x.hosted_type_id,
                        principalTable: "component_options",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_hosting_type_rules_hosted_type_id",
                table: "hosting_type_rules",
                column: "hosted_type_id");

            migrationBuilder.Sql("""
                INSERT INTO hosting_type_rules (host_type_id, hosted_type_id)
                SELECT host.id, hosted.id
                FROM (VALUES
                    ('Network', 'Server'),
                    ('Server', 'Web Server (IIS)'),
                    ('Server', 'Web Server (Apache)'),
                    ('Server', 'SFTP Server'),
                    ('Server', 'Database'),
                    ('Server', 'File Share'),
                    ('Server', 'Background System'),
                    ('Server', 'ETL - Automated'),
                    ('Web Server (IIS)', 'Web Application'),
                    ('Web Server (IIS)', 'Web API'),
                    ('Web Server (Apache)', 'Web Application'),
                    ('Web Server (Apache)', 'Web API'),
                    ('SaaS Cloud Host', 'Server'),
                    ('SaaS Cloud Host', 'Web Application'),
                    ('SaaS Cloud Host', 'Web API'),
                    ('SaaS Cloud Host', 'Database'),
                    ('SaaS Cloud Host', 'File Share')
                ) AS defaults(host_name, hosted_name)
                JOIN component_options host ON host."group" = 'component_type' AND host.name = defaults.host_name
                JOIN component_options hosted ON hosted."group" = 'component_type' AND hosted.name = defaults.hosted_name;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "hosting_type_rules");

            migrationBuilder.AddCheckConstraint(
                name: "ck_dependency_edges_active_relationship",
                table: "dependency_edges",
                sql: "ended_at IS NOT NULL OR relationship_type = 1");
        }
    }
}
