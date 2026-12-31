using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accord.Infrastructure.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class ConnectionEncryptionRequirement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "encryption_requirement",
                table: "dependency_edges",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "encryption_requirement",
                table: "dependency_edges");
        }
    }
}
