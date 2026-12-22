#!/usr/bin/env python3
"""Encrypted initial-runtime backup and restore to new owned targets only."""
import argparse,hashlib,hmac,json,os,pathlib,re,secrets,subprocess,sys,time
from manage import ROOT,Project,exclusive,execute,require
STAGE='target'

def maintenance_limits(group=None,base=pathlib.Path('/sys/fs/cgroup'),profile='staging'):
    if group is None:group=next(line[3:] for line in pathlib.Path('/proc/self/cgroup').read_text().splitlines() if line.startswith('0::'))
    require(profile in ('staging','production') and re.fullmatch(r'intech-'+profile+r'-maintenance-[a-f0-9]{32}\.scope',pathlib.PurePosixPath(group).name))
    directory=(base/group.lstrip('/')).resolve();require(directory.is_relative_to(base.resolve()))
    cpu=(directory/'cpu.max').read_text().split();memory=(directory/'memory.max').read_text().strip();pids=(directory/'pids.max').read_text().strip()
    require(len(cpu)==2 and all(value.isdecimal() for value in cpu) and int(cpu[0])>0 and int(cpu[1])>0 and int(cpu[0])/int(cpu[1])<=0.1+1e-9)
    require(memory.isdecimal() and 0<int(memory)<=512*1024**2 and pids.isdecimal() and 0<int(pids)<=128)
    return {'status':'PASS','cpuCap':int(cpu[0])/int(cpu[1]),'memoryCapBytes':int(memory),'pidsCap':int(pids),'enforcement':'Project-only transient cgroup v2 scope; no persistent service or shared configuration changes'}
def checkpoint(value):
    global STAGE
    STAGE=value

def crypt(project,source,target,decrypt=False):
    password=project.private/'backup-encryption-password';key=hmac.digest(password.read_bytes(),b'INTECH.backup.authentication.v1','sha256')
    if decrypt:
        actual=hmac.digest(key,source.read_bytes(),'sha256').hex();require(hmac.compare_digest(actual,source.with_suffix(source.suffix+'.mac').read_text().strip()))
    args=[os.environ.get('INTECH_OPENSSL','openssl'),'enc','-aes-256-cbc','-pbkdf2','-iter','600000','-pass','file:'+password.as_posix(),'-in',source.as_posix(),'-out',target.as_posix()]
    if decrypt:args.append('-d')
    r=subprocess.run(args,capture_output=True,timeout=180)
    if r.returncode:
        raise RuntimeError('Encryption failed')
    os.chmod(target,0o600)
    if not decrypt:
        mac=target.with_suffix(target.suffix+'.mac');fd=os.open(mac,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600)
        with os.fdopen(fd,'w') as stream:stream.write(hmac.digest(key,target.read_bytes(),'sha256').hex())
def fingerprint(project,database):
    sql="SELECT schemaname||'.'||tablename FROM pg_tables WHERE schemaname NOT IN ('pg_catalog','information_schema') ORDER BY 1;"
    def query(value):return execute([*project.compose_args,'exec','-T','intech-postgres','psql','-XAt','-v','ON_ERROR_STOP=1','-U','intech_owner','-d',database],project.env,input=value.encode()).decode().strip()
    names=query(sql).splitlines();require(len(names)>=40 and len(names)<100)
    parts=[]
    for name in names:
        require(re.fullmatch(r'[a-zA-Z_0-9]+\.[a-zA-Z_0-9]+',name));table='.'.join('"'+piece+'"' for piece in name.split('.'))
        parts.append("SELECT '"+name+"' AS k,count(*)::text||':'||md5(coalesce(string_agg(j,',' ORDER BY j),'')) AS v FROM (SELECT to_jsonb(t)::text AS j FROM "+table+" t) q")
    return json.loads(query('SELECT json_object_agg(k,v) FROM ('+' UNION ALL '.join(parts)+') fingerprints;'))
def tar_volume(project,volume,uid):
    metadata=json.loads(execute(['docker','volume','inspect',volume,'--format','{{json .Labels}}']).decode());require(metadata.get('com.docker.compose.project')==project.name and metadata.get('com.intech.instance')==project.instance)
    image=project.variables['WEB_IMAGE']
    return execute(['docker','run','--rm','--network','none','--read-only','--cap-drop','ALL','--security-opt','no-new-privileges:true','--cpus','0.2','--memory','128m','--pids-limit','32','--user',str(uid),'--mount','type=volume,source='+volume+',target=/source,readonly','--entrypoint','tar',image,'-C','/source','-cf','-','.'])
def configuration_archive(project):
    import io,tarfile
    release_files=[project.directory/name for name in ['release-manifest.json','dependency-images.json']]
    if not project.local:require(all(file.is_file() for file in release_files))
    access_files=[project.directory/name for name in ['lan-access.json','lan.overlay.yaml']] if project.access['mode']=='LanTls' else []
    if getattr(project,'production',False) and not project.local:access_files.extend([project.directory/'production.overlay.yaml',project.directory.parent/'resource-approval.json'])
    require(all(file.is_file() and not file.is_symlink() for file in access_files))
    config=io.BytesIO()
    with tarfile.open(fileobj=config,mode='w') as tar:
        for file in [project.directory/'release.env',project.directory/'ownership.json',project.directory/'compose.yml',*release_files,*access_files,*project.private.iterdir()]:
            require(not file.is_symlink())
            if file.is_file():
                archive_name=str(file.relative_to(project.directory)) if file.is_relative_to(project.directory) else file.name
                tar.add(file,arcname=archive_name)
    return config.getvalue()

def backup_directory(project):
    if project.local:return project.directory/'backups'
    return ROOT/'backups'/('production' if project.production else 'staging')

def backup(project):
    checkpoint('backup-preflight')
    project.resource_check();project.preserved();require(project.state['synthetic'] is True or project.production)
    directory=backup_directory(project)
    require(directory==directory.resolve() and not directory.is_symlink())
    directory.mkdir(mode=0o700,exist_ok=True);target=directory/('backup-'+secrets.token_hex(16));target.mkdir(mode=0o700);start=time.monotonic()
    stopped=False
    try:
        checkpoint('backup-stop');project.containers();project.compose('stop','--timeout','30','intech-api','intech-worker','intech-storage');stopped=True
        require(int(project.pg_owner('SELECT pg_database_size(current_database());').decode().strip())<128*1024**2)
        checkpoint('key-proof-write');proof_output=project.compose('run','--rm','--no-deps','maintenance','key-proof-write').decode()
        proof=json.loads([line for line in proof_output.splitlines() if line.startswith('{')][-1]);require(proof['status']=='PASS')
        checkpoint('fingerprint');project.record('recovery-progress',{'stage':'fingerprint'});fp=fingerprint(project,project.database)
        project.record('recovery-progress',{'stage':'dump'})
        checkpoint('postgres-dump');dump=project.compose('exec','-T','intech-postgres','/bin/sh','-c','cp /run/secrets/backup-pgpass /tmp/intech-backup.pgpass; chmod 600 /tmp/intech-backup.pgpass; PGPASSFILE=/tmp/intech-backup.pgpass pg_dump -h intech-postgres -U intech_backup -d "$POSTGRES_DB" -Fc --no-owner --no-acl')
        project.record('recovery-progress',{'stage':'volume-archives'})
        checkpoint('volume-archives');payloads={'postgres.dump':dump,'storage.tar':tar_volume(project,project.name+'_storage',10001),'keys.tar':tar_volume(project,project.name+'_keys',1654)}
        checkpoint('configuration-archive')
        payloads['configuration.tar']=configuration_archive(project);hashes={};bytes_count={}
        for name,content in payloads.items():
            checkpoint('encrypt-'+name)
            project.record('recovery-progress',{'stage':'encrypt-'+name})
            plain=target/(name+'.temporary');fd=os.open(plain,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600)
            with os.fdopen(fd,'wb') as stream:stream.write(content)
            try:crypt(project,plain,target/(name+'.enc'))
            finally:plain.unlink()
            hashes[name]=hashlib.sha256(content).hexdigest();bytes_count[name]=len(content)
        checksums={file.name:hashlib.sha256(file.read_bytes()).hexdigest() for file in target.glob('*.enc*')}
        manifest={'status':'PASS','instance':project.instance,'at':time.time(),'directory':str(target),'fingerprints':fp,'dataProtectionProof':proof,'plaintextSha256':hashes,'encryptedSha256':checksums,'bytes':bytes_count,'durationSeconds':round(time.monotonic()-start,3),'sameServer':True,'offServerBackup':'BLOCKED pending approved destination','encryption':'AES256-CBC PBKDF2-600000 plus encrypt-then-HMAC-SHA256; project-private separate random passphrase','retention':'No automatic deletion; proposed retention requires owner approval'}
        fd=os.open(target/'manifest.json',os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600)
        with os.fdopen(fd,'w') as stream:json.dump(manifest,stream,indent=2)
        project.record('backup-latest',manifest);return manifest
    finally:
        if stopped:
            checkpoint('backup-resume');project.compose('up','-d','--no-deps','--no-recreate','--wait','--wait-timeout','180','intech-storage','intech-api','intech-worker')
            checkpoint('backup-readiness');project.health()
        project.preserved()

def restore(project):
    checkpoint('restore-preflight')
    project.resource_check();project.preserved();manifest=json.loads((project.directory/'evidence/backup-latest.json').read_text());require(manifest['status']=='PASS' and manifest['instance']==project.instance)
    source=pathlib.Path(manifest['directory']).resolve();expected=backup_directory(project)
    require(expected==expected.resolve() and source.parent==expected and re.fullmatch('backup-[a-f0-9]{32}',source.name))
    for name,digest in manifest['encryptedSha256'].items():require(hashlib.sha256((source/name).read_bytes()).hexdigest()==digest)
    token=secrets.token_hex(16);target=source/('restore-'+token);target.mkdir(mode=0o700);database='intech_restore_'+token;start=time.monotonic()
    for name,digest in manifest['plaintextSha256'].items():
        checkpoint('decrypt-'+name)
        crypt(project,source/(name+'.enc'),target/name,True);require(hashlib.sha256((target/name).read_bytes()).hexdigest()==digest)
    checkpoint('restore-new-database');project.pg_owner(f'CREATE DATABASE {database}; COMMENT ON DATABASE {database} IS \'intech-restore:{token}\';')
    rows=execute([*project.compose_args,'exec','-T','intech-postgres','psql','-XAt','-U','intech_owner','-d',database,'-c',"SELECT count(*) FROM information_schema.tables WHERE table_schema NOT IN ('pg_catalog','information_schema');"],project.env).decode().strip();require(rows=='0')
    execute([*project.compose_args,'exec','-T','intech-postgres','pg_restore','-U','intech_owner','-d',database,'--no-owner','--no-acl','--exit-on-error'],project.env,input=(target/'postgres.dump').read_bytes())
    checkpoint('restore-fingerprint');actual=fingerprint(project,database);require(actual==manifest['fingerprints'])
    restored=[]
    for kind in ['storage','keys']:
        checkpoint('restore-volume-'+kind)
        name=project.name+'_restore_'+kind+'_'+token
        execute(['docker','volume','create','--label','com.intech.restore='+token,'--label','com.intech.instance='+project.instance,name])
        execute(['docker','run','--rm','-i','--network','none','--read-only','--cap-drop','ALL','--security-opt','no-new-privileges:true','--cpus','0.2','--memory','128m','--pids-limit','32','--user','0:0','--mount','type=volume,source='+name+',target=/restore','--entrypoint','tar',project.variables['WEB_IMAGE'],'--no-same-owner','-C','/restore','-xf','-'],input=(target/(kind+'.tar')).read_bytes())
        # Same uid0 reads restore files it created; compare archive file bytes, not tar ownership metadata.
        content=execute(['docker','run','--rm','--network','none','--read-only','--cap-drop','ALL','--cpus','0.2','--memory','128m','--pids-limit','32','--user','0:0','--mount','type=volume,source='+name+',target=/restore,readonly','--entrypoint','tar',project.variables['WEB_IMAGE'],'-C','/restore','-cf','-','.'])
        import io,tarfile
        def entries(data):
            with tarfile.open(fileobj=io.BytesIO(data)) as tar:return {m.name:hashlib.sha256(tar.extractfile(m).read()).hexdigest() for m in tar.getmembers() if m.isfile()}
        require(entries(content)==entries((target/(kind+'.tar')).read_bytes()));restored.append({'kind':kind,'volume':name,'exactFileBytesMatched':True})
    key_volume=next(v['volume'] for v in restored if v['kind']=='keys')
    # Restore created files as uid0 with original restrictive modes. Assign only this new owned key volume to its app UID.
    checkpoint('restore-key-owner');execute(['docker','run','--rm','--network','none','--cap-drop','ALL','--cap-add','CHOWN','--cpus','0.2','--memory','128m','--pids-limit','32','--user','0:0','--mount','type=volume,source='+key_volume+',target=/restore','--entrypoint','chown',project.variables['WEB_IMAGE'],'-R','1654:1654','/restore'])
    checkpoint('restore-key-decrypt');result=execute([*project.compose_args,'run','--rm','--no-deps','-T','--volume',key_volume+':/var/intech/keys','maintenance','key-proof-read'],project.env,input=(json.dumps(manifest['dataProtectionProof'])+'\n').encode()).decode()
    require(json.loads([line for line in result.splitlines() if line.startswith('{')][-1]).get('restoredKeyDecryptsOriginalProof') is True)
    for file in target.iterdir():
        if file.is_file():file.unlink()
    target.rmdir()
    result={'status':'PASS','instance':project.instance,'postgresTablesMatched':len(actual),'restoreDatabase':database,'restoredVolumes':restored,'restoredKeyDecryptsOriginalProof':True,'configurationIntegrityVerified':True,'workersStartedOnRestore':False,'durationSeconds':round(time.monotonic()-start,3),'newTargetsOnly':True,'offServerDisasterRecovery':'NOT VERIFIED','applicationRuntimeOnRestoredTargets':'NOT RUN; schema/data/object bytes and cryptographic key recovery checked'}
    project.record('restore-latest',result);project.preserved();return result

if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('operation',choices=['backup','restore']);parser.add_argument('--directory');parser.add_argument('--local',action='store_true');parser.add_argument('--production',action='store_true');args=parser.parse_args()
    try:
        target=args.directory or (ROOT/'production'/'runtime' if args.production else ROOT/'staging')
        p=Project(target,args.local,production=args.production)
        if not args.local:
            checkpoint('maintenance-boundary');p.record('maintenance-bounds',maintenance_limits(profile='production' if args.production else 'staging'))
        with exclusive(p):
            p.validate();result=backup(p) if args.operation=='backup' else restore(p)
        print(json.dumps({'status':'PASS','operation':args.operation,'sameServerOnly':True,'durationSeconds':result['durationSeconds'],'tablesMatched':result.get('postgresTablesMatched'),'restoredKeyDecryptsOriginalProof':result.get('restoredKeyDecryptsOriginalProof')}))
    except Exception as error:print(json.dumps({'status':'REFUSED','operation':'recovery','checkpoint':STAGE,'errorClass':type(error).__name__}),file=sys.stderr);sys.exit(2)
