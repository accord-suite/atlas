START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227194910_InventoryGraphAndStatus') THEN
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227194910_InventoryGraphAndStatus') THEN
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227194910_InventoryGraphAndStatus') THEN
    CREATE UNIQUE INDEX "IX_dependency_edges_active_endpoints" ON dependency_edges (source_node_id, target_node_id, relationship_type) WHERE ended_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227194910_InventoryGraphAndStatus') THEN
    CREATE INDEX "IX_dependency_edges_created_by_user_id" ON dependency_edges (created_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227194910_InventoryGraphAndStatus') THEN
    CREATE INDEX "IX_dependency_edges_ended_by_user_id" ON dependency_edges (ended_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227194910_InventoryGraphAndStatus') THEN
    CREATE INDEX "IX_dependency_edges_source_node_id" ON dependency_edges (source_node_id) WHERE ended_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227194910_InventoryGraphAndStatus') THEN
    CREATE INDEX "IX_dependency_edges_target_node_id" ON dependency_edges (target_node_id) WHERE ended_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227194910_InventoryGraphAndStatus') THEN
    CREATE UNIQUE INDEX "IX_node_statuses_node_id" ON node_statuses (node_id) WHERE is_effective AND effective_to IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227194910_InventoryGraphAndStatus') THEN
    CREATE INDEX "IX_node_statuses_node_id_effective_from" ON node_statuses (node_id, effective_from);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227194910_InventoryGraphAndStatus') THEN
    CREATE UNIQUE INDEX "IX_node_statuses_node_id_status_source_source_id" ON node_statuses (node_id, status_source, source_id) WHERE NOT is_effective AND effective_to IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227194910_InventoryGraphAndStatus') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261227194910_InventoryGraphAndStatus', '10.0.15');
    END IF;
END $EF$;
COMMIT;

