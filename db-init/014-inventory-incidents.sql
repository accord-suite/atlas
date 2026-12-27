START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
    CREATE TABLE dispatch_control_records (
        id uuid NOT NULL,
        event_type character varying(100) NOT NULL,
        aggregate_id uuid NOT NULL,
        payload jsonb NOT NULL,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT "PK_dispatch_control_records" PRIMARY KEY (id),
        CONSTRAINT ck_dispatch_control_records_event_type CHECK (length(trim(event_type)) > 0)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
    CREATE TABLE outages (
        id uuid NOT NULL,
        title character varying(160) NOT NULL,
        description character varying(4000),
        outage_type smallint NOT NULL,
        severity smallint NOT NULL,
        frequency smallint NOT NULL,
        starts_at timestamp with time zone NOT NULL,
        ends_at timestamp with time zone,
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
    CREATE INDEX "IX_dispatch_control_records_created_at_id" ON dispatch_control_records (created_at, id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
    CREATE INDEX "IX_outage_components_node_id" ON outage_components (node_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
    CREATE INDEX "IX_outage_health_check_requests_node_id" ON outage_health_check_requests (node_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
    CREATE UNIQUE INDEX "IX_outage_health_check_requests_outage_id_node_id" ON outage_health_check_requests (outage_id, node_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
    CREATE INDEX "IX_outage_health_check_requests_requested_by_user_id" ON outage_health_check_requests (requested_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
    CREATE UNIQUE INDEX "IX_outage_health_check_responses_request_id_responded_by_user_~" ON outage_health_check_responses (request_id, responded_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
    CREATE INDEX "IX_outage_health_check_responses_responded_by_user_id" ON outage_health_check_responses (responded_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
    CREATE INDEX "IX_outage_impact_snapshots_corrected_by_user_id" ON outage_impact_snapshots (corrected_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
    CREATE INDEX "IX_outage_impact_snapshots_impacted_node_id" ON outage_impact_snapshots (impacted_node_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
    CREATE INDEX "IX_outage_impact_snapshots_outage_id_impacted_node_id" ON outage_impact_snapshots (outage_id, impacted_node_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
    CREATE UNIQUE INDEX "IX_outage_impact_snapshots_outage_id_root_node_id_impacted_nod~" ON outage_impact_snapshots (outage_id, root_node_id, impacted_node_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
    CREATE INDEX "IX_outage_impact_snapshots_root_node_id" ON outage_impact_snapshots (root_node_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
    CREATE INDEX "IX_outage_updates_created_by_user_id" ON outage_updates (created_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
    CREATE INDEX "IX_outage_updates_outage_id_created_at" ON outage_updates (outage_id, created_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
    CREATE INDEX "IX_outages_created_by_user_id" ON outages (created_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
    CREATE INDEX "IX_outages_deleted_by_user_id" ON outages (deleted_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
    CREATE INDEX "IX_outages_resolved_at" ON outages (resolved_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
    CREATE INDEX "IX_outages_resolved_by_user_id" ON outages (resolved_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
    CREATE INDEX "IX_outages_starts_at" ON outages (starts_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227233440_InventoryIncidents') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261227233440_InventoryIncidents', '10.0.15');
    END IF;
END $EF$;
COMMIT;
