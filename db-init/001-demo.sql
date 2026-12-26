-- Run explicitly against a dedicated demo database. The API does not run DDL.
BEGIN;

CREATE TABLE demo_nodes (
    id uuid PRIMARY KEY,
    name varchar(200) NOT NULL,
    kind varchar(40) NOT NULL,
    layer integer NOT NULL CHECK (layer BETWEEN 1 AND 3),
    is_database boolean NOT NULL DEFAULT false
);
CREATE UNIQUE INDEX demo_nodes_name_idx ON demo_nodes (lower(name));
CREATE UNIQUE INDEX demo_nodes_database_idx ON demo_nodes (is_database) WHERE is_database;

CREATE TABLE demo_dependencies (
    source_id uuid NOT NULL REFERENCES demo_nodes(id) ON DELETE RESTRICT,
    target_id uuid NOT NULL REFERENCES demo_nodes(id) ON DELETE RESTRICT,
    severity varchar(4) NOT NULL CHECK (severity IN ('Hard', 'Soft')),
    PRIMARY KEY (source_id, target_id),
    CHECK (source_id <> target_id)
);

CREATE TABLE demo_settings (
    id integer PRIMARY KEY CHECK (id = 1),
    outage_active boolean NOT NULL
);

INSERT INTO demo_nodes (id, name, kind, layer, is_database) VALUES
('01900000-0000-7000-8000-000000000001', 'Demo database', 'TechComponent', 1, true),
('01900000-0000-7000-8000-000000000002', 'Student portal', 'UserApplication', 2, false),
('01900000-0000-7000-8000-000000000003', 'Course catalogue', 'UserApplication', 2, false),
('01900000-0000-7000-8000-000000000004', 'Student services', 'BusinessService', 3, false);
INSERT INTO demo_dependencies (source_id, target_id, severity) VALUES
('01900000-0000-7000-8000-000000000001', '01900000-0000-7000-8000-000000000002', 'Hard'),
('01900000-0000-7000-8000-000000000001', '01900000-0000-7000-8000-000000000003', 'Soft'),
('01900000-0000-7000-8000-000000000002', '01900000-0000-7000-8000-000000000004', 'Hard');
INSERT INTO demo_settings (id, outage_active) VALUES (1, false);

COMMIT;
