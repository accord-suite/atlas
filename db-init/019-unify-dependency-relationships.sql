START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228190000_UnifyDependencyRelationships') THEN
    DO $$
    BEGIN
        IF EXISTS (
            SELECT 1 FROM dependency_edges hosted
            JOIN dependency_edges dependency
                ON dependency.source_node_id = hosted.source_node_id
                AND dependency.target_node_id = hosted.target_node_id
                AND dependency.ended_at IS NULL
                AND dependency.relationship_type = 1
            WHERE hosted.ended_at IS NULL AND hosted.relationship_type = 2
        ) THEN
            RAISE EXCEPTION 'Cannot unify dependencies: active Depends on and Hosted on relationships share endpoints. Reconcile them before retrying.';
        END IF;
    END $$;
    UPDATE dependency_edges
    SET relationship_type = 1, edge_severity = 1
    WHERE ended_at IS NULL AND relationship_type = 2;
    ALTER TABLE dependency_edges ADD CONSTRAINT ck_dependency_edges_active_relationship
        CHECK (ended_at IS NOT NULL OR relationship_type = 1);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228190000_UnifyDependencyRelationships') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261228190000_UnifyDependencyRelationships', '10.0.15');
    END IF;
END $EF$;
COMMIT;

