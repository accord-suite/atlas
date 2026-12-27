START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227070735_InventoryDisplayContracts') THEN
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227070735_InventoryDisplayContracts') THEN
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
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227070735_InventoryDisplayContracts') THEN
    CREATE INDEX "IX_custom_field_definitions_deleted_by_user_id" ON custom_field_definitions (deleted_by_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227070735_InventoryDisplayContracts') THEN
    CREATE UNIQUE INDEX "IX_custom_field_definitions_target_node_kind_key" ON custom_field_definitions (target_node_kind, key) WHERE deleted_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227070735_InventoryDisplayContracts') THEN
    CREATE UNIQUE INDEX "IX_ui_label_overrides_taxonomy_preset_id_entity_key" ON ui_label_overrides (taxonomy_preset_id, entity_key);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227070735_InventoryDisplayContracts') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261227070735_InventoryDisplayContracts', '10.0.15');
    END IF;
END $EF$;
COMMIT;

