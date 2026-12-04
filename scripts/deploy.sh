#!/usr/bin/env bash
set -Eeuo pipefail
trap 'printf "ERROR: Deployment script failed at line %s (exit %s).\n" "$LINENO" "$?" >&2' ERR

fail() {
    printf 'ERROR: %s\n' "$1" >&2
    exit 1
}

if [[ $# -ne 3 ]]; then
    fail 'Usage: bash scripts/deploy.sh <project-id> <service-id> <environment-id> (exact Railway UUIDs)'
fi
project_id="$1"
service_id="$2"
environment_id="$3"
for id in "$project_id" "$service_id" "$environment_id"; do
    [[ "$id" =~ ^[[:xdigit:]]{8}-[[:xdigit:]]{4}-[[:xdigit:]]{4}-[[:xdigit:]]{4}-[[:xdigit:]]{12}$ ]] ||
        fail 'All three target arguments must be exact Railway UUIDs, not names.'
done

repo_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
cd -- "$repo_root"
bash scripts/build.sh

for tool in railway jq; do
    command -v "$tool" >/dev/null 2>&1 || fail "Required command not installed: $tool"
done
railway --version

# These reads intentionally use the local link, not target overrides.
printf 'Checking the linked Railway project, service, and environment...\n'
context="$(railway status --json)"
printf '%s' "$context" | jq -e --arg project "$project_id" '.id == $project' >/dev/null ||
    fail 'The linked project does not match the intended project. Review railway link.'

services="$(railway service list --json)"
service="$(printf '%s' "$services" | jq -ce --arg service "$service_id" '
    [.[] | select(.isLinked == true)] |
    if length == 1 and .[0].id == $service then .[0]
    else error("Linked service does not match the intended service") end
')"
printf '%s' "$service" | jq -e '
    .volumeMigrating == false and
    any(.volumes[]; .mountPath == "/data")
' >/dev/null || fail 'The linked service must have a non-migrating persistent Railway Volume at /data.'

# Do not print or persist the full response: it can contain secrets.
railway variable list --json | jq -e \
    --arg project "$project_id" --arg service "$service_id" --arg environment "$environment_id" '
    .RAILWAY_PROJECT_ID == $project and
    .RAILWAY_SERVICE_ID == $service and
    .RAILWAY_ENVIRONMENT_ID == $environment and
    .RAILWAY_VOLUME_MOUNT_PATH == "/data" and
    .SQLITE_DB_PATH == "/data/app.db" and
    .DatabaseBackups__Directory == "/data/backups" and
    .PORT == "8080"
' >/dev/null || fail 'Linked context or SQLite settings mismatch. Require /data/app.db, /data/backups, and PORT=8080.'

replicas="$(printf '%s' "$service" | jq -er '
    if (.regions | length) > 0 then [.regions[].configured] | add
    else .replicas.configured end
' )"
[[ "$replicas" == 1 ]] || fail 'SQLite requires exactly one configured replica across all regions.'

printf '\nSource: %s (current files, including uncommitted changes)\n' "$repo_root"
printf 'Project: %s\nService: %s\nEnvironment: %s\n' "$project_id" "$service_id" "$environment_id"
printf 'SQLite: /data/app.db on the attached /data Volume; one replica.\n'
printf 'Migrations run at startup. Verify a current backup and disable GitHub autodeploys before continuing.\n'
confirmation="deploy $project_id/$service_id/$environment_id"
[[ -t 0 ]] || fail 'Interactive terminal required; deployment cannot be confirmed through a pipe.'
printf 'To upload and deploy, type exactly: %s\n> ' "$confirmation"
IFS= read -r answer || fail 'No confirmation received; nothing deployed.'
[[ "$answer" == "$confirmation" ]] || fail 'Confirmation did not match; nothing deployed.'

railway up --ci --project "$project_id" --service "$service_id" --environment "$environment_id"
printf 'Railway command completed. Verify the submitted deployment is SUCCESS and /healthz responds; a skipped upload is not a deployment.\n'
