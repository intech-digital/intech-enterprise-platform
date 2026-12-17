#!/bin/sh
set -eu
export RUSTFS_ACCESS_KEY="$(cat /run/secrets/storage-access)"
export RUSTFS_SECRET_KEY="$(cat /run/secrets/storage-secret)"
exec /etc/rustfs/entrypoint.sh rustfs
