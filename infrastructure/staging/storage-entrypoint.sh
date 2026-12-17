#!/bin/sh
set -eu
umask 077
export RUSTFS_ACCESS_KEY="$(cat /run/secrets/storage-access)"
export RUSTFS_SECRET_KEY="$(cat /run/secrets/storage-secret)"
mkdir -p /run/intech/tls
cp /run/secrets/storage-cert /run/intech/tls/rustfs_cert.pem
cp /run/secrets/storage-key /run/intech/tls/rustfs_key.pem
cp /run/secrets/ca /run/intech/tls/ca.crt
exec /etc/rustfs/entrypoint.sh rustfs
