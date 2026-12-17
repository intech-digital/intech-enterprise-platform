#!/usr/bin/env bash
set -euo pipefail
umask 077
fail() { printf '%s\n' "REFUSED: $1" >&2; exit 1; }
command_name=${1:-preflight}
case "$command_name" in preflight|config|status|logs|pull|start|stop|migrate|health|smoke|backup|restore|rollback) ;; *) fail 'Unknown operation';; esac
for executable in docker jq curl sha256sum; do command -v "$executable" >/dev/null || fail 'Required operator tool missing'; done
: "${RELEASE_ENV_FILE:?Private variables file required}" "${PHASE102_APPROVED_FILE:?Phase 10.2 approval receipt required}"
[[ $RELEASE_ENV_FILE = /* && $PHASE102_APPROVED_FILE = /* ]] || fail 'Absolute private paths required'
[[ -f $RELEASE_ENV_FILE && -f $PHASE102_APPROVED_FILE ]] || fail 'Private configuration missing'
[[ $(stat -c '%a' "$RELEASE_ENV_FILE") = 600 && $(stat -c '%a' "$PHASE102_APPROVED_FILE") = 600 ]] || fail 'Private file mode must be 600'
# The operator-owned file is shell configuration, reviewed separately during Phase 10.2.
set -a
source "$RELEASE_ENV_FILE"
set +a
[[ ${DEPLOYMENT_ENVIRONMENT:-} = Staging || ${DEPLOYMENT_ENVIRONMENT:-} = Production ]] || fail 'Environment mismatch'
[[ ${INSTANCE:-} =~ ^[a-f0-9]{32}$ ]] || fail 'Instance missing'
project="intech-${DEPLOYMENT_ENVIRONMENT,,}-${INSTANCE}"
machine=$(cat /etc/machine-id)
jq -e --arg instance "$INSTANCE" --arg project "$project" --arg machine "$machine" '.phase102Approved == true and .instance == $instance and .project == $project and .machineId == $machine' "$PHASE102_APPROVED_FILE" >/dev/null || fail 'Approval target mismatch'
for image in "$API_IMAGE" "$WORKER_IMAGE" "$WEB_IMAGE" "$MAINTENANCE_IMAGE"; do
  [[ $image =~ ^ghcr\.io/intech-digital/intech-(api|web|worker|maintenance)@sha256:[a-f0-9]{64}$ ]] || fail 'Digest-pinned company image required'
done
directory=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
compose=(docker compose --env-file "$RELEASE_ENV_FILE" -p "$project" -f "$directory/compose.deployment.yaml")
"${compose[@]}" config --quiet
origin=$(jq -er '.Deployment.PublicOrigin' "$PRIVATE_DIR/config.json")
[[ $origin = https://* && $origin != *REPLACE* ]] || fail 'Reviewed HTTPS origin required'
health() { for attempt in {1..20}; do if curl --fail --silent --show-error --connect-timeout 3 --max-time 8 "$origin/health/ready" | jq -e '.status == "Healthy"' >/dev/null; then return; fi; sleep 3; done; fail 'Readiness did not recover'; }
case "$command_name" in
  preflight|config) printf '%s\n' 'PASS: target receipt and Compose configuration verified; runtime/TLS acceptance separate';;
  status) "${compose[@]}" ps;;
  logs) "${compose[@]}" logs --tail 100 intech-api intech-worker intech-nginx;;
  pull) "${compose[@]}" pull intech-api intech-worker intech-web intech-nginx maintenance;;
  start) "${compose[@]}" up -d --wait --wait-timeout 180; health;;
  stop) "${compose[@]}" stop --timeout 30;;
  migrate) jq -e '.migrationApproved == true and .backupVerified == true' "$PHASE102_APPROVED_FILE" >/dev/null || fail 'Migration/backup receipt missing'; "${compose[@]}" run --rm --no-deps maintenance migrate;;
  health|smoke) health; [[ $(curl -s -o /dev/null -w '%{http_code}' --connect-timeout 3 --max-time 8 "$origin/api/sales/customers") = 401 ]] || fail 'Anonymous authorization smoke failed';;
  backup|restore) exec bash "$directory/backup.sh" "$command_name";;
  rollback) jq -e '.rollbackApproved == true and .schemaCompatibleWithPrevious == true and .backupVerified == true' "$PHASE102_APPROVED_FILE" >/dev/null || fail 'Reviewed schema-compatible rollback receipt required'; "${compose[@]}" pull intech-api intech-worker intech-web intech-nginx; "${compose[@]}" up -d --wait --wait-timeout 180; health;;
esac
