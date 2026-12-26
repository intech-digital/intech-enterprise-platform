"""Release Procurement into the current, project-owned ERP Staging runtime."""

import fcntl
import hashlib
import json
import os
import re
import secrets
import stat
import sys
import time
import urllib.error
import urllib.request

from configure import openssl, require, write
from manage import Project, exclusive, preservation_value
from procurement_uat import ROOT, STAGING, UAT, docker, image_id, inventory, load_images, project_state
from recovery import configuration_archive


APPS = ('intech-api', 'intech-worker', 'intech-web')
RUN = STAGING / 'integrated-procurement'
BASE = ('public', 'identity', 'organization', 'audit', 'storage', 'sales', 'notifications', 'reporting')
MIGRATIONS = 'procurement."__ProcurementMigrationsHistory"'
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
                           '-Fc', '--no-owner', '--no-acl', timeout=150)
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
        add += [f'REVOKE ALL ON DATABASE {database} FROM PUBLIC;', f'GRANT CONNECT ON DATABASE {database} TO intech_migration,intech_app;']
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
    source = re.sub(r'(?i)(^|;)Timeout=[^;]+', r'\1Timeout=20', source)
    value['ConnectionStrings']['Postgres'] = source
    if database != project.database:
        target_id = database.removeprefix('intech_staging_')
        value['Deployment'].update(Instance=target_id, Database=database)
        value['Storage']['Enabled'] = False
        value['Redis']['Enabled'] = False
        value['ConnectionStrings']['Postgres'] = re.sub(r'(?i)(^|;)Database=[^;]+', r'\1Database=' + database, source)
    return json.dumps(value).encode()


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
    args = ['--label', 'com.intech.instance=' + project.instance, '--label', 'com.docker.compose.project=intech-staging',
            '--network', project.name + '_data', '--cpus', '0.2', '--memory', '512m', '--pids-limit', '96',
            '--security-opt', 'no-new-privileges:true', '--cap-drop', 'ALL', '--read-only', '--tmpfs', '/tmp:size=32m',
            '--env', 'DOTNET_ENVIRONMENT=Staging', '--env', 'DOTNET_gcServer=0']
    for source, destination in ((private, 'config.json'), (project.private / 'ca.crt', 'project-ca.crt'), (project.private / 'protection.pfx', 'protection.pfx')):
        require(source.resolve() == source and source.is_file())
        args += ['--mount', f'type=bind,src={source},dst=/run/secrets/{destination},readonly']
    img = image_id('maintenance', revision)
    def invoke(*command, data=None):
        result = docker('run', '--rm', '-i', *args, '--entrypoint', 'dotnet', img, 'Intech.DataMigration.dll', *command, data=data, timeout=240)
        return json.loads(result.decode().splitlines()[-1])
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
    return {'migrations': migrated['procurementMigrations'], 'records': imported['Records'], 'linked': imported['Linked'],
            'accounts': users['Staged'], 'activeAccounts': users['WithProjectAccess'], 'identityReplay': True}


def outside(project):
    return {row['id']: {field: preservation_value(field, row[field]) for field in PRESERVATION_FIELDS}
            for row in inventory() if row['project'] != project.name}


def unchanged_postgres_data(project, database, before, keys):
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
    psql(project, 'postgres', f'CREATE DATABASE {database} TEMPLATE template0')
    psql(project, 'postgres', f"COMMENT ON DATABASE {database} IS 'intech-deployment:{token}'; REVOKE CONNECT ON DATABASE {database} FROM PUBLIC;")
    from manage import execute
    execute([*project.compose_args, 'exec', '-T', 'intech-postgres', 'pg_restore', '-U', 'intech_owner',
             '-d', database, '--exit-on-error', '--no-owner', '--no-acl'], project.env, input=dump, timeout=160)
    before = fingerprint(project, database)
    keys = existing_keys(project, database)
    prereq(project, database, True)
    result = maintenance(project, directory, database, image, parameters)
    result['erpTablesPreserved'] = unchanged_postgres_data(project, database, before, keys)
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
    for route, expected in (('/login', 200), ('/api/auth/me', 401), ('/api/procurement/workspace', 401)):
        for _ in range(4):
            try:
                with urllib.request.urlopen('https://intech-erp-staging.pages.dev' + route, timeout=12) as reply:
                    status = reply.status
            except urllib.error.HTTPError as error:
                status = error.code
            if status == expected:
                break
            time.sleep(2)
        require(status == expected)
        results[route] = status
    return results


def disable_imported_users(project):
    if not psql(project, project.database, "SELECT to_regclass('procurement.module_access')"):
        return
    parts = bytearray(hashlib.sha256(b'intech-synthetic-v1\nprocurement-uat/identity-import').digest()[:16])
    parts[6] = (parts[6] & 15) | 80
    parts[8] = (parts[8] & 63) | 128
    operator = parts.hex()
    psql(project, project.database, f'''
        UPDATE identity.users AS u SET "Active"=false,"SessionVersion"="SessionVersion"+1
        FROM procurement.module_access AS a
        WHERE u."Id"=a."UserId" AND a."ProcurementOnly" AND a."GrantedBy"='{operator}'::uuid AND u."Active";
    ''')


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
            result.update(api=api, web=web, healthy=len(running), stagingTimerPaused=True, releaseDirectory=directory.name,
                          stagingTimerWasEnabled=staging_was_enabled, public=public_smoke())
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
        fcntl.flock(timer, fcntl.LOCK_EX | fcntl.LOCK_NB)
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
                          'runningServices': len(project.containers())}
            elif action in ('load-api', 'load-maintenance') and len(args) == 2:
                result = load_images(args[0], args[1], action.removeprefix('load-'))
            elif action == 'rehearsal' and len(args) == 5:
                result = rehearsal(project, args[0], args[1:])
                for key in ('packages','stagingInstance','at'):
                    result.pop(key)
            elif action == 'cutover' and len(args) == 8:
                result = cutover(project, *args[:4], args[4:])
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
