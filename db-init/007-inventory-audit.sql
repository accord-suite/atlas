START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227065147_InventoryAudit') THEN
    CREATE TABLE inventory_audit_records (
        id uuid NOT NULL,
        actor_user_id uuid NOT NULL,
        target_id uuid NOT NULL,
        related_id uuid,
        action character varying(80) NOT NULL,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT "PK_inventory_audit_records" PRIMARY KEY (id),
        CONSTRAINT "FK_inventory_audit_records_users_actor_user_id" FOREIGN KEY (actor_user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227065147_InventoryAudit') THEN
    CREATE INDEX "IX_inventory_audit_records_actor_user_id" ON inventory_audit_records (actor_user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227065147_InventoryAudit') THEN
    CREATE INDEX "IX_inventory_audit_records_target_id_created_at" ON inventory_audit_records (target_id, created_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227065147_InventoryAudit') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261227065147_InventoryAudit', '10.0.15');
    END IF;
END $EF$;
COMMIT;

