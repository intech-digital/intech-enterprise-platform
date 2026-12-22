#!/usr/bin/env bash
set -euo pipefail

case "$1" in
  packaging)
    node tools/release-package.cjs init
    trap 'node tools/release-package.cjs stop' EXIT
    for operation in dependencies migrate seed storage-smoke start; do
      node tools/release-package.cjs "$operation"
    done
    node tools/test-package.cjs
    node tools/package-backup.cjs
    node tools/package-rollback.cjs
    ;;
  staging)
    python3 tools/test-staging-configuration.py
    node tools/staging-rehearsal.cjs init
    trap 'node tools/staging-rehearsal.cjs stop' EXIT
    for operation in dependencies migrate seed storage-smoke start test session acceptance recovery; do
      node tools/staging-rehearsal.cjs "$operation"
    done
    ;;
  production)
    sudo -n python3 tools/test-production-rehearsal.py
    ;;
  *)
    exit 2
    ;;
esac
