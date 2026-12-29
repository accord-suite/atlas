START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228191737_ComponentCatalog') THEN
    ALTER TABLE nodes ADD component_type_id uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228191737_ComponentCatalog') THEN
    ALTER TABLE nodes ADD environment_name character varying(50);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228191737_ComponentCatalog') THEN
    ALTER TABLE nodes ADD fit_id uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228191737_ComponentCatalog') THEN
    ALTER TABLE nodes ADD lifecycle_option_id uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228191737_ComponentCatalog') THEN
    ALTER TABLE nodes ADD management_id uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228191737_ComponentCatalog') THEN
    ALTER TABLE nodes ADD solution_type_id uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228191737_ComponentCatalog') THEN
    ALTER TABLE nodes ADD technical_contact character varying(256);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228191737_ComponentCatalog') THEN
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228191737_ComponentCatalog') THEN
    CREATE INDEX "IX_nodes_component_type_id" ON nodes (component_type_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228191737_ComponentCatalog') THEN
    CREATE INDEX "IX_nodes_fit_id" ON nodes (fit_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228191737_ComponentCatalog') THEN
    CREATE INDEX "IX_nodes_lifecycle_option_id" ON nodes (lifecycle_option_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228191737_ComponentCatalog') THEN
    CREATE INDEX "IX_nodes_management_id" ON nodes (management_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228191737_ComponentCatalog') THEN
    CREATE INDEX "IX_nodes_solution_type_id" ON nodes (solution_type_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228191737_ComponentCatalog') THEN
    CREATE UNIQUE INDEX "IX_component_options_group_name" ON component_options ("group", name);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228191737_ComponentCatalog') THEN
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
    UPDATE nodes node SET lifecycle_option_id = option.id
    FROM component_options option
    WHERE option."group" = 'lifecycle' AND option.name =
        CASE node.lifecycle_stage
            WHEN 0 THEN 'Pre-Release' WHEN 1 THEN 'Mature'
            WHEN 2 THEN 'Deprecated' WHEN 3 THEN 'End of Life'
        END;
    UPDATE nodes node SET management_id = option.id
    FROM application_profiles profile, component_options option
    WHERE profile.node_id = node.id AND option."group" = 'management'
        AND option.name = CASE WHEN profile.is_centrally_managed THEN 'Managed' ELSE 'Unknown' END;
    UPDATE nodes node SET fit_id = option.id
    FROM application_profiles profile, component_options option
    WHERE profile.node_id = node.id AND option."group" = 'fit'
        AND lower(btrim(option.name)) = lower(btrim(profile.technical_fit));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228191737_ComponentCatalog') THEN
    ALTER TABLE nodes ADD CONSTRAINT "FK_nodes_component_options_component_type_id" FOREIGN KEY (component_type_id) REFERENCES component_options (id) ON DELETE RESTRICT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228191737_ComponentCatalog') THEN
    ALTER TABLE nodes ADD CONSTRAINT "FK_nodes_component_options_fit_id" FOREIGN KEY (fit_id) REFERENCES component_options (id) ON DELETE RESTRICT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228191737_ComponentCatalog') THEN
    ALTER TABLE nodes ADD CONSTRAINT "FK_nodes_component_options_lifecycle_option_id" FOREIGN KEY (lifecycle_option_id) REFERENCES component_options (id) ON DELETE RESTRICT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228191737_ComponentCatalog') THEN
    ALTER TABLE nodes ADD CONSTRAINT "FK_nodes_component_options_management_id" FOREIGN KEY (management_id) REFERENCES component_options (id) ON DELETE RESTRICT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228191737_ComponentCatalog') THEN
    ALTER TABLE nodes ADD CONSTRAINT "FK_nodes_component_options_solution_type_id" FOREIGN KEY (solution_type_id) REFERENCES component_options (id) ON DELETE RESTRICT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228191737_ComponentCatalog') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261228191737_ComponentCatalog', '10.0.15');
    END IF;
END $EF$;
COMMIT;

