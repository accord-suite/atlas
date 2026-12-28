using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accord.Infrastructure.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class DurableNotificationsAndWorker : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "activated_at",
                table: "outages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE outages
                SET activated_at = starts_at
                WHERE activated_at IS NULL
                    AND starts_at <= now()
                    AND resolved_at IS NULL;
                """);

            migrationBuilder.AddColumn<int>(
                name: "attempt_count",
                table: "dispatch_control_records",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "completed_at",
                table: "dispatch_control_records",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "last_error",
                table: "dispatch_control_records",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "next_attempt_at",
                table: "dispatch_control_records",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "processing_started_at",
                table: "dispatch_control_records",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "processing_status",
                table: "dispatch_control_records",
                type: "smallint",
                nullable: false,
                defaultValue: (short)0);

            migrationBuilder.CreateTable(
                name: "node_notification_subscriptions",
                columns: table => new
                {
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    outage_email_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    health_check_email_enabled = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_node_notification_subscriptions", x => new { x.node_id, x.user_id });
                    table.ForeignKey(
                        name: "FK_node_notification_subscriptions_nodes_node_id",
                        column: x => x.node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_node_notification_subscriptions_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "notification_logs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    dispatch_control_record_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recipient_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel = table.Column<short>(type: "smallint", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    attempt_count = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notification_logs", x => x.id);
                    table.CheckConstraint("ck_notification_logs_attempts", "attempt_count >= 0");
                    table.CheckConstraint("ck_notification_logs_channel", "channel BETWEEN 1 AND 2");
                    table.CheckConstraint("ck_notification_logs_error", "last_error IS NULL OR length(last_error) <= 2000");
                    table.CheckConstraint("ck_notification_logs_status", "status BETWEEN 0 AND 3");
                    table.ForeignKey(
                        name: "FK_notification_logs_dispatch_control_records_dispatch_control~",
                        column: x => x.dispatch_control_record_id,
                        principalTable: "dispatch_control_records",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_notification_logs_users_recipient_user_id",
                        column: x => x.recipient_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "outage_mutes",
                columns: table => new
                {
                    outage_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    muted_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outage_mutes", x => new { x.outage_id, x.user_id });
                    table.ForeignKey(
                        name: "FK_outage_mutes_outages_outage_id",
                        column: x => x.outage_id,
                        principalTable: "outages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outage_mutes_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_dispatch_control_records_processing_status_next_attempt_at_~",
                table: "dispatch_control_records",
                columns: new[] { "processing_status", "next_attempt_at", "created_at" },
                filter: "processing_status IN (0, 1)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_dispatch_control_records_attempts",
                table: "dispatch_control_records",
                sql: "attempt_count >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_dispatch_control_records_error",
                table: "dispatch_control_records",
                sql: "last_error IS NULL OR length(last_error) <= 2000");

            migrationBuilder.AddCheckConstraint(
                name: "ck_dispatch_control_records_status",
                table: "dispatch_control_records",
                sql: "processing_status BETWEEN 0 AND 3");

            migrationBuilder.CreateIndex(
                name: "IX_node_notification_subscriptions_user_id",
                table: "node_notification_subscriptions",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_notification_logs_dispatch_control_record_id_recipient_user~",
                table: "notification_logs",
                columns: new[] { "dispatch_control_record_id", "recipient_user_id", "channel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_notification_logs_recipient_user_id_created_at",
                table: "notification_logs",
                columns: new[] { "recipient_user_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_outage_mutes_user_id",
                table: "outage_mutes",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "node_notification_subscriptions");

            migrationBuilder.DropTable(
                name: "notification_logs");

            migrationBuilder.DropTable(
                name: "outage_mutes");

            migrationBuilder.DropIndex(
                name: "IX_dispatch_control_records_processing_status_next_attempt_at_~",
                table: "dispatch_control_records");

            migrationBuilder.DropCheckConstraint(
                name: "ck_dispatch_control_records_attempts",
                table: "dispatch_control_records");

            migrationBuilder.DropCheckConstraint(
                name: "ck_dispatch_control_records_error",
                table: "dispatch_control_records");

            migrationBuilder.DropCheckConstraint(
                name: "ck_dispatch_control_records_status",
                table: "dispatch_control_records");

            migrationBuilder.DropColumn(
                name: "activated_at",
                table: "outages");

            migrationBuilder.DropColumn(
                name: "attempt_count",
                table: "dispatch_control_records");

            migrationBuilder.DropColumn(
                name: "completed_at",
                table: "dispatch_control_records");

            migrationBuilder.DropColumn(
                name: "last_error",
                table: "dispatch_control_records");

            migrationBuilder.DropColumn(
                name: "next_attempt_at",
                table: "dispatch_control_records");

            migrationBuilder.DropColumn(
                name: "processing_started_at",
                table: "dispatch_control_records");

            migrationBuilder.DropColumn(
                name: "processing_status",
                table: "dispatch_control_records");
        }
    }
}
