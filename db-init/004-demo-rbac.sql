-- Apply once after 003-demo-version.sql.
BEGIN;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM demo_schema_version WHERE id = 1 AND version = 3) THEN
        RAISE EXCEPTION 'Expected demo schema version 3 before this upgrade';
    END IF;
END $$;

CREATE TABLE demo_node_group_permissions (
    node_id uuid NOT NULL REFERENCES demo_nodes(id) ON DELETE RESTRICT,
    group_key varchar(40) NOT NULL CHECK (group_key = 'partners'),
    access_level smallint NOT NULL CHECK (access_level BETWEEN 1 AND 4),
    PRIMARY KEY (node_id, group_key)
);

INSERT INTO demo_node_group_permissions (node_id, group_key, access_level)
SELECT id, 'partners', 1 FROM demo_nodes WHERE id IN (
    '01900000-0000-7000-8000-000000000001',
    '01900000-0000-7000-8000-000000000002',
    '01900000-0000-7000-8000-000000000003',
    '01900000-0000-7000-8000-000000000004'
);

UPDATE demo_schema_version SET version = 4 WHERE id = 1 AND version = 3;
COMMIT;
