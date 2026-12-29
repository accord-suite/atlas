#!/bin/sh
set -eu

for file in /opt/accord/db-init/0*.sql; do
    psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" -f "$file"
done
psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" -f /opt/accord/inventory-personas.sql
psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" <<'SQL'
UPDATE users SET email = external_subject_id || '@example.test'
WHERE external_subject_id IN ('admin', 'incident', 'desk', 'partner');
INSERT INTO node_owners (node_id, user_id, owner_type)
VALUES ('40000000-0000-0000-0000-000000000002', '20000000-0000-0000-0000-000000000001', 1)
ON CONFLICT DO NOTHING;
SQL
