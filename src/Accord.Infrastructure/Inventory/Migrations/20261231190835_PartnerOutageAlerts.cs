using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accord.Infrastructure.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class PartnerOutageAlerts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "partner_outage_alerts",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("""
                UPDATE users SET partner_outage_alerts = true,
                    email = COALESCE(NULLIF(btrim(email), ''), 'partner@example.test')
                WHERE id = '20000000-0000-0000-0000-000000000004'
                    AND external_subject_id = 'partner' AND deleted_at IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "partner_outage_alerts",
                table: "users");
        }
    }
}
