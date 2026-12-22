#!/usr/bin/env bash
set -euo pipefail
# This hook runs only inside the isolated GitHub Actions VM.
workspace=/opt/actions-runner/_work/intech-enterprise-platform/intech-enterprise-platform
if [ -d "$workspace" ] && [ "$(realpath "$workspace")" = "$workspace" ]; then
  sudo -n chown -R ci-runner:ci-runner "$workspace"
fi

# All projects below have been created exclusively by repository tests in this VM.
mapfile -t projects < <(docker ps -a --format '{{.Label "com.docker.compose.project"}}' | sort -u | grep -E '^intech-(package|staging-local|production-local)-[a-f0-9]{32}$' || true)
for project in "${projects[@]}"; do
  mapfile -t containers < <(docker ps -aq --filter "label=com.docker.compose.project=$project")
  if (("${#containers[@]}")); then docker rm -f "${containers[@]}" >/dev/null; fi
  mapfile -t volumes < <(docker volume ls -q --filter "label=com.docker.compose.project=$project")
  if (("${#volumes[@]}")); then docker volume rm "${volumes[@]}" >/dev/null; fi
  mapfile -t networks < <(docker network ls -q --filter "label=com.docker.compose.project=$project")
  if (("${#networks[@]}")); then docker network rm "${networks[@]}" >/dev/null; fi
done
