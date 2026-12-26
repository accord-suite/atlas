-- Apply once after 001-demo.sql to the dedicated demo database.
BEGIN;

CREATE TABLE demo_outages (
    id uuid PRIMARY KEY,
    node_id uuid NOT NULL REFERENCES demo_nodes(id) ON DELETE RESTRICT,
    title varchar(160) NOT NULL CHECK (length(trim(title)) > 0),
    severity varchar(8) NOT NULL CHECK (severity IN ('Degraded', 'Outage')),
    created_at timestamptz NOT NULL,
    created_by varchar(40) NOT NULL,
    resolved_at timestamptz,
    resolved_by varchar(40),
    CHECK ((resolved_at IS NULL) = (resolved_by IS NULL))
);
CREATE INDEX demo_outages_active_idx ON demo_outages (node_id) WHERE resolved_at IS NULL;

COMMIT;
