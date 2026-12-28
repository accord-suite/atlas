START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228071628_TechnologySublayer') THEN
    ALTER TABLE component_profiles ADD technology_sublayer smallint;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228071628_TechnologySublayer') THEN
    ALTER TABLE component_profiles ADD CONSTRAINT ck_component_profiles_technology_sublayer CHECK (technology_sublayer IS NULL OR technology_sublayer BETWEEN 1 AND 2);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228071628_TechnologySublayer') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261228071628_TechnologySublayer', '10.0.15');
    END IF;
END $EF$;
COMMIT;
