START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227070027_InventoryTaxonomy') THEN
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227070027_InventoryTaxonomy') THEN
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227070027_InventoryTaxonomy') THEN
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227070027_InventoryTaxonomy') THEN
    CREATE UNIQUE INDEX "IX_lookup_options_taxonomy_preset_id_option_group_code" ON lookup_options (taxonomy_preset_id, option_group, code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227070027_InventoryTaxonomy') THEN
    CREATE INDEX "IX_node_framework_tags_lookup_option_id" ON node_framework_tags (lookup_option_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227070027_InventoryTaxonomy') THEN
    CREATE UNIQUE INDEX "IX_taxonomy_presets_code" ON taxonomy_presets (code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227070027_InventoryTaxonomy') THEN
    CREATE UNIQUE INDEX "IX_taxonomy_presets_is_active" ON taxonomy_presets (is_active) WHERE is_active;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227070027_InventoryTaxonomy') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261227070027_InventoryTaxonomy', '10.0.15');
    END IF;
END $EF$;
COMMIT;

