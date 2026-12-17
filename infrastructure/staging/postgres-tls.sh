#!/bin/sh
set -eu
# Only runs while initializing this new project-owned PGDATA, never on the host filesystem.
sed -i 's/^host[[:space:]]/hostssl /' "$PGDATA/pg_hba.conf"
