-- Apply once after 004-demo-rbac.sql.
BEGIN;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM demo_schema_version WHERE id = 1 AND version = 4) THEN
        RAISE EXCEPTION 'Expected demo schema version 4 before this upgrade';
    END IF;
END $$;

CREATE TABLE demo_incident_updates (
    id uuid PRIMARY KEY,
    incident_id uuid NOT NULL REFERENCES demo_outages(id) ON DELETE RESTRICT,
    message varchar(2000) NOT NULL CHECK (length(trim(message)) > 0),
    created_at timestamptz NOT NULL,
    created_by varchar(40) NOT NULL
);
CREATE INDEX demo_incident_updates_timeline_idx ON demo_incident_updates (incident_id, created_at, id);

UPDATE demo_schema_version SET version = 5 WHERE id = 1;
COMMIT;
