#!/usr/bin/env bash
set -euo pipefail
umask 077
fail() { printf '%s\n' "REFUSED: $1" >&2; exit 1; }
# Called by operate.sh after machine/project approval; recheck all write-specific receipts.
: "${PHASE102_APPROVED_FILE:?Required approval}" "${PGSERVICEFILE:?Required private libpq services}" "${PGPASSFILE:?Required private password file}" "${BACKUP_DIRECTORY:?Required private backup directory}"
[[ -f $PGSERVICEFILE && -f $PGPASSFILE && $(stat -c '%a' "$PGPASSFILE") = 600 ]] || fail 'Private PostgreSQL credentials unavailable'
for executable in psql pg_dump pg_restore gpg sha256sum jq; do command -v "$executable" >/dev/null || fail 'Backup dependency missing'; done
case ${1:-} in
  backup)
    : "${BACKUP_GPG_RECIPIENT:?Required company backup public key fingerprint}"
    jq -e '.phase102Approved == true and .backupApproved == true' "$PHASE102_APPROVED_FILE" >/dev/null || fail 'Backup approval missing'
    expected=$(jq -er '.instance' "$PHASE102_APPROVED_FILE")
    [[ $(psql 'service=intech-backup sslmode=verify-full' -XAt -v ON_ERROR_STOP=1 -c "SELECT shobj_description(oid,'pg_database') FROM pg_database WHERE datname=current_database()") = "intech-deployment:$expected" ]] || fail 'Backup database receipt mismatch'
    [[ $BACKUP_DIRECTORY = /* && -d $BACKUP_DIRECTORY ]] || fail 'Existing absolute private backup directory required'
    target=$(mktemp -d "$BACKUP_DIRECTORY/release-XXXXXXXX")
    pg_dump 'service=intech-backup sslmode=verify-full' -Fc --no-owner --no-acl | gpg --batch --encrypt --recipient "$BACKUP_GPG_RECIPIENT" --output "$target/postgres.dump.gpg"
    (cd "$target"; sha256sum postgres.dump.gpg > checksums.sha256)
    printf '%s\n' 'PASS: encrypted PostgreSQL backup and checksum created; restore rehearsal still required'
    ;;
  restore)
    : "${RESTORE_DIRECTORY:?Required isolated restore source}"
    jq -e '.phase102Approved == true and .restoreApproved == true' "$PHASE102_APPROVED_FILE" >/dev/null || fail 'Restore approval missing'
    [[ -d $RESTORE_DIRECTORY && $RESTORE_DIRECTORY = "$BACKUP_DIRECTORY"/* ]] || fail 'Restore source outside approved backup directory'
    (cd "$RESTORE_DIRECTORY"; sha256sum --check checksums.sha256 >/dev/null)
    restore_db=$(psql 'service=intech-restore sslmode=verify-full' -XAt -v ON_ERROR_STOP=1 -c 'SELECT current_database()')
    [[ $restore_db =~ ^intech_restore_[a-f0-9]{32}$ ]] || fail 'New isolated restore database required'
    [[ $(psql 'service=intech-restore sslmode=verify-full' -XAt -v ON_ERROR_STOP=1 -c "SELECT count(*) FROM information_schema.tables WHERE table_schema NOT IN ('pg_catalog','information_schema')") = 0 ]] || fail 'Restore database is not empty'
    [[ $(psql 'service=intech-restore sslmode=verify-full' -XAt -v ON_ERROR_STOP=1 -c "SELECT shobj_description(oid,'pg_database') FROM pg_database WHERE datname=current_database()") = "intech-restore:${restore_db#intech_restore_}" ]] || fail 'Restore ownership receipt mismatch'
    gpg --batch --decrypt "$RESTORE_DIRECTORY/postgres.dump.gpg" | pg_restore --dbname='service=intech-restore sslmode=verify-full' --no-owner --no-acl --exit-on-error
    printf '%s\n' 'PASS: restored into the pre-provisioned empty isolated database; reconciliation required before use'
    ;;
  *) fail 'Use backup or restore through operate.sh';;
esac
