CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE component_options (
        id uuid NOT NULL,
        "group" character varying(30) NOT NULL,
        name character varying(200) NOT NULL,
        behavior smallint,
        sort_order integer NOT NULL,
        is_active boolean NOT NULL,
        CONSTRAINT "PK_component_options" PRIMARY KEY (id),
        CONSTRAINT ck_component_options_behavior CHECK (COALESCE(("group" = 'kind' AND behavior BETWEEN 1 AND 6) OR ("group" = 'environment' AND behavior BETWEEN 1 AND 4) OR ("group" = 'lifecycle' AND behavior BETWEEN 0 AND 3) OR ("group" IN ('component_type', 'management', 'solution_type', 'fit') AND behavior IS NULL), false)),
        CONSTRAINT ck_component_options_group CHECK ("group" IN ('kind', 'environment', 'component_type', 'management', 'solution_type', 'lifecycle', 'fit')),
        CONSTRAINT ck_component_options_name CHECK (length(trim(name)) > 0)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE dispatch_control_records (
        id uuid NOT NULL,
        event_type character varying(100) NOT NULL,
        aggregate_id uuid NOT NULL,
        payload jsonb NOT NULL,
        deduplication_key character varying(100),
        created_at timestamp with time zone NOT NULL,
        processing_status smallint NOT NULL DEFAULT 0,
        attempt_count integer NOT NULL DEFAULT 0,
        next_attempt_at timestamp with time zone,
        processing_started_at timestamp with time zone,
        completed_at timestamp with time zone,
        last_error character varying(2000),
        CONSTRAINT "PK_dispatch_control_records" PRIMARY KEY (id),
        CONSTRAINT ck_dispatch_control_records_attempts CHECK (attempt_count >= 0),
        CONSTRAINT ck_dispatch_control_records_error CHECK (last_error IS NULL OR length(last_error) <= 2000),
        CONSTRAINT ck_dispatch_control_records_event_type CHECK (length(trim(event_type)) > 0),
        CONSTRAINT ck_dispatch_control_records_status CHECK (processing_status BETWEEN 0 AND 3)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE taxonomy_presets (
        id uuid NOT NULL,
        code character varying(50) NOT NULL,
        name character varying(150) NOT NULL,
        version character varying(30) NOT NULL,
        is_built_in boolean NOT NULL,
        is_active boolean NOT NULL,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT "PK_taxonomy_presets" PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE users (
        id uuid NOT NULL,
        display_name character varying(200) NOT NULL,
        email character varying(256),
        external_subject_id character varying(200),
        deleted_at timestamp with time zone,
        deleted_by_user_id uuid,
        CONSTRAINT "PK_users" PRIMARY KEY (id),
        CONSTRAINT ck_users_display_name CHECK (length(trim(display_name)) > 0),
        CONSTRAINT "FK_users_users_deleted_by_user_id" FOREIGN KEY (deleted_by_user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE lookup_options (
        id uuid NOT NULL,
        taxonomy_preset_id uuid NOT NULL,
        option_group smallint NOT NULL,
        code character varying(60) NOT NULL,
        domain character varying(100),
        display_name character varying(200) NOT NULL,
        description text,
        sort_order integer NOT NULL,
        is_active boolean NOT NULL,
        CONSTRAINT "PK_lookup_options" PRIMARY KEY (id),
        CONSTRAINT ck_lookup_options_group CHECK (option_group BETWEEN 1 AND 3),
        CONSTRAINT "FK_lookup_options_taxonomy_presets_taxonomy_preset_id" FOREIGN KEY (taxonomy_preset_id) REFERENCES taxonomy_presets (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE ui_label_overrides (
        id uuid NOT NULL,
        taxonomy_preset_id uuid NOT NULL,
        entity_key character varying(60) NOT NULL,
        singular_label character varying(100) NOT NULL,
        plural_label character varying(100) NOT NULL,
        CONSTRAINT "PK_ui_label_overrides" PRIMARY KEY (id),
        CONSTRAINT "FK_ui_label_overrides_taxonomy_presets_taxonomy_preset_id" FOREIGN KEY (taxonomy_preset_id) REFERENCES taxonomy_presets (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE custom_field_definitions (
        id uuid NOT NULL,
        target_node_kind smallint NOT NULL,
        key character varying(60) NOT NULL,
        label character varying(120) NOT NULL,
        data_type smallint NOT NULL,
        options_json jsonb,
        section_group character varying(60),
        is_required boolean NOT NULL,
        is_active boolean NOT NULL,
        deleted_at timestamp with time zone,
        deleted_by_user_id uuid,
        CONSTRAINT "PK_custom_field_definitions" PRIMARY KEY (id),
        CONSTRAINT ck_custom_fields_kind CHECK (target_node_kind BETWEEN 1 AND 6),
        CONSTRAINT ck_custom_fields_options CHECK (options_json IS NULL OR jsonb_typeof(options_json) = 'array'),
        CONSTRAINT ck_custom_fields_type CHECK (data_type BETWEEN 1 AND 5),
        CONSTRAINT "FK_custom_field_definitions_users_deleted_by_user_id" FOREIGN KEY (deleted_by_user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE inventory_audit_records (
        id uuid NOT NULL,
        actor_user_id uuid NOT NULL,
        target_id uuid NOT NULL,
        related_id uuid,
        action character varying(80) NOT NULL,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT "PK_inventory_audit_records" PRIMARY KEY (id),
        CONSTRAINT "FK_inventory_audit_records_users_actor_user_id" FOREIGN KEY (actor_user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE notification_logs (
        id uuid NOT NULL,
        dispatch_control_record_id uuid NOT NULL,
        recipient_user_id uuid NOT NULL,
        channel smallint NOT NULL,
        status smallint NOT NULL,
        attempt_count integer NOT NULL,
        last_error character varying(2000),
        created_at timestamp with time zone NOT NULL,
        sent_at timestamp with time zone,
        CONSTRAINT "PK_notification_logs" PRIMARY KEY (id),
        CONSTRAINT ck_notification_logs_attempts CHECK (attempt_count >= 0),
        CONSTRAINT ck_notification_logs_channel CHECK (channel BETWEEN 1 AND 2),
        CONSTRAINT ck_notification_logs_error CHECK (last_error IS NULL OR length(last_error) <= 2000),
        CONSTRAINT ck_notification_logs_status CHECK (status BETWEEN 0 AND 3),
        CONSTRAINT "FK_notification_logs_dispatch_control_records_dispatch_control~" FOREIGN KEY (dispatch_control_record_id) REFERENCES dispatch_control_records (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_notification_logs_users_recipient_user_id" FOREIGN KEY (recipient_user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE org_units (
        id uuid NOT NULL,
        parent_org_unit_id uuid,
        name character varying(200) NOT NULL,
        deleted_at timestamp with time zone,
        deleted_by_user_id uuid,
        CONSTRAINT "PK_org_units" PRIMARY KEY (id),
        CONSTRAINT ck_org_units_name CHECK (length(trim(name)) > 0),
        CONSTRAINT ck_org_units_parent CHECK (parent_org_unit_id IS NULL OR parent_org_unit_id <> id),
        CONSTRAINT "FK_org_units_org_units_parent_org_unit_id" FOREIGN KEY (parent_org_unit_id) REFERENCES org_units (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_org_units_users_deleted_by_user_id" FOREIGN KEY (deleted_by_user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE outages (
        id uuid NOT NULL,
        title character varying(160) NOT NULL,
        description character varying(4000),
        outage_type smallint NOT NULL,
        severity smallint NOT NULL,
        frequency smallint NOT NULL,
        starts_at timestamp with time zone NOT NULL,
        ends_at timestamp with time zone,
        activated_at timestamp with time zone,
        created_by_user_id uuid NOT NULL,
        created_at timestamp with time zone NOT NULL,
        resolved_at timestamp with time zone,
        resolved_by_user_id uuid,
        deleted_at timestamp with time zone,
        deleted_by_user_id uuid,
        CONSTRAINT "PK_outages" PRIMARY KEY (id),
        CONSTRAINT ck_outages_frequency CHECK (frequency BETWEEN 1 AND 3),
        CONSTRAINT ck_outages_severity CHECK (severity BETWEEN 1 AND 3),
        CONSTRAINT ck_outages_title CHECK (length(trim(title)) > 0),
        CONSTRAINT ck_outages_type CHECK (outage_type BETWEEN 1 AND 2),
        CONSTRAINT ck_outages_window CHECK (ends_at IS NULL OR ends_at > starts_at),
        CONSTRAINT "FK_outages_users_created_by_user_id" FOREIGN KEY (created_by_user_id) REFERENCES users (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_outages_users_deleted_by_user_id" FOREIGN KEY (deleted_by_user_id) REFERENCES users (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_outages_users_resolved_by_user_id" FOREIGN KEY (resolved_by_user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE vendors (
        id uuid NOT NULL,
        name character varying(150) NOT NULL,
        contact_name character varying(150),
        contact_email character varying(256),
        notes text,
        deleted_at timestamp with time zone,
        deleted_by_user_id uuid,
        CONSTRAINT "PK_vendors" PRIMARY KEY (id),
        CONSTRAINT ck_vendors_name CHECK (length(trim(name)) > 0),
        CONSTRAINT "FK_vendors_users_deleted_by_user_id" FOREIGN KEY (deleted_by_user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE groups (
        id uuid NOT NULL,
        org_unit_id uuid NOT NULL,
        name character varying(200) NOT NULL,
        external_source_key character varying(200),
        can_create_nodes boolean NOT NULL,
        deleted_at timestamp with time zone,
        deleted_by_user_id uuid,
        CONSTRAINT "PK_groups" PRIMARY KEY (id),
        CONSTRAINT ck_groups_name CHECK (length(trim(name)) > 0),
        CONSTRAINT "FK_groups_org_units_org_unit_id" FOREIGN KEY (org_unit_id) REFERENCES org_units (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_groups_users_deleted_by_user_id" FOREIGN KEY (deleted_by_user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE nodes (
        id uuid NOT NULL,
        architecture_layer smallint NOT NULL,
        node_kind smallint NOT NULL,
        environment smallint NOT NULL,
        lifecycle_stage smallint NOT NULL,
        org_unit_id uuid NOT NULL,
        name character varying(200) NOT NULL,
        public_display_name character varying(200),
        description text,
        criticality_tier smallint NOT NULL,
        visibility_tier smallint NOT NULL DEFAULT 0,
        data_classification smallint,
        auth_method character varying(60),
        hosting_type character varying(200),
        service_url character varying(300),
        documentation_url character varying(300),
        knowledgebase_url character varying(300),
        code_repo_url character varying(300),
        component_type_id uuid,
        management_id uuid,
        solution_type_id uuid,
        lifecycle_option_id uuid,
        fit_id uuid,
        environment_name character varying(50),
        technical_contact character varying(256),
        custom_attributes jsonb NOT NULL,
        last_verified_at timestamp with time zone,
        created_at timestamp with time zone NOT NULL,
        updated_at timestamp with time zone NOT NULL,
        deleted_at timestamp with time zone,
        deleted_by_user_id uuid,
        CONSTRAINT "PK_nodes" PRIMARY KEY (id),
        CONSTRAINT ck_nodes_classification CHECK (data_classification IS NULL OR data_classification BETWEEN 0 AND 3),
        CONSTRAINT ck_nodes_criticality CHECK (criticality_tier BETWEEN 1 AND 4),
        CONSTRAINT ck_nodes_custom_attributes CHECK (jsonb_typeof(custom_attributes) = 'object'),
        CONSTRAINT ck_nodes_environment CHECK (environment BETWEEN 1 AND 4),
        CONSTRAINT ck_nodes_layer_kind CHECK ((architecture_layer = 1 AND node_kind = 1) OR (architecture_layer = 2 AND node_kind IN (2, 3, 4)) OR (architecture_layer = 3 AND node_kind IN (5, 6))),
        CONSTRAINT ck_nodes_lifecycle CHECK (lifecycle_stage BETWEEN 0 AND 3),
        CONSTRAINT ck_nodes_name CHECK (length(trim(name)) > 0),
        CONSTRAINT ck_nodes_visibility CHECK (visibility_tier BETWEEN 0 AND 2),
        CONSTRAINT "FK_nodes_component_options_component_type_id" FOREIGN KEY (component_type_id) REFERENCES component_options (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_nodes_component_options_fit_id" FOREIGN KEY (fit_id) REFERENCES component_options (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_nodes_component_options_lifecycle_option_id" FOREIGN KEY (lifecycle_option_id) REFERENCES component_options (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_nodes_component_options_management_id" FOREIGN KEY (management_id) REFERENCES component_options (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_nodes_component_options_solution_type_id" FOREIGN KEY (solution_type_id) REFERENCES component_options (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_nodes_org_units_org_unit_id" FOREIGN KEY (org_unit_id) REFERENCES org_units (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_nodes_users_deleted_by_user_id" FOREIGN KEY (deleted_by_user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE outage_mutes (
        outage_id uuid NOT NULL,
        user_id uuid NOT NULL,
        muted_until timestamp with time zone,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT "PK_outage_mutes" PRIMARY KEY (outage_id, user_id),
        CONSTRAINT "FK_outage_mutes_outages_outage_id" FOREIGN KEY (outage_id) REFERENCES outages (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_outage_mutes_users_user_id" FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE outage_updates (
        id uuid NOT NULL,
        outage_id uuid NOT NULL,
        message character varying(2000) NOT NULL,
        created_by_user_id uuid NOT NULL,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT "PK_outage_updates" PRIMARY KEY (id),
        CONSTRAINT ck_outage_updates_message CHECK (length(trim(message)) > 0),
        CONSTRAINT "FK_outage_updates_outages_outage_id" FOREIGN KEY (outage_id) REFERENCES outages (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_outage_updates_users_created_by_user_id" FOREIGN KEY (created_by_user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE group_members (
        group_id uuid NOT NULL,
        user_id uuid NOT NULL,
        CONSTRAINT "PK_group_members" PRIMARY KEY (group_id, user_id),
        CONSTRAINT "FK_group_members_groups_group_id" FOREIGN KEY (group_id) REFERENCES groups (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_group_members_users_user_id" FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE application_profiles (
        node_id uuid NOT NULL,
        vendor_id uuid,
        has_support_contract boolean NOT NULL,
        deployment_method text,
        target_state text,
        assessment_score numeric(5,2),
        technical_fit text,
        standards_status text,
        is_centrally_managed boolean NOT NULL,
        waf_enabled boolean,
        internet_facing boolean,
        data_residency text,
        rto text,
        rpo text,
        ticket_category_queue text,
        support_tier text,
        aliases text,
        CONSTRAINT "PK_application_profiles" PRIMARY KEY (node_id),
        CONSTRAINT "FK_application_profiles_nodes_node_id" FOREIGN KEY (node_id) REFERENCES nodes (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_application_profiles_vendors_vendor_id" FOREIGN KEY (vendor_id) REFERENCES vendors (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE component_profiles (
        node_id uuid NOT NULL,
        technology_sublayer smallint,
        hostname_or_fqdn text,
        ip_or_subnet text,
        os_platform text,
        hosting_location text,
        patch_window text,
        monitoring_url text,
        CONSTRAINT "PK_component_profiles" PRIMARY KEY (node_id),
        CONSTRAINT ck_component_profiles_technology_sublayer CHECK (technology_sublayer IS NULL OR technology_sublayer BETWEEN 1 AND 2),
        CONSTRAINT "FK_component_profiles_nodes_node_id" FOREIGN KEY (node_id) REFERENCES nodes (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE dependency_edges (
        id uuid NOT NULL,
        source_node_id uuid NOT NULL,
        target_node_id uuid NOT NULL,
        edge_severity smallint NOT NULL,
        approval_status smallint NOT NULL,
        notes text,
        created_by_user_id uuid NOT NULL,
        created_at timestamp with time zone NOT NULL,
        relationship_type smallint NOT NULL,
        request_direction smallint NOT NULL,
        network_protocol character varying(30),
        network_port integer,
        ended_at timestamp with time zone,
        ended_by_user_id uuid,
        CONSTRAINT "PK_dependency_edges" PRIMARY KEY (id),
        CONSTRAINT ck_dependency_edges_active_relationship CHECK (ended_at IS NOT NULL OR relationship_type = 1),
        CONSTRAINT ck_dependency_edges_approval CHECK (approval_status BETWEEN 0 AND 2),
        CONSTRAINT ck_dependency_edges_direction CHECK (request_direction BETWEEN 0 AND 3),
        CONSTRAINT ck_dependency_edges_nodes CHECK (source_node_id <> target_node_id),
        CONSTRAINT ck_dependency_edges_port CHECK (network_port IS NULL OR network_port BETWEEN 1 AND 65535),
        CONSTRAINT ck_dependency_edges_relationship CHECK (relationship_type BETWEEN 1 AND 2),
        CONSTRAINT ck_dependency_edges_severity CHECK (edge_severity BETWEEN 1 AND 2),
        CONSTRAINT "FK_dependency_edges_nodes_source_node_id" FOREIGN KEY (source_node_id) REFERENCES nodes (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_dependency_edges_nodes_target_node_id" FOREIGN KEY (target_node_id) REFERENCES nodes (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_dependency_edges_users_created_by_user_id" FOREIGN KEY (created_by_user_id) REFERENCES users (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_dependency_edges_users_ended_by_user_id" FOREIGN KEY (ended_by_user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE integration_profiles (
        node_id uuid NOT NULL,
        interface_type text,
        direction text,
        frequency text,
        volume text,
        data_format text,
        assessment_score numeric(5,2),
        sla_window text,
        CONSTRAINT "PK_integration_profiles" PRIMARY KEY (node_id),
        CONSTRAINT "FK_integration_profiles_nodes_node_id" FOREIGN KEY (node_id) REFERENCES nodes (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE node_framework_tags (
        node_id uuid NOT NULL,
        lookup_option_id uuid NOT NULL,
        CONSTRAINT "PK_node_framework_tags" PRIMARY KEY (node_id, lookup_option_id),
        CONSTRAINT "FK_node_framework_tags_lookup_options_lookup_option_id" FOREIGN KEY (lookup_option_id) REFERENCES lookup_options (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_node_framework_tags_nodes_node_id" FOREIGN KEY (node_id) REFERENCES nodes (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE node_group_permissions (
        node_id uuid NOT NULL,
        group_id uuid NOT NULL,
        access_level smallint NOT NULL,
        CONSTRAINT "PK_node_group_permissions" PRIMARY KEY (node_id, group_id),
        CONSTRAINT ck_node_group_permissions_access CHECK (access_level BETWEEN 1 AND 4),
        CONSTRAINT "FK_node_group_permissions_groups_group_id" FOREIGN KEY (group_id) REFERENCES groups (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_node_group_permissions_nodes_node_id" FOREIGN KEY (node_id) REFERENCES nodes (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE node_notification_subscriptions (
        node_id uuid NOT NULL,
        user_id uuid NOT NULL,
        outage_email_enabled boolean NOT NULL,
        health_check_email_enabled boolean NOT NULL,
        CONSTRAINT "PK_node_notification_subscriptions" PRIMARY KEY (node_id, user_id),
        CONSTRAINT "FK_node_notification_subscriptions_nodes_node_id" FOREIGN KEY (node_id) REFERENCES nodes (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_node_notification_subscriptions_users_user_id" FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE node_owners (
        node_id uuid NOT NULL,
        user_id uuid NOT NULL,
        owner_type smallint NOT NULL,
        CONSTRAINT "PK_node_owners" PRIMARY KEY (node_id, user_id, owner_type),
        CONSTRAINT ck_node_owners_type CHECK (owner_type BETWEEN 1 AND 2),
        CONSTRAINT "FK_node_owners_nodes_node_id" FOREIGN KEY (node_id) REFERENCES nodes (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_node_owners_users_user_id" FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE node_statuses (
        id uuid NOT NULL,
        node_id uuid NOT NULL,
        status smallint NOT NULL,
        status_source character varying(40) NOT NULL,
        source_id uuid NOT NULL,
        is_effective boolean NOT NULL,
        effective_from timestamp with time zone NOT NULL,
        effective_to timestamp with time zone,
        CONSTRAINT "PK_node_statuses" PRIMARY KEY (id),
        CONSTRAINT ck_node_statuses_effective_source CHECK (NOT is_effective OR status_source = 'Effective'),
        CONSTRAINT ck_node_statuses_source_type CHECK (length(trim(status_source)) > 0),
        CONSTRAINT ck_node_statuses_status CHECK (status BETWEEN 0 AND 2),
        CONSTRAINT "FK_node_statuses_nodes_node_id" FOREIGN KEY (node_id) REFERENCES nodes (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE outage_components (
        outage_id uuid NOT NULL,
        node_id uuid NOT NULL,
        CONSTRAINT "PK_outage_components" PRIMARY KEY (outage_id, node_id),
        CONSTRAINT "FK_outage_components_nodes_node_id" FOREIGN KEY (node_id) REFERENCES nodes (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_outage_components_outages_outage_id" FOREIGN KEY (outage_id) REFERENCES outages (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE outage_health_check_requests (
        id uuid NOT NULL,
        outage_id uuid NOT NULL,
        node_id uuid NOT NULL,
        requested_by_user_id uuid NOT NULL,
        requested_at timestamp with time zone NOT NULL,
        CONSTRAINT "PK_outage_health_check_requests" PRIMARY KEY (id),
        CONSTRAINT "FK_outage_health_check_requests_nodes_node_id" FOREIGN KEY (node_id) REFERENCES nodes (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_outage_health_check_requests_outages_outage_id" FOREIGN KEY (outage_id) REFERENCES outages (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_outage_health_check_requests_users_requested_by_user_id" FOREIGN KEY (requested_by_user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE outage_impact_snapshots (
        id uuid NOT NULL,
        outage_id uuid NOT NULL,
        root_node_id uuid NOT NULL,
        impacted_node_id uuid NOT NULL,
        status smallint NOT NULL,
        hop_distance integer NOT NULL,
        is_not_actually_affected boolean NOT NULL,
        corrected_at timestamp with time zone,
        corrected_by_user_id uuid,
        CONSTRAINT "PK_outage_impact_snapshots" PRIMARY KEY (id),
        CONSTRAINT ck_outage_impact_snapshots_hop CHECK (hop_distance >= 0),
        CONSTRAINT ck_outage_impact_snapshots_status CHECK (status BETWEEN 0 AND 2),
        CONSTRAINT "FK_outage_impact_snapshots_nodes_impacted_node_id" FOREIGN KEY (impacted_node_id) REFERENCES nodes (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_outage_impact_snapshots_nodes_root_node_id" FOREIGN KEY (root_node_id) REFERENCES nodes (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_outage_impact_snapshots_outages_outage_id" FOREIGN KEY (outage_id) REFERENCES outages (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_outage_impact_snapshots_users_corrected_by_user_id" FOREIGN KEY (corrected_by_user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE TABLE outage_health_check_responses (
        id uuid NOT NULL,
        request_id uuid NOT NULL,
        responded_by_user_id uuid NOT NULL,
        result smallint NOT NULL,
        comments character varying(2000),
        responded_at timestamp with time zone NOT NULL,
        CONSTRAINT "PK_outage_health_check_responses" PRIMARY KEY (id),
        CONSTRAINT ck_outage_health_check_responses_comments CHECK (comments IS NULL OR length(comments) <= 2000),
        CONSTRAINT ck_outage_health_check_responses_result CHECK (result BETWEEN 1 AND 2),
        CONSTRAINT "FK_outage_health_check_responses_outage_health_check_requests_~" FOREIGN KEY (request_id) REFERENCES outage_health_check_requests (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_outage_health_check_responses_users_responded_by_user_id" FOREIGN KEY (responded_by_user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_application_profiles_vendor_id" ON application_profiles (vendor_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE UNIQUE INDEX "IX_component_options_group_name" ON component_options ("group", name);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_custom_field_definitions_deleted_by_user_id" ON custom_field_definitions (deleted_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE UNIQUE INDEX "IX_custom_field_definitions_target_node_kind_key" ON custom_field_definitions (target_node_kind, key) WHERE deleted_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE UNIQUE INDEX "IX_dependency_edges_active_endpoints" ON dependency_edges (source_node_id, target_node_id, relationship_type) WHERE ended_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_dependency_edges_created_by_user_id" ON dependency_edges (created_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_dependency_edges_ended_by_user_id" ON dependency_edges (ended_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_dependency_edges_source_node_id" ON dependency_edges (source_node_id) WHERE ended_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_dependency_edges_target_node_id" ON dependency_edges (target_node_id) WHERE ended_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_dispatch_control_records_created_at_id" ON dispatch_control_records (created_at, id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE UNIQUE INDEX "IX_dispatch_control_records_deduplication_key" ON dispatch_control_records (deduplication_key) WHERE processing_status = 0 AND deduplication_key IS NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_dispatch_control_records_processing_status_next_attempt_at_~" ON dispatch_control_records (processing_status, next_attempt_at, created_at) WHERE processing_status IN (0, 1);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_group_members_user_id" ON group_members (user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_groups_deleted_by_user_id" ON groups (deleted_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE UNIQUE INDEX "IX_groups_external_source_key" ON groups (external_source_key) WHERE deleted_at IS NULL AND external_source_key IS NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_groups_org_unit_id" ON groups (org_unit_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_inventory_audit_records_actor_user_id" ON inventory_audit_records (actor_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_inventory_audit_records_target_id_created_at" ON inventory_audit_records (target_id, created_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE UNIQUE INDEX "IX_lookup_options_taxonomy_preset_id_option_group_code" ON lookup_options (taxonomy_preset_id, option_group, code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_node_framework_tags_lookup_option_id" ON node_framework_tags (lookup_option_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_node_group_permissions_group_id" ON node_group_permissions (group_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_node_notification_subscriptions_user_id" ON node_notification_subscriptions (user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_node_owners_user_id" ON node_owners (user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE UNIQUE INDEX "IX_node_statuses_node_id" ON node_statuses (node_id) WHERE is_effective AND effective_to IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_node_statuses_node_id_effective_from" ON node_statuses (node_id, effective_from);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE UNIQUE INDEX "IX_node_statuses_node_id_status_source_source_id" ON node_statuses (node_id, status_source, source_id) WHERE NOT is_effective AND effective_to IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_nodes_component_type_id" ON nodes (component_type_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_nodes_custom_attributes" ON nodes USING gin (custom_attributes);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_nodes_deleted_by_user_id" ON nodes (deleted_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_nodes_fit_id" ON nodes (fit_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_nodes_lifecycle_option_id" ON nodes (lifecycle_option_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_nodes_management_id" ON nodes (management_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_nodes_org_unit_id" ON nodes (org_unit_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_nodes_solution_type_id" ON nodes (solution_type_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE UNIQUE INDEX "IX_notification_logs_dispatch_control_record_id_recipient_user~" ON notification_logs (dispatch_control_record_id, recipient_user_id, channel);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_notification_logs_recipient_user_id_created_at" ON notification_logs (recipient_user_id, created_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_org_units_deleted_by_user_id" ON org_units (deleted_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_org_units_parent_org_unit_id" ON org_units (parent_org_unit_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_outage_components_node_id" ON outage_components (node_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_outage_health_check_requests_node_id" ON outage_health_check_requests (node_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE UNIQUE INDEX "IX_outage_health_check_requests_outage_id_node_id" ON outage_health_check_requests (outage_id, node_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_outage_health_check_requests_requested_by_user_id" ON outage_health_check_requests (requested_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE UNIQUE INDEX "IX_outage_health_check_responses_request_id_responded_by_user_~" ON outage_health_check_responses (request_id, responded_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_outage_health_check_responses_responded_by_user_id" ON outage_health_check_responses (responded_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_outage_impact_snapshots_corrected_by_user_id" ON outage_impact_snapshots (corrected_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_outage_impact_snapshots_impacted_node_id" ON outage_impact_snapshots (impacted_node_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_outage_impact_snapshots_outage_id_impacted_node_id" ON outage_impact_snapshots (outage_id, impacted_node_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE UNIQUE INDEX "IX_outage_impact_snapshots_outage_id_root_node_id_impacted_nod~" ON outage_impact_snapshots (outage_id, root_node_id, impacted_node_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_outage_impact_snapshots_root_node_id" ON outage_impact_snapshots (root_node_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_outage_mutes_user_id" ON outage_mutes (user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_outage_updates_created_by_user_id" ON outage_updates (created_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_outage_updates_outage_id_created_at" ON outage_updates (outage_id, created_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_outages_created_by_user_id" ON outages (created_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_outages_deleted_by_user_id" ON outages (deleted_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_outages_resolved_at" ON outages (resolved_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_outages_resolved_by_user_id" ON outages (resolved_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_outages_starts_at" ON outages (starts_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE UNIQUE INDEX "IX_taxonomy_presets_code" ON taxonomy_presets (code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE UNIQUE INDEX "IX_taxonomy_presets_is_active" ON taxonomy_presets (is_active) WHERE is_active;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE UNIQUE INDEX "IX_ui_label_overrides_taxonomy_preset_id_entity_key" ON ui_label_overrides (taxonomy_preset_id, entity_key);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_users_deleted_by_user_id" ON users (deleted_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE UNIQUE INDEX "IX_users_external_subject_id" ON users (external_subject_id) WHERE deleted_at IS NULL AND external_subject_id IS NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE INDEX "IX_vendors_deleted_by_user_id" ON vendors (deleted_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    CREATE UNIQUE INDEX "IX_vendors_name" ON vendors (name) WHERE deleted_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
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
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229210749_InitialAccord') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261229210749_InitialAccord', '10.0.15');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230084947_HostingTypeRules') THEN
    ALTER TABLE dependency_edges DROP CONSTRAINT ck_dependency_edges_active_relationship;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230084947_HostingTypeRules') THEN
    CREATE TABLE hosting_type_rules (
        host_type_id uuid NOT NULL,
        hosted_type_id uuid NOT NULL,
        CONSTRAINT "PK_hosting_type_rules" PRIMARY KEY (host_type_id, hosted_type_id),
        CONSTRAINT "FK_hosting_type_rules_component_options_host_type_id" FOREIGN KEY (host_type_id) REFERENCES component_options (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_hosting_type_rules_component_options_hosted_type_id" FOREIGN KEY (hosted_type_id) REFERENCES component_options (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230084947_HostingTypeRules') THEN
    CREATE INDEX "IX_hosting_type_rules_hosted_type_id" ON hosting_type_rules (hosted_type_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230084947_HostingTypeRules') THEN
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
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230084947_HostingTypeRules') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261230084947_HostingTypeRules', '10.0.15');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261231183636_InventoryReview') THEN
    ALTER TABLE nodes ADD needs_approval boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261231183636_InventoryReview') THEN
    ALTER TABLE inventory_audit_records ADD actor_role character varying(80);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261231183636_InventoryReview') THEN
    INSERT INTO users (id, display_name, external_subject_id)
    SELECT '20000000-0000-0000-0000-000000000005', 'Impersonated IT analyst', 'analyst'
    WHERE EXISTS (SELECT 1 FROM users WHERE id = '20000000-0000-0000-0000-000000000001'
        AND external_subject_id = 'admin' AND deleted_at IS NULL)
      AND NOT EXISTS (SELECT 1 FROM users WHERE external_subject_id = 'analyst'
        OR id = '20000000-0000-0000-0000-000000000005');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261231183636_InventoryReview') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261231183636_InventoryReview', '10.0.15');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261231184253_GovernanceCampaigns') THEN
    CREATE TABLE attestation_campaigns (
        id uuid NOT NULL,
        title character varying(160) NOT NULL,
        org_unit_id uuid,
        due_date date NOT NULL,
        created_by_user_id uuid NOT NULL,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT "PK_attestation_campaigns" PRIMARY KEY (id),
        CONSTRAINT "FK_attestation_campaigns_org_units_org_unit_id" FOREIGN KEY (org_unit_id) REFERENCES org_units (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_attestation_campaigns_users_created_by_user_id" FOREIGN KEY (created_by_user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261231184253_GovernanceCampaigns') THEN
    CREATE TABLE attestation_reviews (
        campaign_id uuid NOT NULL,
        node_id uuid NOT NULL,
        decision character varying(32),
        comments character varying(1000),
        reviewed_by_user_id uuid,
        reviewed_at timestamp with time zone,
        CONSTRAINT "PK_attestation_reviews" PRIMARY KEY (campaign_id, node_id),
        CONSTRAINT ck_attestation_response CHECK ((decision IS NULL AND reviewed_at IS NULL AND reviewed_by_user_id IS NULL AND comments IS NULL)
    OR (decision IS NOT NULL AND decision IN ('ConfirmedAccurate', 'NeedsUpdate', 'RecommendRetire')
        AND reviewed_at IS NOT NULL AND reviewed_by_user_id IS NOT NULL)),
        CONSTRAINT "FK_attestation_reviews_attestation_campaigns_campaign_id" FOREIGN KEY (campaign_id) REFERENCES attestation_campaigns (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_attestation_reviews_nodes_node_id" FOREIGN KEY (node_id) REFERENCES nodes (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_attestation_reviews_users_reviewed_by_user_id" FOREIGN KEY (reviewed_by_user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261231184253_GovernanceCampaigns') THEN
    CREATE INDEX "IX_attestation_campaigns_created_by_user_id" ON attestation_campaigns (created_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261231184253_GovernanceCampaigns') THEN
    CREATE INDEX "IX_attestation_campaigns_org_unit_id" ON attestation_campaigns (org_unit_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261231184253_GovernanceCampaigns') THEN
    CREATE INDEX "IX_attestation_reviews_node_id" ON attestation_reviews (node_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261231184253_GovernanceCampaigns') THEN
    CREATE INDEX "IX_attestation_reviews_reviewed_by_user_id" ON attestation_reviews (reviewed_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261231184253_GovernanceCampaigns') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261231184253_GovernanceCampaigns', '10.0.15');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261231190835_PartnerOutageAlerts') THEN
    ALTER TABLE users ADD partner_outage_alerts boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261231190835_PartnerOutageAlerts') THEN
    UPDATE users SET partner_outage_alerts = true,
        email = COALESCE(NULLIF(btrim(email), ''), 'partner@example.test')
    WHERE id = '20000000-0000-0000-0000-000000000004'
        AND external_subject_id = 'partner' AND deleted_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261231190835_PartnerOutageAlerts') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261231190835_PartnerOutageAlerts', '10.0.15');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261231201546_ConnectionEncryptionRequirement') THEN
    ALTER TABLE dependency_edges ADD encryption_requirement character varying(80);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261231201546_ConnectionEncryptionRequirement') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261231201546_ConnectionEncryptionRequirement', '10.0.15');
    END IF;
END $EF$;
COMMIT;

