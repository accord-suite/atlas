#!/bin/sh
set -eu

cd "$(dirname "$0")/.."
root=$PWD

if [ "${1:-}" = "--inside" ]; then
    socket_dir=$2
    api_log=$3
    test_script=$4
    case "$test_script" in
        tests/inventory-ui-smoke.cjs|tests/dependency-map-smoke.cjs|tests/ui-smoke.cjs|tests/inventory-update-smoke.cjs|tests/mailpit-smoke.cjs|tests/persona-smoke.cjs) ;;
        *) echo "Invalid browser test script." >&2; exit 2 ;;
    esac
    ip link set lo up
    export ASPNETCORE_ENVIRONMENT=Development
    export ConnectionStrings__Demo="Host=$socket_dir;Port=5432;Database=accord_ui_spec;Username=accord_test"
    export ConnectionStrings__Inventory="$ConnectionStrings__Demo"
    readiness_path=/health/ready
    if [ "$test_script" = tests/inventory-update-smoke.cjs ]; then
        export ConnectionStrings__InventoryMigration="$ConnectionStrings__Inventory"
        export DatabaseUpdates__Enabled=true
        export ACCORD_TEST_SOCKET="$socket_dir"
        readiness_path=/health/live
    fi

    dotnet src/Accord.Api/bin/Debug/net10.0/Accord.Api.dll > "$api_log" 2>&1 &
    api_pid=$!
    worker_pid=
    mailpit_pid=
    cleanup_api() {
        for child in "$worker_pid" "$mailpit_pid"; do
            if [ -n "$child" ]; then
                kill "$child" 2>/dev/null || true
                wait "$child" 2>/dev/null || true
            fi
        done
        if kill -0 "$api_pid" 2>/dev/null; then
            kill "$api_pid"
        fi
        wait "$api_pid" 2>/dev/null || true
    }
    trap cleanup_api EXIT

    ready=false
    for attempt in $(seq 1 60); do
        if curl -fsS "http://127.0.0.1:5187$readiness_path" >/dev/null 2>&1 &&
           curl -fsS http://127.0.0.1:5187/operationsUtils.js >/dev/null 2>&1; then
            ready=true
            break
        fi
        if ! kill -0 "$api_pid" 2>/dev/null; then break; fi
        sleep 1
    done
    if [ "$ready" != true ]; then
        echo "Isolated API did not become ready:" >&2
        cat "$api_log" >&2
        exit 1
    fi
    if [ "$test_script" = tests/mailpit-smoke.cjs ]; then
        work=$(dirname "$api_log")
        "$work/mailpit" --disable-version-check > "$work/mailpit.log" 2>&1 &
        mailpit_pid=$!
        curl --retry 10 --retry-connrefused --retry-delay 1 -fs http://127.0.0.1:8025/readyz >/dev/null ||
            { tail -20 "$work/mailpit.log" >&2; exit 1; }
        Smtp__Host=127.0.0.1 Smtp__Port=1025 Smtp__EnableSsl=false Smtp__FromAddress=accord@example.test \
            ScheduledOutages__WorkerActorUserId=20000000-0000-0000-0000-000000000001 \
            DispatchWorker__PollIntervalSeconds=1 PublicStatus__OutputDirectory="$work/public" \
            dotnet src/Accord.Worker/bin/Debug/net10.0/Accord.Worker.dll > "$work/worker.log" 2>&1 &
        worker_pid=$!
        node "$test_script" || { tail -40 "$work/worker.log" >&2; exit 1; }
    else
        node "$test_script"
    fi
    exit
fi

case "${1:-}" in
    "") test_script=tests/inventory-ui-smoke.cjs ;;
    --dependency-map) test_script=tests/dependency-map-smoke.cjs ;;
    --update) test_script=tests/inventory-update-smoke.cjs ;;
    --session) test_script=tests/ui-smoke.cjs ;;
    --personas) test_script=tests/persona-smoke.cjs ;;
    --mailpit) test_script=tests/mailpit-smoke.cjs ;;
    *) echo "Usage: $0 [--dependency-map|--update|--session|--mailpit|--personas]" >&2; exit 2 ;;
esac
if [ "$#" -gt 1 ]; then echo "Usage: $0 [--dependency-map|--update|--session|--mailpit|--personas]" >&2; exit 2; fi
if ! docker image inspect postgres:16 >/dev/null; then
    echo "Cannot inspect postgres:16; ensure Docker is available and the image is present locally." >&2
    exit 1
fi

temp_dir=$(mktemp -d /tmp/accord-ui-smoke.XXXXXX)
socket_dir="$temp_dir/socket"
container_id=
cleanup() {
    result=$?
    trap - EXIT
    if [ -n "$container_id" ]; then
        if ! docker stop --time 10 "$container_id" >/dev/null ||
           ! docker rm --volumes "$container_id" >/dev/null; then
            echo "Could not remove test container $container_id; temporary files remain at $temp_dir." >&2
            exit 1
        fi
    fi
    if ! rm -f "$socket_dir/.s.PGSQL.5432" "$socket_dir/.s.PGSQL.5432.lock"; then
        echo "Cleaning up test-owned PostgreSQL socket files using Docker." >&2
        docker run --rm --network none --pull never --user 0:0 \
            --mount "type=bind,src=$socket_dir,dst=/socket" --entrypoint rm postgres:16 \
            -f /socket/.s.PGSQL.5432 /socket/.s.PGSQL.5432.lock
    fi
    rm -f "$temp_dir/api.log" "$temp_dir/mailpit" "$temp_dir/mailpit.log" "$temp_dir/worker.log" "$temp_dir/public/index.html"
    if [ -d "$temp_dir/public" ]; then rmdir "$temp_dir/public"; fi
    rmdir "$socket_dir" "$temp_dir"
    exit "$result"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
mkdir "$socket_dir"
# The container user needs socket access; the enclosing mktemp directory is private.
chmod 777 "$socket_dir"

container_id=$(docker run -d --network none --pull never \
    --mount "type=bind,src=$socket_dir,dst=/var/run/postgresql" \
    -e POSTGRES_USER=accord_test -e POSTGRES_DB=accord_ui_spec \
    -e POSTGRES_HOST_AUTH_METHOD=trust postgres:16 \
    -c listen_addresses= -c unix_socket_directories=/var/run/postgresql)

ready=false
for attempt in $(seq 1 30); do
    state=$(timeout 3 docker inspect --format '{{.State.Running}}' "$container_id") || {
        echo "Cannot inspect test PostgreSQL container." >&2
        exit 1
    }
    if [ "$state" != true ]; then
        echo "Test PostgreSQL container exited before becoming ready:" >&2
        docker logs "$container_id" >&2
        exit 1
    fi
    if timeout 3 docker exec "$container_id" sh -c '[ "$(cat /proc/1/comm)" = postgres ]' >/dev/null 2>&1 &&
       timeout 3 docker exec "$container_id" pg_isready -U accord_test -d accord_ui_spec >/dev/null 2>&1; then
        ready=true
        break
    fi
    sleep 1
done
if [ "$ready" != true ]; then
    echo "Test PostgreSQL container did not become ready:" >&2
    docker logs "$container_id" >&2
    exit 1
fi
docker exec --user 0:0 "$container_id" chmod 777 /var/run/postgresql

if [ "$test_script" = tests/inventory-update-smoke.cjs ]; then
    docker exec "$container_id" psql -q -U accord_test -d accord_ui_spec -v ON_ERROR_STOP=1 \
        -c 'CREATE TABLE "__EFMigrationsHistory" ("MigrationId" varchar(150) PRIMARY KEY, "ProductVersion" varchar(32) NOT NULL)'
else
    for file in db-init/accord-baseline.sql tests/fixtures/inventory-personas.sql tests/fixtures/inventory-display.sql; do
        docker exec -i "$container_id" psql -q -U accord_test -d accord_ui_spec -v ON_ERROR_STOP=1 < "$file"
    done
fi

if [ "$test_script" = tests/persona-smoke.cjs ]; then
    docker exec -i "$container_id" psql -q -U accord_test -d accord_ui_spec -v ON_ERROR_STOP=1 <<'SQL'
INSERT INTO node_owners (node_id, user_id, owner_type) VALUES
('40000000-0000-0000-0000-000000000003', '20000000-0000-0000-0000-000000000004', 1);
SQL
    if [ "${ACCORD_INVENTORY_MAP_ONLY:-}" = 1 ]; then
        docker exec -i "$container_id" psql -q -U accord_test -d accord_ui_spec -v ON_ERROR_STOP=1 <<'SQL'
UPDATE nodes SET needs_approval = true WHERE id = '40000000-0000-0000-0000-000000000003';
INSERT INTO nodes (id, architecture_layer, node_kind, environment, lifecycle_stage, org_unit_id, name,
                   criticality_tier, visibility_tier, custom_attributes, created_at, updated_at)
SELECT ('41000000-0000-0000-0000-' || lpad(i::text, 12, '0'))::uuid, 2, 2, 1, 1,
       '10000000-0000-0000-0000-000000000001', 'Campus service ' || lpad(i::text, 2, '0'),
       1, 1, '{}', now(), now() FROM generate_series(1, 21) AS i;
SQL
    fi
fi
if [ "$test_script" = tests/mailpit-smoke.cjs ]; then
    mailpit=$(docker create --network none --pull never axllent/mailpit:latest)
    docker cp "$mailpit:/mailpit" "$temp_dir/mailpit" || { docker rm -v "$mailpit"; exit 1; }
    docker rm -v "$mailpit" >/dev/null
    docker exec -i "$container_id" psql -q -U accord_test -d accord_ui_spec -v ON_ERROR_STOP=1 <<'SQL'
INSERT INTO users (id, display_name, email, partner_outage_alerts) VALUES
('20000000-0000-0000-0000-000000000011', 'Direct partner', 'direct@example.test', true),
('20000000-0000-0000-0000-000000000012', 'Non-partner', 'unrelated@example.test', false);
INSERT INTO group_members (group_id, user_id) VALUES
('30000000-0000-0000-0000-000000000003', '20000000-0000-0000-0000-000000000011'),
('30000000-0000-0000-0000-000000000003', '20000000-0000-0000-0000-000000000012');
INSERT INTO node_group_permissions (node_id, group_id, access_level) VALUES
('40000000-0000-0000-0000-000000000002','30000000-0000-0000-0000-000000000003',2);
SQL
fi
dotnet build Accord.sln --no-restore -p:EnableSourceControlManagerQueries=false
unshare --user --map-root-user --net sh "$root/tests/run-inventory-container-smoke.sh" --inside "$socket_dir" "$temp_dir/api.log" "$test_script"
