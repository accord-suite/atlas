using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accord.Infrastructure.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class GovernanceCampaigns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "attestation_campaigns",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    org_unit_id = table.Column<Guid>(type: "uuid", nullable: true),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_attestation_campaigns", x => x.id);
                    table.ForeignKey(
                        name: "FK_attestation_campaigns_org_units_org_unit_id",
                        column: x => x.org_unit_id,
                        principalTable: "org_units",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_attestation_campaigns_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "attestation_reviews",
                columns: table => new
                {
                    campaign_id = table.Column<Guid>(type: "uuid", nullable: false),
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decision = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    comments = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    reviewed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reviewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_attestation_reviews", x => new { x.campaign_id, x.node_id });
                    table.CheckConstraint("ck_attestation_response", "(decision IS NULL AND reviewed_at IS NULL AND reviewed_by_user_id IS NULL AND comments IS NULL)\nOR (decision IS NOT NULL AND decision IN ('ConfirmedAccurate', 'NeedsUpdate', 'RecommendRetire')\n    AND reviewed_at IS NOT NULL AND reviewed_by_user_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_attestation_reviews_attestation_campaigns_campaign_id",
                        column: x => x.campaign_id,
                        principalTable: "attestation_campaigns",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_attestation_reviews_nodes_node_id",
                        column: x => x.node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_attestation_reviews_users_reviewed_by_user_id",
                        column: x => x.reviewed_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_attestation_campaigns_created_by_user_id",
                table: "attestation_campaigns",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_attestation_campaigns_org_unit_id",
                table: "attestation_campaigns",
                column: "org_unit_id");

            migrationBuilder.CreateIndex(
                name: "IX_attestation_reviews_node_id",
                table: "attestation_reviews",
                column: "node_id");

            migrationBuilder.CreateIndex(
                name: "IX_attestation_reviews_reviewed_by_user_id",
                table: "attestation_reviews",
                column: "reviewed_by_user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "attestation_reviews");

            migrationBuilder.DropTable(
                name: "attestation_campaigns");
        }
    }
}
