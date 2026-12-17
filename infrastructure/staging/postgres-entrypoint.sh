#!/bin/sh
set -eu
umask 077
mkdir -p /tmp/intech-pg-tls
cp /run/secrets/postgres-key /tmp/intech-pg-tls/server.key
chmod 600 /tmp/intech-pg-tls/server.key
exec docker-entrypoint.sh postgres -c ssl=on -c ssl_cert_file=/run/secrets/postgres-cert -c ssl_key_file=/tmp/intech-pg-tls/server.key -c ssl_ca_file=/run/secrets/ca -c max_connections=60 -c shared_buffers=256MB -c work_mem=4MB -c maintenance_work_mem=64MB -c max_wal_size=512MB -c log_min_error_statement=panic -c log_statement=none
