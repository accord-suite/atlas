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
check_pull_policy() {
    awk -v expected="$1" '
        /^  [[:alnum:]_-]+:$/ {
            service = $1
            sub(/:$/, "", service)
            selected = service == "initialize" || service == "api" || service == "web" || service == "worker"
        }
        selected && $1 == "pull_policy:" {
            if ($2 != expected) {
                print service " has unexpected pull policy " $2 > "/dev/stderr"
                exit 1
            }
            count++
        }
        END { if (count != 4) exit 1 }
    '
}
cat >"$temp_dir/override.yml" <<'YAML'
services:
  api:
    ports: !override ["127.0.0.1::8080"]
  mailpit:
    ports: !reset []
YAML
trap cleanup EXIT
(unset ACCORD_PULL_POLICY; docker compose -f "$temp_dir/compose.example.yml" config) | check_pull_policy always
ACCORD_PULL_POLICY=never docker compose -f "$temp_dir/compose.example.yml" config | check_pull_policy never

if ! compose up -d --wait --wait-timeout 180; then
    compose logs --tail 100 initialize db
    exit 1
fi
compose exec -T db psql -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -Atqc \
    'SELECT count(*) FROM nodes' | grep -qx 0
compose exec -T db psql -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -Atqc \
    'SELECT count(*) FROM "__EFMigrationsHistory"' | grep -qx 1
compose exec -T db psql -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -Atqc \
    "SELECT count(*) FROM users WHERE external_subject_id IN ('admin', 'incident', 'desk', 'partner')" | grep -qx 4
compose exec -T db psql -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -Atqc \
    "SELECT to_regclass('public.demo_nodes') IS NULL" | grep -qx t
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
    "UPDATE org_units SET name = 'Changed organization'"
compose run --rm --no-deps initialize
compose exec -T db psql -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -Atqc \
    "SELECT name FROM org_units" | grep -qx 'Changed organization'

port=$(docker inspect --format '{{(index (index .NetworkSettings.Ports "8080/tcp") 0).HostPort}}' "$(compose ps -q api)")
curl -fsS -c "$temp_dir/cookies" -H 'Origin: http://127.0.0.1:5187' -H 'Content-Type: application/json' \
    --data '{"personaId":"admin"}' "http://127.0.0.1:$port/api/demo/session" | grep -q SystemAdmin
curl -fsS -b "$temp_dir/cookies" "http://127.0.0.1:$port/api/v1/nodes/options" | grep -q 'Changed organization'
org_id=$(compose exec -T db psql -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -Atqc 'SELECT id FROM org_units')
curl -fsS -b "$temp_dir/cookies" -H 'Origin: http://127.0.0.1:5187' -H 'Content-Type: application/json' \
    --data "{\"name\":\"Test application\",\"nodeKind\":2,\"orgUnitId\":\"$org_id\",\"environment\":1,\"lifecycleStage\":1,\"criticalityTier\":1}" \
    "http://127.0.0.1:$port/api/v1/nodes" | grep -q '"id"'
curl -fsS -b "$temp_dir/cookies" "http://127.0.0.1:$port/api/v1/nodes/inventory" | grep -q 'Test application'
legacy_status=$(curl -sS -o /dev/null -w '%{http_code}' -b "$temp_dir/cookies" \
    "http://127.0.0.1:$port/api/status/summary")
if [ "$legacy_status" != 404 ]; then
    echo "The retired demo status endpoint returned HTTP $legacy_status." >&2
    exit 1
fi

compose stop worker
compose exec -T db psql -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -c \
    'DROP SCHEMA public CASCADE; CREATE SCHEMA public;'
curl -fsS "http://127.0.0.1:$port/api/system/update/status" | grep -q '"UpdateRequired"'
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
