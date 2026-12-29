using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accord.Infrastructure.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class InitialAccord : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "component_options",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    group = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    behavior = table.Column<short>(type: "smallint", nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_component_options", x => x.id);
                    table.CheckConstraint("ck_component_options_behavior", "COALESCE((\"group\" = 'kind' AND behavior BETWEEN 1 AND 6) OR (\"group\" = 'environment' AND behavior BETWEEN 1 AND 4) OR (\"group\" = 'lifecycle' AND behavior BETWEEN 0 AND 3) OR (\"group\" IN ('component_type', 'management', 'solution_type', 'fit') AND behavior IS NULL), false)");
                    table.CheckConstraint("ck_component_options_group", "\"group\" IN ('kind', 'environment', 'component_type', 'management', 'solution_type', 'lifecycle', 'fit')");
                    table.CheckConstraint("ck_component_options_name", "length(trim(name)) > 0");
                });

            migrationBuilder.CreateTable(
                name: "dispatch_control_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    aggregate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    deduplication_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    processing_status = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)0),
                    attempt_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    processing_started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dispatch_control_records", x => x.id);
                    table.CheckConstraint("ck_dispatch_control_records_attempts", "attempt_count >= 0");
                    table.CheckConstraint("ck_dispatch_control_records_error", "last_error IS NULL OR length(last_error) <= 2000");
                    table.CheckConstraint("ck_dispatch_control_records_event_type", "length(trim(event_type)) > 0");
                    table.CheckConstraint("ck_dispatch_control_records_status", "processing_status BETWEEN 0 AND 3");
                });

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
                name: "inventory_audit_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    related_id = table.Column<Guid>(type: "uuid", nullable: true),
                    action = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inventory_audit_records", x => x.id);
                    table.ForeignKey(
                        name: "FK_inventory_audit_records_users_actor_user_id",
                        column: x => x.actor_user_id,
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
                name: "outages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    outage_type = table.Column<short>(type: "smallint", nullable: false),
                    severity = table.Column<short>(type: "smallint", nullable: false),
                    frequency = table.Column<short>(type: "smallint", nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    activated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    resolved_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outages", x => x.id);
                    table.CheckConstraint("ck_outages_frequency", "frequency BETWEEN 1 AND 3");
                    table.CheckConstraint("ck_outages_severity", "severity BETWEEN 1 AND 3");
                    table.CheckConstraint("ck_outages_title", "length(trim(title)) > 0");
                    table.CheckConstraint("ck_outages_type", "outage_type BETWEEN 1 AND 2");
                    table.CheckConstraint("ck_outages_window", "ends_at IS NULL OR ends_at > starts_at");
                    table.ForeignKey(
                        name: "FK_outages_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outages_users_deleted_by_user_id",
                        column: x => x.deleted_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outages_users_resolved_by_user_id",
                        column: x => x.resolved_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "vendors",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    contact_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    contact_email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    notes = table.Column<string>(type: "text", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vendors", x => x.id);
                    table.CheckConstraint("ck_vendors_name", "length(trim(name)) > 0");
                    table.ForeignKey(
                        name: "FK_vendors_users_deleted_by_user_id",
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
                    component_type_id = table.Column<Guid>(type: "uuid", nullable: true),
                    management_id = table.Column<Guid>(type: "uuid", nullable: true),
                    solution_type_id = table.Column<Guid>(type: "uuid", nullable: true),
                    lifecycle_option_id = table.Column<Guid>(type: "uuid", nullable: true),
                    fit_id = table.Column<Guid>(type: "uuid", nullable: true),
                    environment_name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    technical_contact = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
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
                        name: "FK_nodes_component_options_component_type_id",
                        column: x => x.component_type_id,
                        principalTable: "component_options",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nodes_component_options_fit_id",
                        column: x => x.fit_id,
                        principalTable: "component_options",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nodes_component_options_lifecycle_option_id",
                        column: x => x.lifecycle_option_id,
                        principalTable: "component_options",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nodes_component_options_management_id",
                        column: x => x.management_id,
                        principalTable: "component_options",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_nodes_component_options_solution_type_id",
                        column: x => x.solution_type_id,
                        principalTable: "component_options",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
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

            migrationBuilder.CreateTable(
                name: "outage_updates",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    outage_id = table.Column<Guid>(type: "uuid", nullable: false),
                    message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outage_updates", x => x.id);
                    table.CheckConstraint("ck_outage_updates_message", "length(trim(message)) > 0");
                    table.ForeignKey(
                        name: "FK_outage_updates_outages_outage_id",
                        column: x => x.outage_id,
                        principalTable: "outages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outage_updates_users_created_by_user_id",
                        column: x => x.created_by_user_id,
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
                name: "application_profiles",
                columns: table => new
                {
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vendor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    has_support_contract = table.Column<bool>(type: "boolean", nullable: false),
                    deployment_method = table.Column<string>(type: "text", nullable: true),
                    target_state = table.Column<string>(type: "text", nullable: true),
                    assessment_score = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    technical_fit = table.Column<string>(type: "text", nullable: true),
                    standards_status = table.Column<string>(type: "text", nullable: true),
                    is_centrally_managed = table.Column<bool>(type: "boolean", nullable: false),
                    waf_enabled = table.Column<bool>(type: "boolean", nullable: true),
                    internet_facing = table.Column<bool>(type: "boolean", nullable: true),
                    data_residency = table.Column<string>(type: "text", nullable: true),
                    rto = table.Column<string>(type: "text", nullable: true),
                    rpo = table.Column<string>(type: "text", nullable: true),
                    ticket_category_queue = table.Column<string>(type: "text", nullable: true),
                    support_tier = table.Column<string>(type: "text", nullable: true),
                    aliases = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_application_profiles", x => x.node_id);
                    table.ForeignKey(
                        name: "FK_application_profiles_nodes_node_id",
                        column: x => x.node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_application_profiles_vendors_vendor_id",
                        column: x => x.vendor_id,
                        principalTable: "vendors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "component_profiles",
                columns: table => new
                {
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    technology_sublayer = table.Column<short>(type: "smallint", nullable: true),
                    hostname_or_fqdn = table.Column<string>(type: "text", nullable: true),
                    ip_or_subnet = table.Column<string>(type: "text", nullable: true),
                    os_platform = table.Column<string>(type: "text", nullable: true),
                    hosting_location = table.Column<string>(type: "text", nullable: true),
                    patch_window = table.Column<string>(type: "text", nullable: true),
                    monitoring_url = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_component_profiles", x => x.node_id);
                    table.CheckConstraint("ck_component_profiles_technology_sublayer", "technology_sublayer IS NULL OR technology_sublayer BETWEEN 1 AND 2");
                    table.ForeignKey(
                        name: "FK_component_profiles_nodes_node_id",
                        column: x => x.node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dependency_edges",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    edge_severity = table.Column<short>(type: "smallint", nullable: false),
                    approval_status = table.Column<short>(type: "smallint", nullable: false),
                    notes = table.Column<string>(type: "text", nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    relationship_type = table.Column<short>(type: "smallint", nullable: false),
                    request_direction = table.Column<short>(type: "smallint", nullable: false),
                    network_protocol = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    network_port = table.Column<int>(type: "integer", nullable: true),
                    ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ended_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dependency_edges", x => x.id);
                    table.CheckConstraint("ck_dependency_edges_active_relationship", "ended_at IS NOT NULL OR relationship_type = 1");
                    table.CheckConstraint("ck_dependency_edges_approval", "approval_status BETWEEN 0 AND 2");
                    table.CheckConstraint("ck_dependency_edges_direction", "request_direction BETWEEN 0 AND 3");
                    table.CheckConstraint("ck_dependency_edges_nodes", "source_node_id <> target_node_id");
                    table.CheckConstraint("ck_dependency_edges_port", "network_port IS NULL OR network_port BETWEEN 1 AND 65535");
                    table.CheckConstraint("ck_dependency_edges_relationship", "relationship_type BETWEEN 1 AND 2");
                    table.CheckConstraint("ck_dependency_edges_severity", "edge_severity BETWEEN 1 AND 2");
                    table.ForeignKey(
                        name: "FK_dependency_edges_nodes_source_node_id",
                        column: x => x.source_node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dependency_edges_nodes_target_node_id",
                        column: x => x.target_node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dependency_edges_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dependency_edges_users_ended_by_user_id",
                        column: x => x.ended_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "integration_profiles",
                columns: table => new
                {
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    interface_type = table.Column<string>(type: "text", nullable: true),
                    direction = table.Column<string>(type: "text", nullable: true),
                    frequency = table.Column<string>(type: "text", nullable: true),
                    volume = table.Column<string>(type: "text", nullable: true),
                    data_format = table.Column<string>(type: "text", nullable: true),
                    assessment_score = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    sla_window = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_integration_profiles", x => x.node_id);
                    table.ForeignKey(
                        name: "FK_integration_profiles_nodes_node_id",
                        column: x => x.node_id,
                        principalTable: "nodes",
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

            migrationBuilder.CreateTable(
                name: "node_statuses",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    status_source = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_effective = table.Column<bool>(type: "boolean", nullable: false),
                    effective_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    effective_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_node_statuses", x => x.id);
                    table.CheckConstraint("ck_node_statuses_effective_source", "NOT is_effective OR status_source = 'Effective'");
                    table.CheckConstraint("ck_node_statuses_source_type", "length(trim(status_source)) > 0");
                    table.CheckConstraint("ck_node_statuses_status", "status BETWEEN 0 AND 2");
                    table.ForeignKey(
                        name: "FK_node_statuses_nodes_node_id",
                        column: x => x.node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "outage_components",
                columns: table => new
                {
                    outage_id = table.Column<Guid>(type: "uuid", nullable: false),
                    node_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outage_components", x => new { x.outage_id, x.node_id });
                    table.ForeignKey(
                        name: "FK_outage_components_nodes_node_id",
                        column: x => x.node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outage_components_outages_outage_id",
                        column: x => x.outage_id,
                        principalTable: "outages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "outage_health_check_requests",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    outage_id = table.Column<Guid>(type: "uuid", nullable: false),
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outage_health_check_requests", x => x.id);
                    table.ForeignKey(
                        name: "FK_outage_health_check_requests_nodes_node_id",
                        column: x => x.node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outage_health_check_requests_outages_outage_id",
                        column: x => x.outage_id,
                        principalTable: "outages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outage_health_check_requests_users_requested_by_user_id",
                        column: x => x.requested_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "outage_impact_snapshots",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    outage_id = table.Column<Guid>(type: "uuid", nullable: false),
                    root_node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    impacted_node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    hop_distance = table.Column<int>(type: "integer", nullable: false),
                    is_not_actually_affected = table.Column<bool>(type: "boolean", nullable: false),
                    corrected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    corrected_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outage_impact_snapshots", x => x.id);
                    table.CheckConstraint("ck_outage_impact_snapshots_hop", "hop_distance >= 0");
                    table.CheckConstraint("ck_outage_impact_snapshots_status", "status BETWEEN 0 AND 2");
                    table.ForeignKey(
                        name: "FK_outage_impact_snapshots_nodes_impacted_node_id",
                        column: x => x.impacted_node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outage_impact_snapshots_nodes_root_node_id",
                        column: x => x.root_node_id,
                        principalTable: "nodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outage_impact_snapshots_outages_outage_id",
                        column: x => x.outage_id,
                        principalTable: "outages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outage_impact_snapshots_users_corrected_by_user_id",
                        column: x => x.corrected_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "outage_health_check_responses",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    responded_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    result = table.Column<short>(type: "smallint", nullable: false),
                    comments = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    responded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outage_health_check_responses", x => x.id);
                    table.CheckConstraint("ck_outage_health_check_responses_comments", "comments IS NULL OR length(comments) <= 2000");
                    table.CheckConstraint("ck_outage_health_check_responses_result", "result BETWEEN 1 AND 2");
                    table.ForeignKey(
                        name: "FK_outage_health_check_responses_outage_health_check_requests_~",
                        column: x => x.request_id,
                        principalTable: "outage_health_check_requests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outage_health_check_responses_users_responded_by_user_id",
                        column: x => x.responded_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_application_profiles_vendor_id",
                table: "application_profiles",
                column: "vendor_id");

            migrationBuilder.CreateIndex(
                name: "IX_component_options_group_name",
                table: "component_options",
                columns: new[] { "group", "name" },
                unique: true);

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
                name: "IX_dependency_edges_active_endpoints",
                table: "dependency_edges",
                columns: new[] { "source_node_id", "target_node_id", "relationship_type" },
                unique: true,
                filter: "ended_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_dependency_edges_created_by_user_id",
                table: "dependency_edges",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_dependency_edges_ended_by_user_id",
                table: "dependency_edges",
                column: "ended_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_dependency_edges_source_node_id",
                table: "dependency_edges",
                column: "source_node_id",
                filter: "ended_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_dependency_edges_target_node_id",
                table: "dependency_edges",
                column: "target_node_id",
                filter: "ended_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_dispatch_control_records_created_at_id",
                table: "dispatch_control_records",
                columns: new[] { "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_dispatch_control_records_deduplication_key",
                table: "dispatch_control_records",
                column: "deduplication_key",
                unique: true,
                filter: "processing_status = 0 AND deduplication_key IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_dispatch_control_records_processing_status_next_attempt_at_~",
                table: "dispatch_control_records",
                columns: new[] { "processing_status", "next_attempt_at", "created_at" },
                filter: "processing_status IN (0, 1)");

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
                name: "IX_inventory_audit_records_actor_user_id",
                table: "inventory_audit_records",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_audit_records_target_id_created_at",
                table: "inventory_audit_records",
                columns: new[] { "target_id", "created_at" });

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
                name: "IX_node_group_permissions_group_id",
                table: "node_group_permissions",
                column: "group_id");

            migrationBuilder.CreateIndex(
                name: "IX_node_notification_subscriptions_user_id",
                table: "node_notification_subscriptions",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_node_owners_user_id",
                table: "node_owners",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_node_statuses_node_id",
                table: "node_statuses",
                column: "node_id",
                unique: true,
                filter: "is_effective AND effective_to IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_node_statuses_node_id_effective_from",
                table: "node_statuses",
                columns: new[] { "node_id", "effective_from" });

            migrationBuilder.CreateIndex(
                name: "IX_node_statuses_node_id_status_source_source_id",
                table: "node_statuses",
                columns: new[] { "node_id", "status_source", "source_id" },
                unique: true,
                filter: "NOT is_effective AND effective_to IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_nodes_component_type_id",
                table: "nodes",
                column: "component_type_id");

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
                name: "IX_nodes_fit_id",
                table: "nodes",
                column: "fit_id");

            migrationBuilder.CreateIndex(
                name: "IX_nodes_lifecycle_option_id",
                table: "nodes",
                column: "lifecycle_option_id");

            migrationBuilder.CreateIndex(
                name: "IX_nodes_management_id",
                table: "nodes",
                column: "management_id");

            migrationBuilder.CreateIndex(
                name: "IX_nodes_org_unit_id",
                table: "nodes",
                column: "org_unit_id");

            migrationBuilder.CreateIndex(
                name: "IX_nodes_solution_type_id",
                table: "nodes",
                column: "solution_type_id");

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
                name: "IX_org_units_deleted_by_user_id",
                table: "org_units",
                column: "deleted_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_org_units_parent_org_unit_id",
                table: "org_units",
                column: "parent_org_unit_id");

            migrationBuilder.CreateIndex(
                name: "IX_outage_components_node_id",
                table: "outage_components",
                column: "node_id");

            migrationBuilder.CreateIndex(
                name: "IX_outage_health_check_requests_node_id",
                table: "outage_health_check_requests",
                column: "node_id");

            migrationBuilder.CreateIndex(
                name: "IX_outage_health_check_requests_outage_id_node_id",
                table: "outage_health_check_requests",
                columns: new[] { "outage_id", "node_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_outage_health_check_requests_requested_by_user_id",
                table: "outage_health_check_requests",
                column: "requested_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_outage_health_check_responses_request_id_responded_by_user_~",
                table: "outage_health_check_responses",
                columns: new[] { "request_id", "responded_by_user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_outage_health_check_responses_responded_by_user_id",
                table: "outage_health_check_responses",
                column: "responded_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_outage_impact_snapshots_corrected_by_user_id",
                table: "outage_impact_snapshots",
                column: "corrected_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_outage_impact_snapshots_impacted_node_id",
                table: "outage_impact_snapshots",
                column: "impacted_node_id");

            migrationBuilder.CreateIndex(
                name: "IX_outage_impact_snapshots_outage_id_impacted_node_id",
                table: "outage_impact_snapshots",
                columns: new[] { "outage_id", "impacted_node_id" });

            migrationBuilder.CreateIndex(
                name: "IX_outage_impact_snapshots_outage_id_root_node_id_impacted_nod~",
                table: "outage_impact_snapshots",
                columns: new[] { "outage_id", "root_node_id", "impacted_node_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_outage_impact_snapshots_root_node_id",
                table: "outage_impact_snapshots",
                column: "root_node_id");

            migrationBuilder.CreateIndex(
                name: "IX_outage_mutes_user_id",
                table: "outage_mutes",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_outage_updates_created_by_user_id",
                table: "outage_updates",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_outage_updates_outage_id_created_at",
                table: "outage_updates",
                columns: new[] { "outage_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_outages_created_by_user_id",
                table: "outages",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_outages_deleted_by_user_id",
                table: "outages",
                column: "deleted_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_outages_resolved_at",
                table: "outages",
                column: "resolved_at");

            migrationBuilder.CreateIndex(
                name: "IX_outages_resolved_by_user_id",
                table: "outages",
                column: "resolved_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_outages_starts_at",
                table: "outages",
                column: "starts_at");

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

            migrationBuilder.CreateIndex(
                name: "IX_ui_label_overrides_taxonomy_preset_id_entity_key",
                table: "ui_label_overrides",
                columns: new[] { "taxonomy_preset_id", "entity_key" },
                unique: true);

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

            migrationBuilder.CreateIndex(
                name: "IX_vendors_deleted_by_user_id",
                table: "vendors",
                column: "deleted_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_vendors_name",
                table: "vendors",
                column: "name",
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX "IX_nodes_unique_active_name"
                    ON nodes (lower(btrim(name))) WHERE deleted_at IS NULL;
                CREATE UNIQUE INDEX "IX_component_options_normalized_name"
                    ON component_options ("group", lower(btrim(name)));
                CREATE UNIQUE INDEX "IX_component_options_fixed_behavior"
                    ON component_options ("group", behavior)
                    WHERE "group" IN ('kind', 'environment');
                INSERT INTO component_options (id, "group", name, behavior, sort_order, is_active)
                SELECT CASE WHEN value."group" = 'lifecycle' AND value.name = 'Mature'
                    THEN '019b0000-0000-7000-8000-000000000001'::uuid ELSE gen_random_uuid() END,
                    value."group", value.name, value.behavior, value.sort_order, true
                FROM (VALUES
                    ('kind', 'Technology component', 1, 1),
                    ('kind', 'User application', 2, 2),
                    ('kind', 'Automated process', 3, 3),
                    ('kind', 'Manual process', 4, 4),
                    ('kind', 'Business service', 5, 5),
                    ('kind', 'Business capability', 6, 6),
                    ('environment', 'Production', 1, 1),
                    ('environment', 'Staging', 2, 2),
                    ('environment', 'Test', 3, 3),
                    ('environment', 'Development', 4, 4),
                    ('component_type', 'Web Application', NULL, 1),
                    ('component_type', 'Desktop Application', NULL, 2),
                    ('component_type', 'Mobile Application', NULL, 3),
                    ('component_type', 'Server', NULL, 4),
                    ('component_type', 'ETL - Automated', NULL, 5),
                    ('component_type', 'Background System', NULL, 6),
                    ('component_type', 'Web API', NULL, 7),
                    ('component_type', 'Network', NULL, 8),
                    ('component_type', 'Database', NULL, 9),
                    ('component_type', 'File Share', NULL, 10),
                    ('component_type', 'Certificate', NULL, 11),
                    ('component_type', 'ETL - Manual with Tooling', NULL, 12),
                    ('component_type', 'ETL - Manual', NULL, 13),
                    ('component_type', 'App Catalogue', NULL, 14),
                    ('component_type', 'Web Server (IIS)', NULL, 15),
                    ('component_type', 'Web Server (Apache)', NULL, 16),
                    ('component_type', 'SFTP Server', NULL, 17),
                    ('component_type', 'SaaS Cloud Host', NULL, 18),
                    ('component_type', 'Application User', NULL, 19),
                    ('management', 'Managed', NULL, 1),
                    ('management', 'Unmanaged', NULL, 2),
                    ('management', 'Unknown', NULL, 3),
                    ('solution_type', 'Vendor Software', NULL, 1),
                    ('solution_type', 'Customized Vendor Software', NULL, 2),
                    ('solution_type', 'In-House Software', NULL, 3),
                    ('solution_type', 'Batch Script', NULL, 4),
                    ('lifecycle', 'Pre-Release', 0, 1),
                    ('lifecycle', 'Growth', 1, 2),
                    ('lifecycle', 'Mature', 1, 3),
                    ('lifecycle', 'Deprecated', 2, 4),
                    ('lifecycle', 'End of Life', 3, 5),
                    ('fit', 'Good Fit', NULL, 1),
                    ('fit', 'OK Fit', NULL, 2),
                    ('fit', 'Poor Fit', NULL, 3)
                ) AS value("group", name, behavior, sort_order);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "application_profiles");

            migrationBuilder.DropTable(
                name: "component_profiles");

            migrationBuilder.DropTable(
                name: "custom_field_definitions");

            migrationBuilder.DropTable(
                name: "dependency_edges");

            migrationBuilder.DropTable(
                name: "group_members");

            migrationBuilder.DropTable(
                name: "integration_profiles");

            migrationBuilder.DropTable(
                name: "inventory_audit_records");

            migrationBuilder.DropTable(
                name: "node_framework_tags");

            migrationBuilder.DropTable(
                name: "node_group_permissions");

            migrationBuilder.DropTable(
                name: "node_notification_subscriptions");

            migrationBuilder.DropTable(
                name: "node_owners");

            migrationBuilder.DropTable(
                name: "node_statuses");

            migrationBuilder.DropTable(
                name: "notification_logs");

            migrationBuilder.DropTable(
                name: "outage_components");

            migrationBuilder.DropTable(
                name: "outage_health_check_responses");

            migrationBuilder.DropTable(
                name: "outage_impact_snapshots");

            migrationBuilder.DropTable(
                name: "outage_mutes");

            migrationBuilder.DropTable(
                name: "outage_updates");

            migrationBuilder.DropTable(
                name: "ui_label_overrides");

            migrationBuilder.DropTable(
                name: "vendors");

            migrationBuilder.DropTable(
                name: "lookup_options");

            migrationBuilder.DropTable(
                name: "groups");

            migrationBuilder.DropTable(
                name: "dispatch_control_records");

            migrationBuilder.DropTable(
                name: "outage_health_check_requests");

            migrationBuilder.DropTable(
                name: "taxonomy_presets");

            migrationBuilder.DropTable(
                name: "nodes");

            migrationBuilder.DropTable(
                name: "outages");

            migrationBuilder.DropTable(
                name: "component_options");

            migrationBuilder.DropTable(
                name: "org_units");

            migrationBuilder.DropTable(
                name: "users");
        }
    }
}
