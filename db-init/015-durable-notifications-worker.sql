START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227235250_DurableNotificationsAndWorker') THEN
    ALTER TABLE outages ADD activated_at timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227235250_DurableNotificationsAndWorker') THEN
    UPDATE outages
    SET activated_at = starts_at
    WHERE activated_at IS NULL
        AND starts_at <= now()
        AND resolved_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227235250_DurableNotificationsAndWorker') THEN
    ALTER TABLE dispatch_control_records ADD attempt_count integer NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227235250_DurableNotificationsAndWorker') THEN
    ALTER TABLE dispatch_control_records ADD completed_at timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227235250_DurableNotificationsAndWorker') THEN
    ALTER TABLE dispatch_control_records ADD last_error character varying(2000);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227235250_DurableNotificationsAndWorker') THEN
    ALTER TABLE dispatch_control_records ADD next_attempt_at timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227235250_DurableNotificationsAndWorker') THEN
    ALTER TABLE dispatch_control_records ADD processing_started_at timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227235250_DurableNotificationsAndWorker') THEN
    ALTER TABLE dispatch_control_records ADD processing_status smallint NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227235250_DurableNotificationsAndWorker') THEN
    CREATE TABLE node_notification_subscriptions (
        node_id uuid NOT NULL,
        user_id uuid NOT NULL,
        outage_email_enabled boolean NOT NULL,
        health_check_email_enabled boolean NOT NULL,
        CONSTRAINT "PK_node_notification_subscriptions" PRIMARY KEY (node_id, user_id),
        CONSTRAINT "FK_node_notification_subscriptions_nodes_node_id" FOREIGN KEY (node_id) REFERENCES nodes (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_node_notification_subscriptions_users_user_id" FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227235250_DurableNotificationsAndWorker') THEN
    CREATE TABLE notification_logs (
        id uuid NOT NULL,
        dispatch_control_record_id uuid NOT NULL,
        recipient_user_id uuid NOT NULL,
        channel smallint NOT NULL,
        status smallint NOT NULL,
        attempt_count integer NOT NULL,
        last_error character varying(2000),
        created_at timestamp with time zone NOT NULL,
        sent_at timestamp with time zone,
        CONSTRAINT "PK_notification_logs" PRIMARY KEY (id),
        CONSTRAINT ck_notification_logs_attempts CHECK (attempt_count >= 0),
        CONSTRAINT ck_notification_logs_channel CHECK (channel BETWEEN 1 AND 2),
        CONSTRAINT ck_notification_logs_error CHECK (last_error IS NULL OR length(last_error) <= 2000),
        CONSTRAINT ck_notification_logs_status CHECK (status BETWEEN 0 AND 3),
        CONSTRAINT "FK_notification_logs_dispatch_control_records_dispatch_control~" FOREIGN KEY (dispatch_control_record_id) REFERENCES dispatch_control_records (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_notification_logs_users_recipient_user_id" FOREIGN KEY (recipient_user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227235250_DurableNotificationsAndWorker') THEN
    CREATE TABLE outage_mutes (
        outage_id uuid NOT NULL,
        user_id uuid NOT NULL,
        muted_until timestamp with time zone,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT "PK_outage_mutes" PRIMARY KEY (outage_id, user_id),
        CONSTRAINT "FK_outage_mutes_outages_outage_id" FOREIGN KEY (outage_id) REFERENCES outages (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_outage_mutes_users_user_id" FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227235250_DurableNotificationsAndWorker') THEN
    CREATE INDEX "IX_dispatch_control_records_processing_status_next_attempt_at_~" ON dispatch_control_records (processing_status, next_attempt_at, created_at) WHERE processing_status IN (0, 1);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227235250_DurableNotificationsAndWorker') THEN
    ALTER TABLE dispatch_control_records ADD CONSTRAINT ck_dispatch_control_records_attempts CHECK (attempt_count >= 0);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227235250_DurableNotificationsAndWorker') THEN
    ALTER TABLE dispatch_control_records ADD CONSTRAINT ck_dispatch_control_records_error CHECK (last_error IS NULL OR length(last_error) <= 2000);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227235250_DurableNotificationsAndWorker') THEN
    ALTER TABLE dispatch_control_records ADD CONSTRAINT ck_dispatch_control_records_status CHECK (processing_status BETWEEN 0 AND 3);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227235250_DurableNotificationsAndWorker') THEN
    CREATE INDEX "IX_node_notification_subscriptions_user_id" ON node_notification_subscriptions (user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227235250_DurableNotificationsAndWorker') THEN
    CREATE UNIQUE INDEX "IX_notification_logs_dispatch_control_record_id_recipient_user~" ON notification_logs (dispatch_control_record_id, recipient_user_id, channel);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227235250_DurableNotificationsAndWorker') THEN
    CREATE INDEX "IX_notification_logs_recipient_user_id_created_at" ON notification_logs (recipient_user_id, created_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227235250_DurableNotificationsAndWorker') THEN
    CREATE INDEX "IX_outage_mutes_user_id" ON outage_mutes (user_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227235250_DurableNotificationsAndWorker') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261227235250_DurableNotificationsAndWorker', '10.0.15');
    END IF;
END $EF$;
COMMIT;
