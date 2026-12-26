"""Release Procurement into the current, project-owned ERP Staging runtime."""

import fcntl
import hashlib
import http.cookiejar
import io
import json
import os
import re
import secrets
import stat
import subprocess
import sys
import ssl
import tarfile
import time
import urllib.error
import urllib.request

from configure import openssl, require, write
from manage import Project, exclusive, preservation_value
from procurement_uat import DATABASE_CONTAINER, NETWORK, ROOT, STAGING, UAT, docker, image_id, inventory, load_images, project_state, verify
from recovery import configuration_archive


APPS = ('intech-api', 'intech-worker', 'intech-web')
RUN = STAGING / 'integrated-procurement'
BASE = ('public', 'identity', 'organization', 'audit', 'storage', 'sales', 'notifications', 'reporting')
MIGRATIONS = 'procurement."__ProcurementMigrationsHistory"'
CORE_HISTORY = 'public."__EFMigrationsHistory"'
SIGNATURE_SCHEMA = '20261225064322_ProcurementAccountSignatures'
PRESERVATION_FIELDS = ('name','project','state','health','restartCount','startedAt','image','networks','mounts','ports','limits')


def atomic(path, content):
    require(path.resolve() == path and path.is_file())
    metadata = path.stat()
    pending = path.with_name('.' + path.name + '.' + secrets.token_hex(8))
    write(pending, content, stat.S_IMODE(metadata.st_mode))
    os.chown(pending, metadata.st_uid, metadata.st_gid)
    os.replace(pending, path)


def psql(project, database, sql):
    require(re.fullmatch(r'(?:postgres|intech_staging_[a-f0-9]{32})', database))
    return project.compose('exec', '-T', 'intech-postgres', 'psql', '-XqAtw', '-v', 'ON_ERROR_STOP=1',
                           '-U', 'intech_owner', '-d', database, '-c', sql).decode().strip()


def proof(project, database):
    instance = database.removeprefix('intech_staging_')
    identity = psql(project, database, "SELECT datname || '|' || shobj_description(oid,'pg_database') FROM pg_database WHERE datname=current_database()");
    require(identity == f'{database}|intech-deployment:{instance}')


def fingerprint(project, database, tables=None, existing=None):
    if tables is None:
        names = psql(project, database, "SELECT schemaname||'.'||tablename FROM pg_tables WHERE schemaname NOT IN ('pg_catalog','information_schema','procurement') ORDER BY 1").splitlines()
        require(35 <= len(names) <= 125)
    else:
        names = list(tables)
    require(all(re.fullmatch(r'[a-zA-Z_0-9]+\.[a-zA-Z_0-9]+', name) for name in names))
    parts = []
    for name in names:
        table = '.'.join('"' + piece + '"' for piece in name.split('.'))
        predicate = ''
        if existing is not None and name in existing:
            values = existing[name]
            predicate = " WHERE to_jsonb(t)->>'" + ('UserId' if name == 'identity.credentials' else 'Id') + "' IN (" + ','.join("'" + value + "'" for value in values) + ')' if values else ' WHERE false'
        parts.append(f"SELECT '{name}' AS k,count(*)::text||':'||encode(sha256(convert_to(coalesce(string_agg(j,',' ORDER BY j),''),'UTF8')),'hex') AS v FROM (SELECT to_jsonb(t)::text AS j FROM {table} t{predicate}) q")
    return json.loads(psql(project, database, 'SELECT json_object_agg(k,v) FROM (' + ' UNION ALL '.join(parts) + ') f'))


def existing_keys(project, database):
    rows = {}
    for table, column in (('identity.users','Id'), ('identity.credentials','UserId'), ('identity.memberships','Id'), ('organization.companies','Id')):
        ids = psql(project, database, f'SELECT "{column}" FROM {table}').splitlines()
        require(all(re.fullmatch('[0-9a-f-]{36}', value) for value in ids))
        rows[table] = ids
    return rows


def backup(project, directory):
    proof(project, project.database)
    size = int(psql(project, project.database, 'SELECT pg_database_size(current_database())'))
    require(size <= 128 * 1024**2)
    dump = project.compose('exec', '-T', 'intech-postgres', 'pg_dump', '-U', 'intech_owner', '-d', project.database,
                           '-Fc', '--no-acl', timeout=150)
    require(dump.startswith(b'PGDMP'))
    payloads = {'database': dump, 'configuration': configuration_archive(project)}
    for name, payload in payloads.items():
        from procurement_uat import run
        cert = UAT / 'private' / 'backup.crt'
        target = directory / (name + '.cms')
        write(target, run('openssl', 'cms', '-encrypt', '-binary', '-outform', 'DER', '-aes-256-gcm', str(cert), data=payload))
        check = openssl('cms', '-decrypt', '-binary', '-inform', 'DER', '-in', target, '-recip', cert,
                        '-inkey', UAT / 'private' / 'backup.key')
        require(check == payload)
    return dump


def prereq(project, database, rehearsal):
    proof(project, database)
    add = ['CREATE SCHEMA IF NOT EXISTS procurement AUTHORIZATION intech_migration;']
    if rehearsal:
        add += [f'REVOKE ALL ON DATABASE {database} FROM PUBLIC;',
                f'GRANT CONNECT,CREATE,TEMP ON DATABASE {database} TO intech_migration;',
                f'GRANT CONNECT ON DATABASE {database} TO intech_app;',
                'GRANT CREATE ON SCHEMA public TO intech_migration;']
        for schema in BASE:
            add += [f'GRANT USAGE ON SCHEMA {schema} TO intech_migration,intech_app;',
                    f'GRANT SELECT,INSERT,UPDATE,DELETE ON ALL TABLES IN SCHEMA {schema} TO intech_migration,intech_app;']
    add += ['GRANT USAGE ON SCHEMA procurement TO intech_app,intech_backup;',
            'ALTER DEFAULT PRIVILEGES FOR ROLE intech_migration IN SCHEMA procurement GRANT SELECT,INSERT,UPDATE,DELETE ON TABLES TO intech_app;',
            'ALTER DEFAULT PRIVILEGES FOR ROLE intech_migration IN SCHEMA procurement GRANT SELECT ON TABLES TO intech_backup;',
            'ALTER DEFAULT PRIVILEGES FOR ROLE intech_migration IN SCHEMA procurement GRANT USAGE,SELECT ON SEQUENCES TO intech_app;']
    psql(project, database, '\n'.join(add))


def config(project, database, migration):
    original = project.private / ('migration-config.json' if migration else 'config.json')
    require(original.is_file() and original.resolve() == original)
    value = json.loads(original.read_bytes())
    require(value['Deployment']['Instance'] == project.instance and value['Deployment']['Synthetic'] is True)
    value['Procurement'] = {'AccessEnabled': True, 'IntegratedStaging': True, 'NotificationsEnabled': False}
    source = value['ConnectionStrings']['Postgres']
    if database != project.database:
        target_id = database.removeprefix('intech_staging_')
        value['Deployment'].update(Instance=target_id, Database=database)
        value['Storage']['Enabled'] = False
        value['Redis']['Enabled'] = False
        candidate = json.loads((UAT / 'private' / 'migration-config.json').read_bytes())
        source = candidate['ConnectionStrings']['Postgres']
        value['DataProtection']['CertificatePassword'] = candidate['DataProtection']['CertificatePassword']
        source = re.sub(r'(?i)(^|;)Database=[^;]+', r'\1Database=' + database, source)
    value['ConnectionStrings']['Postgres'] = re.sub(r'(?i)(^|;)Timeout=[^;]+', r'\1Timeout=20', source)
    return json.dumps(value).encode()


def config_shape(project):
    settings = json.loads(config(project, project.database, True))
    values = {key.strip().lower(): value for key, value in
              (part.split('=', 1) for part in settings['ConnectionStrings']['Postgres'].split(';') if part)}
    return {'port': values.get('port', '5432'), 'dbBound': values.get('database') == project.database,
            'hostBound': values.get('host') == 'intech-postgres', 'roleBound': values.get('username') == 'intech_migration',
            'sslVerified': values.get('ssl mode') == 'VerifyFull',
            'rootCertificateBound': values.get('root certificate') == '/run/secrets/project-ca.crt'}


def package(kind, checksum, payload_hash):
    filename = f'procurement-{kind}-{payload_hash[:16]}.cms'
    stored = UAT / 'private' / filename
    require(stored.resolve() == stored and stored.is_file())
    with stored.open('rb') as stream:
        require(hashlib.file_digest(stream, 'sha256').hexdigest() == checksum)
    private = UAT / 'private'
    data = openssl('cms', '-decrypt', '-binary', '-inform', 'DER', '-in', stored, '-recip', private / 'transfer.crt',
                   '-inkey', private / 'transfer.key')
    require(len(data) <= 24 * 1024**2 and hashlib.sha256(data).hexdigest() == payload_hash)
    return data


def maintenance(project, directory, database, revision, parameters):
    private = directory / 'maintenance.json'
    write(private, config(project, database, True), 0o400, 1654)
    rehearsal = database != project.database
    assets = UAT / 'private' if rehearsal else project.private
    network = NETWORK if rehearsal else project.name + '_data'
    args = ['--label', 'com.intech.instance=' + project.instance, '--label', 'com.docker.compose.project=intech-staging',
            '--network', network, '--cpus', '0.2', '--memory', '512m', '--pids-limit', '96',
            '--security-opt', 'no-new-privileges:true', '--cap-drop', 'ALL', '--read-only', '--tmpfs', '/tmp:size=32m',
            '--env', 'DOTNET_ENVIRONMENT=Staging', '--env', 'DOTNET_gcServer=0', '--env', 'SSL_CERT_FILE=/run/secrets/project-ca.crt']
    for source, destination in ((private, 'config.json'), (assets / 'ca.crt', 'project-ca.crt'), (assets / 'protection.pfx', 'protection.pfx')):
        require(source.resolve() == source and source.is_file())
        args += ['--mount', f'type=bind,src={source},dst=/run/secrets/{destination},readonly']
    img = image_id('maintenance', revision)
    def invoke(*command, data=None):
        result = subprocess.run(['docker', 'run', '--rm', '-i', *args, '--entrypoint', 'dotnet', img,
                                 'Intech.DataMigration.dll', *command], input=data, capture_output=True, timeout=240)
        if result.returncode:
            safe = re.search(rb'(?m)^(procurement_[a-z_]+(?: [0-9A-Z]{5})?|Deployment migration refused or failed; private details suppressed\.(?: Phase=[a-z_]+ Type=[A-Za-z0-9_]+(?: SqlState=[0-9A-Z]{5})?)?)\s*$', result.stderr)
            status = {'command': command[0] if command[0] != '--deploy-migrate' else command[1], 'exit': result.returncode}
            if safe:
                status['failure'] = safe.group(1).decode()
            print(json.dumps(status), flush=True)
            raise RuntimeError('maintenance_operation_failed')
        return json.loads(result.stdout.decode().splitlines()[-1])
    def history(table):
        return psql(project, database, f'SELECT "MigrationId" FROM {table} ORDER BY "MigrationId"').splitlines()
    sales_table = 'sales."__SalesMigrationsHistory"'
    notification_table = 'notifications."__NotificationMigrationsHistory"'
    core, sales, notifications = history(CORE_HISTORY), history(sales_table), history(notification_table)
    require(len(sales) == 9 and len(notifications) == 1 and (len(core) == 6 or len(core) == 7 and core[-1] == SIGNATURE_SCHEMA))
    platform = invoke('--deploy-migrate', 'migrate')
    expected = core if len(core) == 7 else core + [SIGNATURE_SCHEMA]
    require(platform['status'] == 'PASS' and history(CORE_HISTORY) == expected and
            history(sales_table) == sales and history(notification_table) == notifications)
    psql(project, database, f'REVOKE INSERT,UPDATE,DELETE ON {CORE_HISTORY},{sales_table},{notification_table} FROM intech_app;')
    migrated = invoke('--deploy-migrate', 'procurement-migrate')
    require(migrated['status'] == 'PASS' and migrated['procurementMigrations'] > 0)
    psql(project, database, f'REVOKE INSERT,UPDATE,DELETE ON {MIGRATIONS} FROM intech_app;')
    records = package('snapshot', *parameters[:2])
    payload = package('identity', *parameters[2:])
    imported = invoke('--procurement-uat-import', parameters[1], str(len(records)), data=records)
    users = invoke('--procurement-uat-identity-import', parameters[3], str(len(payload)), data=payload)
    require(imported['Records'] == 701 and imported['Linked'] == 260 and users['Staged'] == 24)
    repeated = invoke('--procurement-uat-identity-import', parameters[3], str(len(payload)), data=payload)
    require(repeated['Replay'] and repeated['Staged'] == users['Staged'])
    return {'migrations': migrated['procurementMigrations'], 'coreMigrationsAdded': len(expected) - len(core),
            'records': imported['Records'], 'linked': imported['Linked'],
            'accounts': users['Staged'], 'activeAccounts': users['WithProjectAccess'], 'identityReplay': True}


def outside(project):
    return {row['id']: {field: preservation_value(field, row[field]) for field in PRESERVATION_FIELDS}
            for row in inventory() if row['project'] != project.name}


def unchanged_postgres_data(project, database, before, keys):
    before.pop('public.__EFMigrationsHistory')
    after = fingerprint(project, database, before, keys)
    require(before == after)
    return len(before)


def rehearsal(project, image, parameters):
    proof(project, project.database)
    token = secrets.token_hex(16)
    directory = RUN / token
    directory.mkdir(mode=0o700)
    dump = backup(project, directory)
    database = 'intech_staging_' + token
    verify()
    original_compose = project.compose
    def rehearsal_compose(*args, **kwargs):
        require(args[:3] == ('exec', '-T', 'intech-postgres'))
        return docker('exec', DATABASE_CONTAINER, *args[3:], **kwargs)
    project.compose = rehearsal_compose
    try:
        psql(project, 'postgres', f'CREATE DATABASE {database} TEMPLATE template0')
        psql(project, 'postgres', f"COMMENT ON DATABASE {database} IS 'intech-deployment:{token}'; REVOKE CONNECT ON DATABASE {database} FROM PUBLIC;")
        docker('exec', '-i', DATABASE_CONTAINER, 'pg_restore', '-U', 'intech_owner', '-d', database, '--exit-on-error', '--no-acl', data=dump, timeout=160)
        before = fingerprint(project, database)
        keys = existing_keys(project, database)
        prereq(project, database, True)
        result = maintenance(project, directory, database, image, parameters)
        result['erpTablesPreserved'] = unchanged_postgres_data(project, database, before, keys)
    finally:
        project.compose = original_compose
    result['stagingInstance'] = project.instance
    result['release'] = image
    result['packages'] = parameters
    result['at'] = time.time()
    write(directory / 'rehearsal.json', json.dumps(result))
    return {**result, 'rehearsal': token}


def release_override(directory, api, web):
    target = directory / 'compose.procurement.json'
    write(target, json.dumps({'services': {
        'intech-api': {'image': 'intech-procurement-preview-api:uat-local-' + api[:12]},
        'intech-web': {'image': 'intech-procurement-preview-web:uat-local-' + web[:12]},
    }}))
    return target


def public_smoke():
    results = {}
    client = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    for route, expected in (('/login', 200), ('/api/auth/me', 401), ('/api/procurement/workspace', 401)):
        for _ in range(8):
            try:
                request = urllib.request.Request('https://intech-erp-staging.pages.dev' + route, headers={'User-Agent': 'curl/8.0'})
                with client.open(request, timeout=12) as reply:
                    status = reply.status
            except urllib.error.HTTPError as error:
                status = error.code
            if status == expected:
                break
            time.sleep(2)
        results[route] = status
        if status != expected:
            print(json.dumps({'publicCheck': results, 'expectedStatus': expected}), flush=True)
            raise RuntimeError('public_api_health_gate')
    return results


def gateway_procurement_status(project):
    ctx = ssl.create_default_context(cafile=str(project.private / 'ca.crt'))
    client = urllib.request.build_opener(urllib.request.ProxyHandler({}), urllib.request.HTTPSHandler(context=ctx))
    try:
        with client.open('https://localhost:18081/api/procurement/workspace', timeout=15) as reply:
            return reply.status
    except urllib.error.HTTPError as error:
        return error.code


def sales_session_smoke(project):
    proof(project, project.database)
    seed_file = project.private / 'seed.json'
    require(seed_file.is_file() and seed_file.resolve() == seed_file)
    seeds = json.loads(seed_file.read_bytes())
    require(isinstance(seeds, list))
    persona = next((value for value in seeds if value['username'] == 'manager-isv-demo'), None)
    if persona is None:
        return {'login': 'NOT RUN', 'reason': 'existing_sales_test_persona_unavailable'}
    eligible = psql(project, project.database, '''
        SELECT "Active" AND coalesce("LockedUntil" <= now(),true) AND "FailedAttempts"=0
        FROM identity.users WHERE "Username"='manager-isv-demo' AND "Role"='manager'
    ''')
    if eligible != 't':
        return {'login': 'NOT RUN', 'reason': 'existing_sales_test_persona_ineligible'}
    must_change = psql(project, project.database, '''SELECT "MustChangePassword" FROM identity.users WHERE "Username"='manager-isv-demo' ''')
    password = persona.get('password' if must_change == 't' else 'changedPassword')
    if not isinstance(password, str) or len(password) < 12:
        return {'login': 'NOT RUN', 'reason': 'existing_sales_test_password_unavailable'}
    client = urllib.request.build_opener(urllib.request.ProxyHandler({}), urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
    def call(route, body=None, token=None):
        headers = {'Accept': 'application/json', 'User-Agent': 'curl/8.0'}
        if token:
            headers['X-CSRF-TOKEN'] = token
            headers['Content-Type'] = 'application/json'
            headers['Origin'] = 'https://intech-erp-staging.pages.dev'
        request = urllib.request.Request('https://intech-erp-staging.pages.dev' + route, headers=headers,
                                         data=json.dumps(body).encode() if body is not None else None)
        try:
            with client.open(request, timeout=20) as reply:
                return reply.status, reply.read(1024 * 1024)
        except urllib.error.HTTPError as error:
            return error.code, b''
    status, csrf = call('/api/auth/csrf')
    if status != 200:
        return {'login': 'NOT RUN', 'csrfStatus': status}
    status, _ = call('/api/auth/login', {'username': persona['username'], 'password': password}, json.loads(csrf)['token'])
    if status != 200:
        return {'login': status, 'reason': 'existing_sales_test_login_rejected'}
    try:
        auth, _ = call('/api/auth/me')
        sales, _ = call('/api/sales/customers')
        procurement, _ = call('/api/procurement/workspace')
        return {'login': status, 'session': auth, 'salesRead': sales, 'procurementWithoutGrant': procurement}
    finally:
        status, csrf = call('/api/auth/csrf')
        if status == 200:
            call('/api/auth/logout', {}, json.loads(csrf)['token'])


def importer_id():
    parts = bytearray(hashlib.sha256(b'intech-synthetic-v1\nprocurement-uat/identity-import').digest()[:16])
    parts[6] = (parts[6] & 15) | 80
    parts[8] = (parts[8] & 63) | 128
    return parts.hex()


def disable_imported_users(project):
    if not psql(project, project.database, "SELECT to_regclass('procurement.module_access')"):
        return
    operator = importer_id()
    psql(project, project.database, f'''
        UPDATE identity.users AS u SET "Active"=false,"SessionVersion"="SessionVersion"+1
        FROM procurement.module_access AS a
        WHERE u."Id"=a."UserId" AND a."ProcurementOnly" AND a."GrantedBy"='{operator}'::uuid AND u."Active";
    ''')


def validate_imported_accounts(project, expected):
    operator = importer_id()
    scope = f'''FROM identity.users u JOIN procurement.module_access a ON a."UserId"=u."Id"
                WHERE a."ProcurementOnly" AND a."GrantedBy"='{operator}'::uuid AND a."RevokedAt" IS NULL AND u."Role"='viewer' '''
    active, paused, total = map(int, psql(project, project.database, f'''
        SELECT count(*) FILTER(WHERE u."Active"), count(*) FILTER(WHERE NOT u."Active" AND u."SessionVersion"=2), count(*) {scope}
    ''').split('|'))
    require(total == expected and active + paused == expected)
    if paused:
        psql(project, project.database, f'''
            UPDATE identity.users SET "Active"=true WHERE "Id" IN (
                SELECT u."Id" {scope} AND NOT u."Active" AND u."SessionVersion"=2
            )
        ''')
    return {'activeAccounts': expected, 'reactivatedAfterRollback': paused}


def rollback(project, release_id):
    directory = RUN / ('release-' + release_id)
    require(directory.resolve() == directory and directory.stat().st_uid == 0)
    release = json.loads((directory / 'release.json').read_bytes())
    active = {row['service']: row['image'] for row in project.containers()}
    require(active['intech-api'] == image_id('api', release['api']) and active['intech-web'] == image_id('web', release['web']))
    cert = UAT / 'private' / 'backup.crt'
    saved = openssl('cms', '-decrypt', '-binary', '-inform', 'DER', '-in', directory / 'configuration.cms', '-recip', cert,
                   '-inkey', UAT / 'private' / 'backup.key')
    with tarfile.open(fileobj=io.BytesIO(saved), mode='r:') as archive:
        member = archive.getmember('secrets/config.json')
        require(member.isfile() and member.size < 128 * 1024)
        old_config = archive.extractfile(member).read()
    config = json.loads(old_config)
    require(config['Deployment']['Instance'] == project.instance and not config.get('Procurement', {}).get('AccessEnabled'))
    project.compose('stop', '--timeout', '20', 'intech-api', 'intech-worker')
    disable_imported_users(project)
    atomic(project.private / 'config.json', old_config)
    project.compose('up', '-d', '--no-deps', '--pull', 'never', '--force-recreate', '--wait', '--wait-timeout', '160', *APPS)
    project.health()
    delivery = ROOT / 'delivery' / 'config.json'
    options = json.loads(delivery.read_bytes())
    if release['stagingTimerWasEnabled'] and 'staging' not in options['enabledTargets']:
        options['enabledTargets'].append('staging')
        atomic(delivery, json.dumps(options).encode())
    return {'restoredPreviousApplication': True, 'importedAccountsDisabled': True, 'databaseRestoredInPlace': False}


def legacy_password_hotfix(project, release_id, revision):
    proof(project, project.database)
    directory = RUN / ('release-' + release_id)
    require(directory.resolve() == directory and directory.stat().st_uid == 0)
    receipt = directory / 'release.json'
    overlay = directory / 'compose.procurement.json'
    old_receipt, old_overlay = receipt.read_bytes(), overlay.read_bytes()
    release, spec = json.loads(old_receipt), json.loads(old_overlay)
    active = {row['service']: row['image'] for row in project.containers()}
    current = image_id('api', release['api'])
    candidate = image_id('api', revision)
    require(active['intech-api'] == current and active['intech-web'] == image_id('web', release['web']))
    require(json.loads((project.private / 'config.json').read_bytes())['Procurement']['IntegratedStaging'] is True)
    source = f'''FROM procurement.module_access AS a JOIN identity.credentials AS c ON c."UserId"=a."UserId"
        WHERE a."UserId"=u."Id" AND a."ProcurementOnly" AND a."RevokedAt" IS NULL
          AND a."GrantedBy"='{importer_id()}'::uuid AND u."Active" AND u."Role"='viewer'
          AND u."LegacyKey" IS NOT NULL AND u."MustChangePassword"
          AND NOT EXISTS (SELECT FROM audit.events e WHERE e."Action"='password_reset' AND e."ResourceId"=u."Id"
                         AND e."At">=a."GrantedAt")'''
    result = {'api': revision}
    try:
        spec['services']['intech-api']['image'] = 'intech-procurement-preview-api:uat-local-' + revision[:12]
        atomic(overlay, json.dumps(spec).encode())
        project.compose_args += ['-f', str(overlay)]
        try:
            project.compose('up','-d','--no-deps','--pull','never','--force-recreate','--wait','--wait-timeout','160','intech-api')
            project.health()
            result['public'] = public_smoke()
            rows = project.containers()
            require(len(rows) == 7 and all(row['health'] == 'healthy' for row in rows))
            require(next(row['image'] for row in rows if row['service'] == 'intech-api') == candidate)
            release['api'] = revision
            atomic(receipt, json.dumps(release).encode())
            result['legacyPasswordFlagsCleared'] = int(psql(project, project.database, f'''
                WITH cleared AS (UPDATE identity.users AS u SET "MustChangePassword"=false {source} RETURNING 1)
                SELECT count(*) FROM cleared
            '''))
        finally:
            project.compose_args = project.compose_args[:-2]
    except Exception:
        atomic(receipt, old_receipt)
        atomic(overlay, old_overlay)
        project.compose_args += ['-f', str(overlay)]
        try:
            project.compose('up','-d','--no-deps','--pull','never','--force-recreate','--wait','--wait-timeout','160','intech-api')
            project.health()
        finally:
            project.compose_args = project.compose_args[:-2]
        raise
    return result


def cutover(project, image, api, web, rehearsal_id, parameters):
    checked = json.loads((RUN / rehearsal_id / 'rehearsal.json').read_bytes())
    require(checked['stagingInstance'] == project.instance and checked['release'] == image and checked['packages'] == parameters)
    require(time.time() - checked['at'] < 86400)
    image_ids = (image_id('api', api), image_id('web', web))
    directory = RUN / ('release-' + secrets.token_hex(16))
    directory.mkdir(mode=0o700)
    override = release_override(directory, api, web)
    source = project.private / 'config.json'
    old_config = source.read_bytes()
    new_config = config(project, project.database, False)
    delivery = ROOT / 'delivery' / 'config.json'
    original_delivery = delivery.read_bytes()
    options = json.loads(original_delivery)
    require(set(options['enabledTargets']).issubset({'staging','production'}))
    staging_was_enabled = 'staging' in options['enabledTargets']
    options['enabledTargets'] = [target for target in options['enabledTargets'] if target != 'staging']
    live = False
    try:
        project.compose('stop', '--timeout', '20', 'intech-api', 'intech-worker')
        before = fingerprint(project, project.database)
        keys = existing_keys(project, project.database)
        backup(project, directory)
        prereq(project, project.database, False)
        result = maintenance(project, directory, project.database, image, parameters)
        result['erpTablesPreserved'] = unchanged_postgres_data(project, project.database, before, keys)
        atomic(source, new_config)
        atomic(delivery, json.dumps(options).encode())
        project.compose_args += ['-f', str(override)]
        try:
            project.compose('up', '-d', '--no-deps', '--pull', 'never', '--force-recreate', '--wait', '--wait-timeout', '160', *APPS)
            project.health()
            running = {row['service']: row for row in project.containers()}
            require(all(row['state'] == 'running' and row['health'] == 'healthy' for row in running.values()))
            require(tuple(running[name]['image'] for name in ('intech-api','intech-web')) == image_ids)
            internal = gateway_procurement_status(project)
            print(json.dumps({'ownedGatewayProcurementStatus': internal}), flush=True)
            require(internal == 401)
            public = public_smoke()
            result.update(validate_imported_accounts(project, result['activeAccounts']))
            result.update(api=api, web=web, healthy=len(running), stagingTimerPaused=True, releaseDirectory=directory.name,
                          stagingTimerWasEnabled=staging_was_enabled, public=public)
            write(directory / 'release.json', json.dumps(result))
            live = True
            return result
        finally:
            project.compose_args = project.compose_args[:-2]
    finally:
        if not live:
            disable_imported_users(project)
            atomic(source, old_config)
            atomic(delivery, original_delivery)
            project.compose('up', '-d', '--no-deps', '--pull', 'never', '--force-recreate', '--wait', '--wait-timeout', '160', *APPS)
            project.health()


def main():
    require(os.geteuid() == 0 and STAGING.resolve() == STAGING)
    project_state(inventory())
    os.umask(0o077)
    RUN.mkdir(mode=0o700, exist_ok=True)
    require(RUN.resolve() == RUN and RUN.stat().st_uid == 0)
    with (ROOT / 'delivery' / 'poll.lock').open('a') as timer:
        for attempt in range(20):
            try:
                fcntl.flock(timer, fcntl.LOCK_EX | fcntl.LOCK_NB)
                break
            except BlockingIOError:
                if attempt == 19:
                    raise
                time.sleep(2)
        project = Project(STAGING)
        if not hasattr(project, 'database'):
            project.database = 'intech_staging_' + project.instance
        with exclusive(project):
            baseline = outside(project)
            action, *args = sys.argv[1:]
            require(all(re.fullmatch('[0-9a-f]{32,64}', value) for value in args))
            if action == 'preflight' and not args:
                proof(project, project.database)
                settings = json.loads((project.private / 'config.json').read_bytes())
                result = {'ownedDatabase': True, 'accessMode': settings['Deployment'].get('AccessMode'), 'erpTables': len(fingerprint(project, project.database)),
                          'runningServices': len(project.containers()),
                          'coreMigrations': int(psql(project, project.database, 'SELECT count(*) FROM public."__EFMigrationsHistory"')),
                          'targetConfig': config_shape(project)}
            elif action == 'sales-smoke' and not args:
                result = sales_session_smoke(project)
            elif action in ('load-api', 'load-maintenance') and len(args) == 2:
                result = load_images(args[0], args[1], action.removeprefix('load-'))
            elif action == 'rehearsal' and len(args) == 5:
                result = rehearsal(project, args[0], args[1:])
                for key in ('packages','stagingInstance','at'):
                    result.pop(key)
            elif action == 'cutover' and len(args) == 8:
                result = cutover(project, *args[:4], args[4:])
            elif action == 'rollback' and len(args) == 1 and re.fullmatch('[0-9a-f]{32}', args[0]):
                result = rollback(project, args[0])
            elif action == 'legacy-password-hotfix' and len(args) == 2 and re.fullmatch('[0-9a-f]{32}', args[0]) and re.fullmatch('[0-9a-f]{40}', args[1]):
                result = legacy_password_hotfix(project, *args)
            else:
                raise ValueError('unsupported_operation')
            require(baseline == outside(project))
            print(json.dumps({'status': 'PASS', 'operation': action, 'preservedOtherContainers': len(baseline), **result}), flush=True)


if __name__ == '__main__':
    try:
        main()
    except Exception as error:
        import traceback
        frames = traceback.extract_tb(error.__traceback__)
        print('REFUSED integrated Procurement: ' + type(error).__name__ + ' ' + '/'.join(f'{frame.name}:{frame.lineno}' for frame in frames[-4:]), file=sys.stderr)
        sys.exit(2)
