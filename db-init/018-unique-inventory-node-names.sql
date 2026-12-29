START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228181803_UniqueInventoryNodeNames') THEN
    CREATE UNIQUE INDEX "IX_nodes_unique_active_name"
    ON nodes (lower(btrim(name))) WHERE deleted_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228181803_UniqueInventoryNodeNames') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261228181803_UniqueInventoryNodeNames', '10.0.15');
    END IF;
END $EF$;
COMMIT;

