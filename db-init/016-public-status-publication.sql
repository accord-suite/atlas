START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228001959_PublicStatusPublication') THEN
    ALTER TABLE dispatch_control_records ADD deduplication_key character varying(100);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228001959_PublicStatusPublication') THEN
    CREATE UNIQUE INDEX "IX_dispatch_control_records_deduplication_key" ON dispatch_control_records (deduplication_key) WHERE processing_status = 0 AND deduplication_key IS NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228001959_PublicStatusPublication') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261228001959_PublicStatusPublication', '10.0.15');
    END IF;
END $EF$;
COMMIT;
