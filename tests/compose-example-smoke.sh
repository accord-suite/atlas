#!/bin/sh
set -eu

cd "$(dirname "$0")/.."
root=$PWD
temp_dir=$(mktemp -d "${TMPDIR:-/tmp}/accord-compose-test.XXXXXX")
suffix=$(printf '%s' "${temp_dir##*.}" | tr '[:upper:]' '[:lower:]')
project="accord-compose-test-$suffix"
existing_project="accord-compose-existing-$suffix"

compose() {
    docker compose -p "$project" -f "$temp_dir/compose.example.yml" -f "$temp_dir/override.yml" "$@"
}
existing_compose() {
    docker compose -p "$existing_project" -f "$temp_dir/compose.example.yml" -f "$temp_dir/override.yml" "$@"
}
cleanup() {
    result=$?
    trap - EXIT
    cleanup_failed=false
    compose down --volumes || cleanup_failed=true
    existing_compose down --volumes || cleanup_failed=true
    if [ "$cleanup_failed" = true ]; then
        echo "Test project cleanup failed; inspect $project and $existing_project." >&2
        exit 1
    fi
    rm -f "$temp_dir/compose.example.yml" "$temp_dir/override.yml" "$temp_dir/cookies" "$temp_dir/failure.log"
    rmdir "$temp_dir"
    exit "$result"
}
for name in "$project" "$existing_project"; do
    if [ -n "$(docker ps -aq --filter "label=com.docker.compose.project=$name")" ] ||
       [ -n "$(docker volume ls -q --filter "label=com.docker.compose.project=$name")" ]; then
        echo "Refusing to use existing Compose project $name." >&2
        rmdir "$temp_dir"
        exit 1
    fi
done
cp "$root/compose.example.yml" "$temp_dir/compose.example.yml"
cat >"$temp_dir/override.yml" <<'YAML'
services:
  api:
    ports: !override ["127.0.0.1::8080"]
  mailpit:
    ports: !reset []
YAML
trap cleanup EXIT

if ! compose up -d --wait --wait-timeout 180; then
    compose logs --tail 100 initialize db
    exit 1
fi
compose exec -T db psql -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -Atqc \
    "SELECT EXISTS (SELECT 1 FROM node_owners WHERE node_id = '40000000-0000-0000-0000-000000000002' AND user_id = '20000000-0000-0000-0000-000000000001' AND owner_type = 1)" |
    grep -qx t
compose exec -T db psql -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -Atqc \
    'SELECT count(*) FROM "__EFDemoMigrationsHistory"' | grep -qx 1
ready=false
for attempt in $(seq 1 60); do
    if compose exec -T web wget -qO- http://127.0.0.1:8080/health/ready 2>/dev/null | grep -qx Healthy &&
       compose exec -T worker test -s /var/lib/accord/public-status/index.html; then
        ready=true
        break
    fi
    sleep 2
done
if [ "$ready" != true ]; then
    compose logs --tail 50 initialize api worker
    echo "The standalone application did not become ready." >&2
    exit 1
fi

compose exec -T db psql -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -c \
    "DELETE FROM node_owners WHERE node_id = '40000000-0000-0000-0000-000000000002' AND user_id = '20000000-0000-0000-0000-000000000001' AND owner_type = 1"
compose run --rm --no-deps initialize
compose exec -T db psql -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -Atqc \
    "SELECT count(*) FROM node_owners" | grep -qx 0

compose stop worker
compose exec -T db psql -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -c \
    'DROP TABLE demo_incident_updates, demo_node_group_permissions, demo_dependencies, demo_outages, demo_nodes, demo_settings, demo_schema_version; DELETE FROM "__EFDemoMigrationsHistory";'
port=$(docker inspect --format '{{(index (index .NetworkSettings.Ports "8080/tcp") 0).HostPort}}' "$(compose ps -q api)")
curl -fsS "http://127.0.0.1:$port/api/system/update/status" | grep -q '"UpdateRequired"'
curl -fsS -c "$temp_dir/cookies" -H 'Origin: http://127.0.0.1:5187' -H 'Content-Type: application/json' \
    --data '{"personaId":"admin"}' "http://127.0.0.1:$port/api/demo/session" | grep -q SystemAdmin
unconfirmed=$(curl -sS -o /dev/null -w '%{http_code}' -b "$temp_dir/cookies" \
    -H 'Origin: http://127.0.0.1:5187' -H 'Content-Type: application/json' \
    --data '{"backupConfirmed":false}' "http://127.0.0.1:$port/api/system/update")
if [ "$unconfirmed" != 400 ]; then
    echo "The update must require backup confirmation (HTTP $unconfirmed)." >&2
    exit 1
fi
status=$(curl -sS -o /dev/null -w '%{http_code}' -b "$temp_dir/cookies" \
    -H 'Origin: http://127.0.0.1:5187' -H 'Content-Type: application/json' \
    --data '{"backupConfirmed":true}' "http://127.0.0.1:$port/api/system/update")
if [ "$status" != 204 ]; then
    echo "The administrator update returned HTTP $status." >&2
    exit 1
fi
curl -fsS "http://127.0.0.1:$port/api/system/update/status" | grep -q '"Current"'

existing_compose up -d --wait --wait-timeout 180 db
existing_compose exec -T db psql -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 <<'SQL'
CREATE SCHEMA bootstrap_test;
CREATE FUNCTION bootstrap_test.fail_inventory() RETURNS event_trigger LANGUAGE plpgsql AS $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_event_trigger_ddl_commands() WHERE object_identity = 'public.nodes') THEN
        RAISE EXCEPTION 'injected bootstrap failure';
    END IF;
END $$;
CREATE EVENT TRIGGER bootstrap_test_failure ON ddl_command_end EXECUTE FUNCTION bootstrap_test.fail_inventory();
SQL
if existing_compose run --rm --no-deps initialize >"$temp_dir/failure.log" 2>&1; then
    echo "The injected initialization failure was not reported." >&2
    exit 1
fi
if ! grep -q 'injected bootstrap failure' "$temp_dir/failure.log"; then
    cat "$temp_dir/failure.log" >&2
    echo "Initialization failed for an unexpected reason." >&2
    exit 1
fi
existing_compose exec -T db psql -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -Atqc \
    "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p', 'v', 'm', 'S', 'f')" |
    grep -qx 0
existing_compose exec -T db psql -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 \
    -c "DROP EVENT TRIGGER bootstrap_test_failure; DROP SCHEMA bootstrap_test CASCADE;"
existing_compose exec -T db psql -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 \
    -c "CREATE TABLE existing_data (value text); INSERT INTO existing_data VALUES ('preserved');"
existing_compose run --rm --no-deps initialize
existing_compose exec -T db psql -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -Atqc \
    "SELECT value FROM existing_data" | grep -qx preserved
existing_compose exec -T db psql -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -Atqc \
    "SELECT to_regclass('public.node_owners') IS NULL" | grep -qx t
echo "Standalone Compose initialization and existing-data checks passed."
