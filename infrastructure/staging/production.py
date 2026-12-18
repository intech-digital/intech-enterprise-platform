#!/usr/bin/env python3
"""Provision only the approved, loopback-only Production installation."""
import argparse
import hashlib
import json
import os
import pathlib
import re
import secrets
import ssl
import sys
import time

from configure import PRODUCTION_HOST, configure, require, write
from manage import ROOT, Project, exclusive, execute, inspect
from networking import choose, occupied
from production_approval import approved_budget

PARENT = ROOT / 'production'
DIRECTORY = PARENT / 'runtime'
SERVICES = ('intech-postgres', 'intech-redis', 'intech-storage')
DEPENDENCIES = ('POSTGRES_IMAGE', 'REDIS_IMAGE', 'STORAGE_IMAGE')
RELEASE_IMAGES = {f'intech-{name}': name.upper()+'_IMAGE' for name in ('api','web','worker','maintenance')}
ASSETS = ROOT / 'scripts' / 'production' / 'infrastructure' / 'staging'
HISTORY = {'core':'public."__EFMigrationsHistory"','sales':'sales."__SalesMigrationsHistory"',
           'notifications':'notifications."__NotificationMigrationsHistory"'}


def release_refs(manifest):
    require(manifest.get('repository')=='https://github.com/intech-digital/intech-enterprise-platform')
    require(re.fullmatch(r'[a-f0-9]{40}',manifest.get('gitCommit','')) and manifest.get('version')=='v0.1.0-rc.5')
    require(manifest.get('productionRuntimeEligible') is True and manifest.get('productionReady') is False)
    require(manifest['tests']['failed']==0 and manifest['tests']['skipped']==0)
    require(set(manifest['migrations'])==set(HISTORY) and all(manifest['migrations'].values()))
    images=manifest['images']
    require(len(images)==len(RELEASE_IMAGES) and {image['name'] for image in images}==set(RELEASE_IMAGES))
    for image in images:
        ref=image['immutable']
        require(image['visibility']=='private' and image['pull']=='PASS')
        require(re.fullmatch('sha256:[a-f0-9]{64}',image['digest']) and ref=='ghcr.io/intech-digital/'+image['name']+'@'+image['digest'])
    return {RELEASE_IMAGES[image['name']]:image['immutable'] for image in images}


def provision(manifest_path, digest):
    approved_budget(PARENT)
    require(pathlib.Path(__file__).resolve().parent==ASSETS)
    require(DIRECTORY==DIRECTORY.resolve() and not DIRECTORY.exists())
    require(manifest_path==manifest_path.resolve() and manifest_path.is_relative_to(ROOT/'releases') and manifest_path.is_file())
    content=manifest_path.read_bytes()
    require(hashlib.sha256(content).hexdigest()==digest)
    manifest=json.loads(content)
    refs=release_refs(manifest)
    for ref in refs.values():
        labels=json.loads(execute(['docker','image','inspect',ref,'--format','{{json .Config.Labels}}']))
        require(labels.get('org.opencontainers.image.revision')==manifest['gitCommit'] and labels.get('org.opencontainers.image.version')==manifest['version'] and labels.get('org.opencontainers.image.source')==manifest['repository'])

    for resource in ('container','network','volume'):
        listed=execute(['docker',resource,'ls','-q','--filter','label=com.docker.compose.project=intech-production'])
        require(not listed.strip())
    require(not execute(['ss','-Hln','sport = :18080']).strip())
    staging=Project(ROOT/'staging')
    staging.validate();staging.health();staging.runtime();staging.preserved()
    dependencies=manifest['productionDependencies']['images']
    require(set(dependencies)==set(DEPENDENCIES))
    image_ids={}
    for key in DEPENDENCIES:
        item=dependencies[key]
        name=key.removesuffix('_IMAGE').lower()
        tag='intech-local/intech-'+name+':production-rc5-dependency'
        require(item['tag']==tag and re.fullmatch('sha256:[a-f0-9]{64}',item['id']))
        require(execute(['docker','image','inspect',tag,'--format','{{.Id}}']).decode().strip()==item['id'])
        image_ids[key]=item['id']
    inventory=inspect(execute(['docker','ps','-aq','--no-trunc']).decode().splitlines())
    nets=choose(occupied())
    backup=ROOT/'backups'/'production'
    require(backup==backup.resolve() and not backup.is_symlink())
    backup.mkdir(mode=0o700,exist_ok=True)
    require(not list(backup.iterdir()))
    configure(DIRECTORY,secrets.token_hex(16),nets['edgeSubnet'],nets['dataSubnet'],nets['ingressSubnet'],production=True)
    write(DIRECTORY/'preservation-baseline.json',json.dumps({'containers':{'output':inventory}}))
    write(DIRECTORY/'release-manifest.json',content)
    write(DIRECTORY/'dependency-images.json',json.dumps(image_ids))
    values={**refs,**{key:image_ids[key] for key in DEPENDENCIES}}
    with (DIRECTORY/'release.env').open('a') as stream:
        stream.writelines(f'{key}={value}\n' for key,value in values.items())


def verify_database(project, migrations):
    identity=project.pg_owner("SELECT current_database() || '|' || shobj_description(oid,'pg_database') FROM pg_database WHERE datname=current_database();").decode().strip()
    require(identity==project.database+'|intech-deployment:'+project.instance)
    for module,table in HISTORY.items():
        actual=project.pg_owner('SELECT "MigrationId" FROM '+table+' ORDER BY "MigrationId";').decode().splitlines()
        require(actual==migrations[module])
    counts=project.maintenance('status')
    require(all(counts[key]==0 for key in ('users','customers','opportunities')))
    return counts


def verify_runtime(project):
    manifest=json.loads((project.directory/'release-manifest.json').read_bytes())
    project.health()
    runtime=project.runtime()
    verify_database(project,manifest['migrations'])
    storage=project.maintenance('storage-fingerprint')['storage']
    require(storage['Objects']==0 and len(storage['Fingerprint'])==64)
    preserve=project.preserved()
    return {'status':'PASS','version':manifest['version'],'sourceCommit':manifest['gitCommit'],
            'productionEnvironment':'Production','gateway':'127.0.0.1:18080','domain':PRODUCTION_HOST,
            'services':{entry['service']:entry['health'] for entry in runtime},
            'migrationCounts':{key:len(values) for key,values in manifest['migrations'].items()},
            'businessRowsSeeded':False,'storageObjectsAfterProof':0,'disabledBusinessDispatch':True,
            'otherContainersMatched':preserve.get('compared',0)}


def initialize(project):
    project.resource_check();project.network_check();project.containers()
    manifest=json.loads((project.directory/'release-manifest.json').read_bytes())
    project.compose('up','-d','--pull','never','--wait','--wait-timeout','150',*SERVICES)
    database=project.pg_owner("SELECT current_database() || '|' || shobj_description(oid,'pg_database') FROM pg_database WHERE datname=current_database();").decode().strip()
    require(database==project.database+'|intech-deployment:'+project.instance)
    tables=project.pg_owner("SELECT count(*) FROM information_schema.tables WHERE table_schema NOT IN ('pg_catalog','information_schema');").decode().strip()
    if tables=='0':
        project.maintenance('migrate')
        project.revoke_history_writes()
    verify_database(project,manifest['migrations'])
    proof=project.maintenance('storage-smoke')['storage']
    require(proof['AnonymousDenied'] is True and proof['TestObjectRemoved'] is True)
    project.compose('up','-d','--pull','never','--wait','--wait-timeout','150')
    return verify_runtime(project)


def observe(project):
    resources=project.resource_check()
    containers=project.runtime()
    project.preserved()
    gateway=next(row for row in containers if row['service']=='intech-nginx')
    responses=[]
    for line in execute(['docker','logs','--tail','250',gateway['id']],timeout=15).decode().splitlines():
        try:
            event=json.loads(line)
        except ValueError:
            continue
        if event.get('code')=='proxy_response' and isinstance(event.get('status'),int) and isinstance(event.get('duration'),(int,float)):
            responses.append(event)
    certificate=execute([os.environ.get('INTECH_OPENSSL','openssl'),'x509','-in',str(project.private/'gateway.crt'),'-noout','-enddate']).decode().strip().removeprefix('notAfter=')
    db=json.loads(project.pg_owner("""SELECT json_build_object(
        'connections',(SELECT count(*) FROM pg_stat_activity WHERE datname=current_database()),
        'bytes',pg_database_size(current_database()),
        'reportRuns',(SELECT count(*) FROM reporting.runs WHERE "State" IN ('Pending','Processing')),
        'notificationEvents',(SELECT count(*) FROM notifications.events WHERE "State" IN ('Pending','Processing')));
        """))
    redis=project.compose('exec','-T','intech-redis','/bin/sh','-c','REDISCLI_AUTH=$(cat /run/secrets/redis-password) redis-cli --tls --cacert /run/secrets/ca -h intech-redis INFO memory').decode()
    memory=re.search(r'^used_memory:(\d+)',redis,re.M)
    require(memory is not None)
    backup=project.directory/'evidence'/'backup-latest.json'
    backup_age=round((time.time()-json.loads(backup.read_bytes())['at'])/3600,3) if backup.is_file() else None
    storage=project.maintenance('storage-fingerprint')['storage']
    return {'status':'PASS','resources':resources,'database':db,'redisUsedBytes':int(memory[1]),
            'storageObjects':storage['Objects'],'backupAgeHours':backup_age,
            'gatewayCertificateDays':round((ssl.cert_time_to_seconds(certificate)-time.time())/86400,2),
            'containerHealth':{row['service']:{'health':row['health'],'restartCount':row['restartCount']} for row in containers},
            'gatewayLogSample':{'responses':len(responses),'errors5xx':sum(row['status']>=500 for row in responses),
                                'maxSeconds':max((row['duration'] for row in responses),default=None)}}


def main():
    parser=argparse.ArgumentParser()
    parser.add_argument('operation',choices=['provision','initialize','status','observe','park'])
    parser.add_argument('--manifest',type=pathlib.Path)
    parser.add_argument('--manifest-sha256')
    args=parser.parse_args()
    try:
        if args.operation=='provision':
            require(args.manifest is not None and re.fullmatch('[a-f0-9]{64}',args.manifest_sha256 or ''))
            with exclusive(argparse.Namespace(directory=PARENT)):
                provision(args.manifest,args.manifest_sha256)
            result={'status':'PASS','operation':'provision','databaseInitialized':False}
        else:
            project=Project(DIRECTORY,production=True)
            with exclusive(project):
                project.validate();project.preserved()
                if args.operation=='park':
                    owned=project.containers()
                    require(len(owned)>0)
                    project.compose('stop','--timeout','30')
                    project.preserved()
                    result={'status':'PASS','operation':'park','volumesRetained':True}
                elif args.operation=='observe':
                    result=observe(project)
                else:
                    result=initialize(project) if args.operation=='initialize' else verify_runtime(project)
                project.record('production-'+args.operation,result)
        print(json.dumps(result))
    except Exception as error:
        import traceback
        frame=traceback.extract_tb(error.__traceback__)[-1]
        print(json.dumps({'status':'REFUSED','operation':args.operation,'errorClass':type(error).__name__,'file':pathlib.Path(frame.filename).name,'line':frame.lineno}),file=sys.stderr)
        return 2
    return 0


if __name__=='__main__':
    sys.exit(main())
