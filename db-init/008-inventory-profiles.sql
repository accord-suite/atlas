START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227065432_InventoryProfiles') THEN
    CREATE TABLE component_profiles (
        node_id uuid NOT NULL,
        hostname_or_fqdn text,
        ip_or_subnet text,
        os_platform text,
        hosting_location text,
        patch_window text,
        monitoring_url text,
        CONSTRAINT "PK_component_profiles" PRIMARY KEY (node_id),
        CONSTRAINT "FK_component_profiles_nodes_node_id" FOREIGN KEY (node_id) REFERENCES nodes (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227065432_InventoryProfiles') THEN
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227065432_InventoryProfiles') THEN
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227065432_InventoryProfiles') THEN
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227065432_InventoryProfiles') THEN
    CREATE INDEX "IX_application_profiles_vendor_id" ON application_profiles (vendor_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227065432_InventoryProfiles') THEN
    CREATE INDEX "IX_vendors_deleted_by_user_id" ON vendors (deleted_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227065432_InventoryProfiles') THEN
    CREATE UNIQUE INDEX "IX_vendors_name" ON vendors (name) WHERE deleted_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227065432_InventoryProfiles') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261227065432_InventoryProfiles', '10.0.15');
    END IF;
END $EF$;
COMMIT;

