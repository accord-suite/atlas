-- Apply once after 002-demo-outages.sql.
BEGIN;

CREATE TABLE demo_schema_version (
    id integer PRIMARY KEY CHECK (id = 1),
    version integer NOT NULL CHECK (version > 0)
);
INSERT INTO demo_schema_version (id, version) VALUES (1, 3);

COMMIT;
