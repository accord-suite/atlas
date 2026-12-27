CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227061036_InitialInventory') THEN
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227061036_InitialInventory') THEN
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227061036_InitialInventory') THEN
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227061036_InitialInventory') THEN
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
        CONSTRAINT "FK_nodes_org_units_org_unit_id" FOREIGN KEY (org_unit_id) REFERENCES org_units (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_nodes_users_deleted_by_user_id" FOREIGN KEY (deleted_by_user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227061036_InitialInventory') THEN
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227061036_InitialInventory') THEN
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227061036_InitialInventory') THEN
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227061036_InitialInventory') THEN
    CREATE INDEX "IX_group_members_user_id" ON group_members (user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227061036_InitialInventory') THEN
    CREATE INDEX "IX_groups_deleted_by_user_id" ON groups (deleted_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227061036_InitialInventory') THEN
    CREATE UNIQUE INDEX "IX_groups_external_source_key" ON groups (external_source_key) WHERE deleted_at IS NULL AND external_source_key IS NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227061036_InitialInventory') THEN
    CREATE INDEX "IX_groups_org_unit_id" ON groups (org_unit_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227061036_InitialInventory') THEN
    CREATE INDEX "IX_node_group_permissions_group_id" ON node_group_permissions (group_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227061036_InitialInventory') THEN
    CREATE INDEX "IX_node_owners_user_id" ON node_owners (user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227061036_InitialInventory') THEN
    CREATE INDEX "IX_nodes_custom_attributes" ON nodes USING gin (custom_attributes);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227061036_InitialInventory') THEN
    CREATE INDEX "IX_nodes_deleted_by_user_id" ON nodes (deleted_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227061036_InitialInventory') THEN
    CREATE INDEX "IX_nodes_org_unit_id" ON nodes (org_unit_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227061036_InitialInventory') THEN
    CREATE INDEX "IX_org_units_deleted_by_user_id" ON org_units (deleted_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227061036_InitialInventory') THEN
    CREATE INDEX "IX_org_units_parent_org_unit_id" ON org_units (parent_org_unit_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227061036_InitialInventory') THEN
    CREATE INDEX "IX_users_deleted_by_user_id" ON users (deleted_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227061036_InitialInventory') THEN
    CREATE UNIQUE INDEX "IX_users_external_subject_id" ON users (external_subject_id) WHERE deleted_at IS NULL AND external_subject_id IS NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227061036_InitialInventory') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261227061036_InitialInventory', '10.0.15');
    END IF;
END $EF$;
COMMIT;

