"""Provision and verify the isolated PostgreSQL slot for Procurement Staging UAT."""

import base64
import fcntl
import hashlib
import json
import os
from pathlib import Path
import re
import secrets
import subprocess
import sys
import time
import traceback

from configure import certificate_authority, machine_hash, openssl, require, tls, write
from manage import inspect, preservation_value


ROOT = Path('/opt/intech-enterprise-platform')
STAGING = ROOT / 'staging'
UAT = STAGING / 'procurement-uat'
PROJECT = 'intech-staging-procurement-uat'
DATABASE_CONTAINER = PROJECT + '-postgres'
NETWORK = PROJECT + '-data'
VOLUME = PROJECT + '-postgres'
ORIGIN = 'https://intech-erp-staging.pages.dev/'
SCHEMAS = ('public', 'identity', 'organization', 'audit', 'storage', 'sales', 'reporting', 'notifications', 'procurement')
HISTORY = ('public."__EFMigrationsHistory"', 'sales."__SalesMigrationsHistory"',
           'notifications."__NotificationMigrationsHistory"', 'procurement."__ProcurementMigrationsHistory"')
COMPONENTS = ('api', 'web', 'worker', 'maintenance')
BUDGET = {'cpu': 4, 'memoryGiB': 8, 'storageGiB': 40}


def run(*args, data=None, timeout=90):
    result = subprocess.run(args, input=data, capture_output=True, timeout=timeout, check=False)
    require(result.returncode == 0)
    return result.stdout


def docker(*args, **kwargs):
    return run('docker', *args, **kwargs)


def inventory():
    return inspect(docker('ps', '-aq', '--no-trunc').decode().splitlines())


def preserved(rows):
    return {row['id']: {key: preservation_value(key, row[key]) for key in ('project', 'image', 'state', 'health', 'restartCount',
                                                                          'startedAt', 'ports', 'networks', 'limits', 'mounts')}
            for row in rows if row['project'] != PROJECT}


def project_state(rows):
    require(os.geteuid() == 0 and STAGING.resolve() == STAGING)
    for path in (ROOT / 'approval.json', STAGING / 'ownership.json'):
        require(path.is_file() and path.resolve() == path)
    approval = json.loads((ROOT / 'approval.json').read_bytes())
    state = json.loads((STAGING / 'ownership.json').read_bytes())
    require(approval['stagingApproved'] is True and approval['resourceBudgetApproved'] is True and approval['budget'] == BUDGET)
    require(state['resourceBudget'] == BUDGET and state['project'] == 'intech-staging' and state['environment'] == 'Staging')
    require(approval['machineIdSha256'] == state['machineIdSha256'] == machine_hash())
    require(state['dockerEngineId'] == docker('info', '--format', '{{.ID}}').decode().strip())
    existing = [row for row in rows if row['project'] == 'intech-staging']
    require(len(existing) == 7 and all(row['instance'] == state['instance'] and row['health'] == 'healthy' for row in existing))
    require(sum(row['limits']['nanoCpus'] for row in existing) + 300_000_000 <= BUDGET['cpu'] * 10**9)
    require(sum(row['limits']['memory'] for row in existing) + 1216 * 1024**2 <= BUDGET['memoryGiB'] * 1024**3)
    available = int(next(line.split()[1] for line in Path('/proc/meminfo').read_text().splitlines() if line.startswith('MemAvailable:')))
    disk = os.statvfs(STAGING)
    require(available >= 4 * 1024**2 and disk.f_bavail * disk.f_frsize >= 8 * 1024**3)
    return next(row['image'] for row in existing if row['service'] == 'intech-postgres')


def prepare():
    require(not UAT.exists() and not UAT.is_symlink())
    uid, gid = int(os.environ['SUDO_UID']), int(os.environ['SUDO_GID'])
    require(uid != 0)
    UAT.mkdir(mode=0o710)
    os.chown(UAT, 0, gid)
    os.chmod(UAT, 0o710)
    (UAT / 'incoming').mkdir(mode=0o700)
    os.chown(UAT / 'incoming', uid, gid)
    for directory in ('private', 'evidence'):
        (UAT / directory).mkdir(mode=0o700)
    instance = secrets.token_hex(16)
    write(UAT / 'owner.json', json.dumps({'instance': instance, 'machine': machine_hash(), 'source': 'ERP Staging'}))
    return {'slotPrepared': True}


def allow_incoming():
    identity()
    incoming = UAT / 'incoming'
    require(incoming.resolve() == incoming and incoming.stat().st_uid == int(os.environ['SUDO_UID']))
    require(UAT.stat().st_gid == int(os.environ['SUDO_GID']))
    os.chmod(UAT, 0o710)
    return {'projectIncomingAccessible': True}


def identity():
    require(UAT.resolve() == UAT and UAT.stat().st_uid == 0)
    require((UAT / 'owner.json').resolve() == UAT / 'owner.json')
    owner = json.loads((UAT / 'owner.json').read_bytes())
    instance = owner['instance']
    require(re.fullmatch('[a-f0-9]{32}', instance) and owner['machine'] == machine_hash())
    return instance, 'intech_procurement_uat_' + instance


def build_secrets(instance, database):
    private = UAT / 'private'
    certificate_authority(private)
    tls(private, 'postgres', 'DNS:intech-postgres')
    tls(private, 'protection', 'DNS:intech-erp-staging.pages.dev')
    dp = secrets.token_urlsafe(32)
    write(private / 'protection-password', dp)
    openssl('pkcs12', '-export', '-inkey', private / 'protection.key', '-in', private / 'protection.crt',
            '-out', private / 'protection.pfx', '-passout', 'file:' + str(private / 'protection-password'))
    os.chmod(private / 'ca.crt', 0o444)
    os.chmod(private / 'postgres.crt', 0o444)
    os.chown(private / 'postgres.key', 70, 70)
    os.chmod(private / 'postgres.key', 0o400)
    os.chown(private / 'protection.pfx', 1654, 1654)
    os.chmod(private / 'protection.pfx', 0o400)
    roles = {name: secrets.token_urlsafe(32) for name in ('intech_app', 'intech_migration', 'intech_backup')}
    write(private / 'owner-password', secrets.token_urlsafe(32), 0o400, 70)
    sql = [f"CREATE ROLE {role} LOGIN PASSWORD '{password}';" for role, password in roles.items()]
    sql += [f'REVOKE ALL ON DATABASE {database} FROM PUBLIC;', 'REVOKE ALL ON SCHEMA public FROM PUBLIC;',
            f"COMMENT ON DATABASE {database} IS 'intech-deployment:{instance}';",
            f'GRANT CONNECT ON DATABASE {database} TO intech_app,intech_migration,intech_backup;']
    for schema in SCHEMAS:
        if schema != 'public':
            sql.append(f'CREATE SCHEMA {schema} AUTHORIZATION intech_migration;')
        sql += [f'GRANT USAGE ON SCHEMA {schema} TO intech_app,intech_backup;',
                f'GRANT USAGE,CREATE ON SCHEMA {schema} TO intech_migration;',
                f'ALTER DEFAULT PRIVILEGES FOR ROLE intech_migration IN SCHEMA {schema} GRANT SELECT,INSERT,UPDATE,DELETE ON TABLES TO intech_app;',
                f'ALTER DEFAULT PRIVILEGES FOR ROLE intech_migration IN SCHEMA {schema} GRANT SELECT ON TABLES TO intech_backup;',
                f'ALTER DEFAULT PRIVILEGES FOR ROLE intech_migration IN SCHEMA {schema} GRANT USAGE,SELECT ON SEQUENCES TO intech_app;',
                f'ALTER DEFAULT PRIVILEGES FOR ROLE intech_migration IN SCHEMA {schema} GRANT SELECT ON SEQUENCES TO intech_backup;']
    write(private / 'init.sql', '\n'.join(sql) + '\n', 0o400, 70)
    write(private / 'ssl-only.sh', "#!/bin/sh\nset -eu\nsed -i 's/^host[[:space:]]/hostssl /' \"$PGDATA/pg_hba.conf\"\n", 0o500, 70)
    write(private / 'backup.pgpass', f'intech-postgres:5432:{database}:intech_backup:{roles["intech_backup"]}\n', 0o400, 70)
    return dp, roles


def provision(rows, postgres):
    instance, database = identity()
    require(not any(row['project'] == PROJECT for row in rows))
    require(NETWORK not in docker('network', 'ls', '--format', '{{.Name}}').decode().splitlines())
    require(VOLUME not in docker('volume', 'ls', '--format', '{{.Name}}').decode().splitlines())
    dp, roles = build_secrets(instance, database)
    labels = ('--label', 'com.docker.compose.project=' + PROJECT, '--label', 'com.intech.instance=' + instance)
    docker('network', 'create', '--internal', *labels, NETWORK)
    docker('volume', 'create', *labels, VOLUME)
    mounts = bind('owner-password', '/run/secrets/owner-password') + bind('postgres.crt', '/run/secrets/postgres.crt')
    mounts += bind('postgres.key', '/run/secrets/postgres.key') + bind('ca.crt', '/run/secrets/ca.crt')
    mounts += bind('init.sql', '/docker-entrypoint-initdb.d/10-uat.sql') + bind('ssl-only.sh', '/docker-entrypoint-initdb.d/20-ssl.sh')
    mounts += bind('backup.pgpass', '/run/secrets/backup.pgpass')
    docker('run', '-d', '--name', DATABASE_CONTAINER, '--network', NETWORK, '--network-alias', 'intech-postgres',
           *labels, '--cpus', '0.1', '--memory', '384m', '--pids-limit', '64', '--cap-drop', 'ALL',
           '--security-opt', 'no-new-privileges:true', '--read-only', '--log-opt', 'max-size=5m', '--log-opt', 'max-file=2',
           '--tmpfs', '/tmp:rw,noexec,nosuid,size=16m,mode=1777',
           '--tmpfs', '/var/run/postgresql:rw,noexec,nosuid,size=8m,uid=70,gid=70,mode=0775',
           '--mount', f'type=volume,source={VOLUME},target=/var/lib/postgresql/data', *mounts,
           '--env', 'POSTGRES_USER=intech_owner', '--env', 'POSTGRES_DB=' + database,
           '--env', 'POSTGRES_PASSWORD_FILE=/run/secrets/owner-password', '--env', 'POSTGRES_INITDB_ARGS=--auth-host=scram-sha-256',
           '--health-cmd', f'pg_isready -h 127.0.0.1 -U intech_owner -d {database}', '--health-interval', '4s',
           '--health-timeout', '3s', '--health-retries', '20', postgres, 'postgres',
           '-c', 'ssl=on', '-c', 'ssl_cert_file=/run/secrets/postgres.crt', '-c', 'ssl_key_file=/run/secrets/postgres.key',
           '-c', 'ssl_ca_file=/run/secrets/ca.crt', '-c', 'max_connections=20', '-c', 'shared_buffers=64MB',
           '-c', 'maintenance_work_mem=16MB', '-c', 'log_min_error_statement=panic', '-c', 'log_statement=none')
    gateway = docker('network', 'inspect', '--format', '{{(index .IPAM.Config 0).Gateway}}', NETWORK).decode().strip()
    config = {'AllowedHosts': 'intech-erp-staging.pages.dev', 'Deployment': {'Approved': True, 'Instance': instance,
              'Synthetic': False, 'PublicOrigin': ORIGIN, 'TrustedProxy': gateway, 'PostgresHost': 'intech-postgres', 'Database': database},
              'Procurement': {'AccessEnabled': True, 'NotificationsEnabled': False},
              'DataProtection': {'Path': '/var/intech/keys/core', 'CertificateFile': '/run/secrets/protection.pfx', 'CertificatePassword': dp},
              'Notifications': {'KeyRingPath': '/var/intech/keys/notifications', 'Transport': 'Disabled'}, 'Reporting': {'Transport': 'Disabled'},
              'ConnectionStrings': {'Postgres': f'Host=intech-postgres;Database={database};Username=intech_migration;Password={roles["intech_migration"]};'
                                    'SSL Mode=VerifyFull;Root Certificate=/run/secrets/project-ca.crt;GSS Encryption Mode=Disable;Maximum Pool Size=4;Timeout=5'}}
    write(UAT / 'private' / 'migration-config.json', json.dumps(config), 0o400, 1654)
    for _ in range(35):
        state = docker('inspect', '--format', '{{.State.Health.Status}}', DATABASE_CONTAINER).decode().strip()
        if state == 'healthy':
            return verify()
        time.sleep(2)
    raise RuntimeError('database_not_healthy')


def bind(name, target):
    path = UAT / 'private' / name
    require(path.is_file() and path.resolve() == path)
    return ('--mount', f'type=bind,source={path},target={target},readonly')


def psql(database, sql):
    return docker('exec', '-i', DATABASE_CONTAINER, 'psql', '-XwAt', '-v', 'ON_ERROR_STOP=1', '-U', 'intech_owner',
                  '-d', database, data=(sql + '\n').encode()).decode().strip()


def verify():
    instance, database = identity()
    rows = [row for row in inventory() if row['project'] == PROJECT]
    require(len(rows) == 1 and rows[0]['instance'] == instance and rows[0]['name'] == '/' + DATABASE_CONTAINER)
    require(rows[0]['health'] == 'healthy' and not rows[0]['ports'] and set(rows[0]['networks']) == {NETWORK})
    require(docker('network', 'inspect', '--format', '{{.Internal}}', NETWORK).decode().strip() == 'true')
    query = "SELECT current_database() || '|' || pg_catalog.shobj_description(oid,'pg_database') FROM pg_database WHERE datname=current_database();"
    require(psql(database, query) == database + '|intech-deployment:' + instance)
    require(psql(database, "SELECT ssl FROM pg_stat_ssl WHERE pid=pg_backend_pid();") == 'f')  # local Unix socket only
    require(psql(database, "SELECT count(*) FROM pg_roles WHERE rolname IN ('intech_app','intech_backup','intech_migration') AND NOT rolsuper AND NOT rolcreatedb AND NOT rolcreaterole;") == '3')
    return {'ownedDatabase': True, 'networkInternal': True, 'databasePublished': False, 'leastPrivilegeRoles': 3}


def image_ref(component, revision):
    return 'intech-procurement-preview-' + component + ':uat-local-' + revision[:12]


def image_id(component, revision):
    ref = image_ref(component, revision)
    revision_label = docker('image', 'inspect', '--format', '{{index .Config.Labels "org.opencontainers.image.revision"}}', ref).decode().strip()
    require(revision_label == revision)
    value = docker('image', 'inspect', '--format', '{{.Id}}', ref).decode().strip()
    require(re.fullmatch('sha256:[a-f0-9]{64}', value))
    return value


def receive(name, checksum, max_size):
    require(re.fullmatch('[a-f0-9]{64}', checksum))
    source = UAT / 'incoming' / name
    require(source.is_file() and source.resolve() == source and source.stat().st_size <= max_size)
    target = UAT / 'private' / source.name
    require(not target.exists())
    source.rename(target)
    with target.open('rb') as stream:
        require(hashlib.file_digest(stream, 'sha256').hexdigest() == checksum)
    os.chown(target, 0, 0)
    os.chmod(target, 0o400)
    return target


def load_images(revision, checksum, component=None):
    require(component in (None, 'maintenance', 'api'))
    bundle = component or 'images'
    filename = f'procurement-uat-{bundle}-{revision[:12]}.tar'
    target = UAT / 'private' / filename
    if target.exists():
        require(target.is_file() and target.resolve() == target and target.stat().st_uid == 0)
        with target.open('rb') as stream:
            require(hashlib.file_digest(stream, 'sha256').hexdigest() == checksum)
    else:
        target = receive(filename, checksum, 2 * 1024**3)
    docker('load', '--input', str(target), timeout=180)
    components = (component,) if component else COMPONENTS
    ids = {component: image_id(component, revision) for component in components}
    receipt = UAT / 'evidence' / (bundle + '-' + revision[:12] + '-verified.json')
    if receipt.exists():
        require(json.loads(receipt.read_bytes()) == ids)
    else:
        write(receipt, json.dumps(ids))
    return {'imagesLoadedAndVerified': len(ids)}


def maintenance(revision, *operation, data=None):
    instance, _ = identity()
    image = image_id('maintenance', revision)
    raw = docker('run', '--rm', '-i', '--name', PROJECT + '-maintenance', '--network', NETWORK, '--cpus', '0.15',
                     '--memory', '384m', '--pids-limit', '64', '--read-only', '--cap-drop', 'ALL', '--security-opt',
                     'no-new-privileges:true', '--tmpfs', '/tmp:rw,noexec,nosuid,size=32m,mode=1777',
                     '--label', 'com.docker.compose.project=' + PROJECT, '--label', 'com.intech.instance=' + instance,
                     '--env', 'DOTNET_ENVIRONMENT=Staging', *bind('migration-config.json', '/run/secrets/config.json'),
                     *bind('protection.pfx', '/run/secrets/protection.pfx'), *bind('ca.crt', '/run/secrets/project-ca.crt'),
                     '--entrypoint', 'dotnet', image, 'Intech.DataMigration.dll', *operation, data=data, timeout=240)
    return json.loads(raw.decode().splitlines()[-1])


def migrate(revision):
    verify()
    _, database = identity()
    result = {}
    for operation in ('migrate', 'procurement-migrate'):
        result[operation] = maintenance(revision, '--deploy-migrate', operation)
        require(result[operation]['status'] == 'PASS')
    for table in HISTORY:
        psql(database, f'REVOKE INSERT,UPDATE,DELETE ON {table} FROM intech_app;')
    return result


def transfer_certificate():
    verify()
    private = UAT / 'private'
    if not (private / 'transfer.crt').exists():
        tls(private, 'transfer', 'DNS:procurement-uat-transfer')
    certificate = (private / 'transfer.crt').read_bytes()
    require(certificate.startswith(b'-----BEGIN CERTIFICATE-----') and len(certificate) < 8192)
    return {'publicCertificate': base64.b64encode(certificate).decode('ascii')}


def import_snapshot(revision, checksum, source_sha256, identity_import=False):
    verify()
    require(re.fullmatch('[a-f0-9]{64}', source_sha256))
    filename = ('procurement-identity-' if identity_import else 'procurement-snapshot-') + source_sha256[:16] + '.cms'
    bound = UAT / 'private' / filename
    if not bound.exists():
        bound = receive(filename, checksum, (25 if identity_import else 17) * 1024**2)
    require(bound.resolve() == bound)
    with bound.open('rb') as stream:
        require(hashlib.file_digest(stream, 'sha256').hexdigest() == checksum)
    content = openssl('cms', '-decrypt', '-binary', '-inform', 'DER', '-in', bound, '-recip',
                      UAT / 'private' / 'transfer.crt', '-inkey', UAT / 'private' / 'transfer.key')
    require(0 < len(content) <= (24 if identity_import else 16) * 1024**2 and hashlib.sha256(content).hexdigest() == source_sha256)
    command = '--procurement-uat-identity-import' if identity_import else '--procurement-uat-import'
    result = maintenance(revision, command, source_sha256, str(len(content)), data=content)
    if identity_import:
        require(result['Source'] == result['Staged'] and result['WithProjectAccess'] + result['NotActivated'] == result['Source'])
    else:
        require(result['SourceSha256'] == source_sha256 and not result['Preview'])
    return result


def backup_restore():
    verify()
    _, database = identity()
    snapshot = docker('exec', '-u', '70', '-e', 'PGPASSFILE=/run/secrets/backup.pgpass', '-e', 'PGSSLMODE=verify-full',
                      '-e', 'PGSSLROOTCERT=/run/secrets/ca.crt', DATABASE_CONTAINER, 'pg_dump', '-h', 'intech-postgres',
                      '-U', 'intech_backup', '-d', database, '-Fc', '--no-owner', '--no-acl', timeout=100)
    require(snapshot.startswith(b'PGDMP') and len(snapshot) <= 16 * 1024**2)
    proof = 'intech_uat_restore_' + secrets.token_hex(8)
    private = UAT / 'private'
    if not (private / 'backup.crt').exists():
        tls(private, 'backup', 'DNS:procurement-uat-backup')
    ciphertext = run('openssl', 'cms', '-encrypt', '-binary', '-outform', 'DER', '-aes-256-gcm',
                     str(private / 'backup.crt'), data=snapshot)
    require(len(ciphertext) > len(snapshot))
    encrypted_path = UAT / 'evidence' / (proof + '.cms')
    write(encrypted_path, ciphertext)
    psql('postgres', f"CREATE DATABASE {proof};\nREVOKE ALL ON DATABASE {proof} FROM PUBLIC;\nCOMMENT ON DATABASE {proof} IS 'procurement-uat-restore-proof';")
    recovered = openssl('cms', '-decrypt', '-binary', '-inform', 'DER', '-in', encrypted_path, '-recip',
                        private / 'backup.crt', '-inkey', private / 'backup.key')
    require(hashlib.sha256(recovered).digest() == hashlib.sha256(snapshot).digest())
    docker('exec', '-i', DATABASE_CONTAINER, 'pg_restore', '-U', 'intech_owner', '-d', proof, '--exit-on-error',
           '--no-owner', '--no-acl', data=recovered, timeout=100)
    for table in HISTORY:
        query = f'SELECT "MigrationId" FROM {table} ORDER BY "MigrationId";'
        require(psql(database, query) == psql(proof, query) != '')
    tables = ('identity.users', 'identity.credentials', 'organization.companies', 'procurement.projects',
              'procurement.suppliers', 'procurement.proposals', 'procurement.module_access', 'procurement.project_action_grants')
    for table in tables:
        query = f'SELECT count(*) FROM {table};'
        require(psql(database, query) == psql(proof, query))
    return {'encryptedBackupBytes': len(ciphertext), 'restoredMigrationHistories': len(HISTORY), 'comparedTables': len(tables)}


def compare_identities(rows):
    verify()
    _, database = identity()
    existing = next(row for row in rows if row['project'] == 'intech-staging' and row['service'] == 'intech-postgres')
    require(re.fullmatch('[a-f0-9]{32}', existing['instance']))
    staging_database = 'intech_staging_' + existing['instance']
    statement = '''BEGIN READ ONLY;
    SELECT encode(sha256(convert_to("NormalizedUsername",'UTF8')),'hex') FROM identity.users;
    COMMIT;'''
    args = ('psql', '-XwqAt', '-v', 'ON_ERROR_STOP=1', '-U', 'intech_owner')
    identifiers = []
    for container, target in ((existing['id'], staging_database), (DATABASE_CONTAINER, database)):
        records = docker('exec', '-i', container, *args, '-d', target, data=statement.encode()).decode().splitlines()
        require(all(re.fullmatch('[a-f0-9]{64}', record) for record in records))
        require(len(set(records)) == len(records))
        identifiers.append(set(records))
    return {'existingStagingAccounts': len(identifiers[0]), 'uatAccounts': len(identifiers[1]),
            'overlappingUsernames': len(identifiers[0] & identifiers[1])}


def verify_app_database():
    verify()
    instance, database = identity()
    private = UAT / 'private'
    latest = max(private.glob('api-smoke-*.json'), key=lambda path: path.stat().st_mtime_ns)
    require(latest.resolve() == latest and latest.stat().st_uid == 1654)
    config = json.loads(latest.read_bytes())
    require(config['Deployment']['Instance'] == instance and config['Deployment']['Database'] == database)
    pairs = dict(part.split('=', 1) for part in config['ConnectionStrings']['Postgres'].split(';') if part)
    require(pairs['Host'] == 'intech-postgres' and pairs['Database'] == database and pairs['Username'] == 'intech_app' and
            re.fullmatch('[A-Za-z0-9_-]{30,64}', pairs['Password']))
    line = f'intech-postgres:5432:{database}:intech_app:{pairs["Password"]}\n'
    shell = ('set -eu; umask 077; f=$(mktemp /tmp/intech-app-probe.XXXXXX); trap \'rm -f "$f"\' EXIT; '
             'cat > "$f"; PGPASSFILE="$f" PGSSLMODE=verify-full PGSSLROOTCERT=/run/secrets/ca.crt '
             'psql -XwAt -v ON_ERROR_STOP=1 -h intech-postgres -U intech_app -d "$POSTGRES_DB" -c '
             '\'SELECT ssl FROM pg_stat_ssl WHERE pid=pg_backend_pid(); SELECT count(*) FROM procurement."__ProcurementMigrationsHistory";\'')
    result = subprocess.run(['docker', 'exec', '-i', '-u', '70', DATABASE_CONTAINER, '/bin/sh', '-c', shell],
                            input=line.encode(), capture_output=True, timeout=25, check=False)
    if result.returncode != 0:
        for marker in (b'password authentication failed', b'does not match host name', b'permission denied', b'no pg_hba.conf entry', b'certificate verify failed'):
            if marker in result.stderr:
                print(json.dumps({'appDatabaseFailure': marker.decode()}))
        raise RuntimeError('app_database_connection_refused')
    ssl, migrations = result.stdout.decode().splitlines()
    require(ssl == 't' and migrations.isdecimal())
    return {'appRoleTlsVerified': True, 'appRoleProcurementMigrations': int(migrations)}


def api_smoke(revision, web_revision):
    verify()
    instance, database = identity()
    web = image_id('web', web_revision)
    api = image_id('api', revision)
    labels = ('--label', 'com.docker.compose.project=' + PROJECT, '--label', 'com.intech.instance=' + instance)
    bounds = ('--network', NETWORK, *labels, '--cap-drop', 'ALL', '--security-opt', 'no-new-privileges:true',
              '--pids-limit', '64', '--read-only', '--tmpfs', '/tmp:rw,noexec,nosuid,size=32m,mode=1777')
    probe_name = PROJECT + '-probe'
    probe = docker('run', '--rm', '-d', '--name', probe_name, *bounds, '--cpus', '0.05', '--memory', '64m',
                   '--entrypoint', '/bin/sh', web, '-c', 'sleep 240').decode().strip()
    api_id = None
    try:
        proxy = docker('inspect', '--format', '{{(index .NetworkSettings.Networks "' + NETWORK + '").IPAddress}}', probe).decode().strip()
        password = secrets.token_urlsafe(32)
        psql(database, f"ALTER ROLE intech_app PASSWORD '{password}';")
        config = json.loads((UAT / 'private' / 'migration-config.json').read_bytes())
        config['Deployment']['TrustedProxy'] = proxy
        pg = config['ConnectionStrings']['Postgres'].split(';')
        require('Username=intech_migration' in pg and sum(value.startswith('Password=') for value in pg) == 1)
        config['ConnectionStrings']['Postgres'] = ';'.join('Username=intech_app' if value == 'Username=intech_migration'
                                                         else 'Password=' + password if value.startswith('Password=')
                                                         else 'Timeout=20' if value.startswith('Timeout=') else value for value in pg)
        config_name = 'api-smoke-' + secrets.token_hex(8) + '.json'
        write(UAT / 'private' / config_name, json.dumps(config), 0o400, 1654)
        api_id = docker('run', '-d', '--name', PROJECT + '-api-proof', '--network-alias', 'intech-uat-api',
                        *bounds, '--cpus', '0.15', '--memory', '768m', '--tmpfs', '/var/intech/keys:rw,noexec,nosuid,size=16m,uid=1654,gid=1654,mode=0700',
                        '--env', 'DOTNET_ENVIRONMENT=Staging', '--env', 'ASPNETCORE_ENVIRONMENT=Staging',
                        '--env', 'DOTNET_gcServer=0',
                        '--env', 'SSL_CERT_FILE=/run/secrets/project-ca.crt',
                        '--env', 'INTECH_HEALTH_HOST=intech-erp-staging.pages.dev',
                        *bind(config_name, '/run/secrets/config.json'), *bind('ca.crt', '/run/secrets/project-ca.crt'),
                        *bind('protection.pfx', '/run/secrets/protection.pfx'), api).decode().strip()
        header = '--header=Host: intech-erp-staging.pages.dev'
        https = '--header=X-Forwarded-Proto: https'
        for _ in range(25):
            try:
                response = subprocess.run(['docker', 'exec', probe, 'wget', '-q', '-T', '3', '-O', '/dev/null', header, https,
                                           'http://intech-uat-api:8080/health/ready'], capture_output=True, timeout=8)
            except subprocess.TimeoutExpired:
                response = None
            if response is not None and response.returncode == 0:
                break
            running = docker('inspect', '--format', '{{.State.Running}}', api_id).decode().strip()
            if running != 'true':
                log = subprocess.run(['docker', 'logs', '--tail', '25', api_id], stdout=subprocess.PIPE,
                                     stderr=subprocess.STDOUT, timeout=10, check=True)
                output = log.stdout.decode(errors='replace')
                outcome = docker('inspect', '--format', '{{.State.ExitCode}} {{.State.OOMKilled}}', api_id).decode().strip()
                failure = re.search(r'Unhandled exception\. ([A-Za-z0-9_.]+):', output)
                print(json.dumps({'apiExit': outcome, 'errorType': failure.group(1) if failure else None,
                                  'diagnosticLines': len(output.splitlines())}))
                for marker in ('Deployment security configuration is incomplete or unsafe', 'Procurement access requires a verified target',
                               'Procurement UAT receipt mismatch', 'Procurement UAT compiled migration history is empty',
                               'Procurement UAT contains unexpected migrations', 'Procurement UAT migration history mismatch',
                               'Procurement UAT database startup check timed out', 'Procurement UAT database TLS was refused',
                               'Procurement UAT database connection could not be established',
                               'Data Protection certificate unavailable', 'reporting', 'notification', 'UnauthorizedAccessException',
                               'AddressInUseException', 'Permission denied', 'Read-only file system', 'Failed to create CoreCLR',
                               'Unsupported private configuration source', 'FileNotFoundException', 'CryptographicException'):
                    if marker.lower() in output.lower():
                        print(json.dumps({'startupFailure': marker}))
                pg = re.search(r'Procurement UAT PostgreSQL refused startup \(([0-9A-Z]{5})\)', output)
                if pg:
                    print(json.dumps({'startupSqlState': pg.group(1)}))
                raise RuntimeError('uat_api_stopped_during_startup')
            time.sleep(2)
        else:
            raise RuntimeError('uat_api_not_ready')
        response = subprocess.run(['docker', 'exec', probe, 'wget', '-S', '-T', '4', '-O', '/dev/null', header, https,
                                   'http://intech-uat-api:8080/api/procurement/workspace'], capture_output=True, timeout=25)
        require(re.search(rb'HTTP/1\.[01] 401(?:\s|$)', response.stderr))
        return {'localReadiness': 200, 'procurementWithoutSession': 401, 'publishedPorts': 0}
    finally:
        for container in (api_id, probe):
            if container is not None:
                labels = docker('ps', '-a', '--no-trunc', '--filter', 'label=com.docker.compose.project=' + PROJECT,
                                '--filter', 'label=com.intech.instance=' + instance, '--format', '{{.ID}}').decode().splitlines()
                if container in labels:
                    if docker('inspect', '--format', '{{.State.Running}}', container).decode().strip() == 'true':
                        docker('stop', '--time', '3', container)
                    if container == api_id:
                        docker('rm', container)


def run_action(action):
    initial = inventory()
    postgres = project_state(initial)
    if action == 'prepare':
        result = prepare()
    elif action == 'allow-incoming':
        result = allow_incoming()
    elif action == 'provision':
        result = provision(initial, postgres)
    elif action == 'verify':
        result = verify()
    elif action == 'certificate':
        result = transfer_certificate()
    elif action in ('load-images', 'load-maintenance', 'load-api', 'migrate', 'import', 'import-identity', 'api-smoke'):
        revision = sys.argv[2]
        require(re.fullmatch('[a-f0-9]{40}', revision))
        if action in ('load-images', 'load-maintenance', 'load-api'):
            result = load_images(revision, sys.argv[3], {'load-maintenance': 'maintenance', 'load-api': 'api'}.get(action))
        elif action == 'migrate':
            result = migrate(revision)
        elif action == 'api-smoke':
            web_revision = sys.argv[3] if len(sys.argv) == 4 else revision
            require(re.fullmatch('[a-f0-9]{40}', web_revision))
            result = api_smoke(revision, web_revision)
        else:
            result = import_snapshot(revision, sys.argv[3], sys.argv[4], identity_import=action == 'import-identity')
    elif action == 'backup-restore':
        result = backup_restore()
    elif action == 'compare-identities':
        result = compare_identities(initial)
    elif action == 'verify-app-database':
        result = verify_app_database()
    else:
        raise RuntimeError('unknown_operation')
    baseline = preserved(initial)
    require(baseline == preserved(inventory()))
    result.update(status='PASS', operation=action, preservedContainers=len(baseline))
    write(UAT / 'evidence' / (action + '-' + secrets.token_hex(8) + '.json'), json.dumps(result))
    print(json.dumps(result))


def main():
    os.umask(0o077)
    action = sys.argv[1]
    if action == 'prepare':
        run_action(action)
        return
    identity()
    lock = UAT / 'operation.lock'
    fd = os.open(lock, os.O_CREAT | os.O_RDWR | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'a') as handle:
        fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
        run_action(action)


if __name__ == '__main__':
    try:
        main()
    except Exception as error:
        frames = traceback.extract_tb(error.__traceback__)
        locations = '/'.join(f'{frame.name}:{frame.lineno}' for frame in frames[-3:])
        print(f'REFUSED: Procurement UAT operation. {type(error).__name__} {locations}', file=sys.stderr)
        sys.exit(2)
