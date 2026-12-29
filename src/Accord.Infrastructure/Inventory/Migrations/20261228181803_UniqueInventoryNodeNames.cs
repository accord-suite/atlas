using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accord.Infrastructure.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class UniqueInventoryNodeNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX "IX_nodes_unique_active_name"
                ON nodes (lower(btrim(name))) WHERE deleted_at IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX "IX_nodes_unique_active_name";""");
        }
    }
}
