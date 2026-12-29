#!/bin/sh
set -eu

cd "$(dirname "$0")/.."
root=$PWD
temp_dir=$(mktemp -d "${TMPDIR:-/tmp}/accord-compose-test.XXXXXX")
suffix=$(printf '%s' "${temp_dir##*.}" | tr '[:upper:]' '[:lower:]')
project="accord-compose-test-$suffix"
missing_project="accord-compose-missing-$suffix"

compose() {
    docker compose -p "$project" -f "$root/compose.example.yml" "$@"
}
missing_compose() {
    docker compose -p "$missing_project" -f "$temp_dir/compose.example.yml" "$@"
}
cleanup() {
    result=$?
    trap - EXIT
    if ! compose down --volumes || ! missing_compose down --volumes; then
        echo "Test project cleanup failed; inspect $project and $missing_project." >&2
        exit 1
    fi
    rm -f "$temp_dir/compose.example.yml" "$temp_dir/missing.log"
    rmdir "$temp_dir"
    exit "$result"
}

for name in "$project" "$missing_project"; do
    if [ -n "$(docker ps -aq --filter "label=com.docker.compose.project=$name")" ] ||
       [ -n "$(docker volume ls -q --filter "label=com.docker.compose.project=$name")" ]; then
        echo "Refusing to use existing Compose project $name." >&2
        rmdir "$temp_dir"
        exit 1
    fi
done
cp "$root/compose.example.yml" "$temp_dir/compose.example.yml"
trap cleanup EXIT

compose up -d --wait --wait-timeout 180 db
compose exec -T db psql -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -Atqc \
    "SELECT EXISTS (SELECT 1 FROM node_owners WHERE node_id = '40000000-0000-0000-0000-000000000002' AND user_id = '20000000-0000-0000-0000-000000000001' AND owner_type = 1)" |
    grep -qx t

compose exec -T db psql -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -c \
    "DELETE FROM node_owners WHERE node_id = '40000000-0000-0000-0000-000000000002' AND user_id = '20000000-0000-0000-0000-000000000001' AND owner_type = 1"
compose up -d --force-recreate --wait --wait-timeout 90 db
compose exec -T db psql -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -Atqc \
    "SELECT count(*) FROM node_owners" | grep -qx 0

if missing_compose up -d --wait --wait-timeout 30 db >"$temp_dir/missing.log" 2>&1; then
    echo "Missing initialization files should prevent startup." >&2
    exit 1
fi
if ! grep -qi 'bind source path does not exist' "$temp_dir/missing.log"; then
    cat "$temp_dir/missing.log" >&2
    echo "Startup failed for an unexpected reason." >&2
    exit 1
fi
echo "Compose database initialization and readiness checks passed."
