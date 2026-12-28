using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accord.Infrastructure.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class PublicStatusPublication : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "deduplication_key",
                table: "dispatch_control_records",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_dispatch_control_records_deduplication_key",
                table: "dispatch_control_records",
                column: "deduplication_key",
                unique: true,
                filter: "processing_status = 0 AND deduplication_key IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_dispatch_control_records_deduplication_key",
                table: "dispatch_control_records");

            migrationBuilder.DropColumn(
                name: "deduplication_key",
                table: "dispatch_control_records");
        }
    }
}
