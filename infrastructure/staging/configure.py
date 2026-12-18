#!/usr/bin/env python3
"""Generate separate project-private deployment material. No secrets on stdout."""
import argparse, base64, copy, hashlib, ipaddress, json, os, pathlib, re, secrets, shutil, subprocess, sys

HERE=pathlib.Path(__file__).resolve().parent
PRODUCTION_HOST='erp.intechservice.vn'
STAGING_SCHEMAS=['public','identity','organization','audit','storage','sales','reporting','notifications']
class Refused(Exception):pass
def require(value):
    if not value:raise Refused()
def write(path,content,mode=0o600,uid=None):
    path=pathlib.Path(path)
    with os.fdopen(os.open(path,os.O_WRONLY|os.O_CREAT|os.O_EXCL,mode),'wb') as f:
        f.write(content if isinstance(content,bytes) else content.encode())
    if os.name!='nt':
        os.chmod(path,mode)
        if uid is not None and os.geteuid()==0:os.chown(path,uid,int(os.environ.get('SUDO_GID','0')))
def machine_hash():
    raw=pathlib.Path('/etc/machine-id').read_bytes() if os.name!='nt' else os.environ.get('COMPUTERNAME','local-windows').encode()
    return hashlib.sha256(raw.strip()).hexdigest()
def command(args,env=None):
    r=subprocess.run(args,capture_output=True,env=env)
    if r.returncode:raise Refused()
    return r.stdout
def openssl(*args):return command([os.environ.get('INTECH_OPENSSL','openssl'),*map(str,args)])
def certificate_authority(directory,environment='Staging'):
    openssl('req','-x509','-newkey','rsa:3072','-noenc','-sha256','-days','365','-keyout',directory/'ca.key','-out',directory/'ca.crt','-subj','/CN=INTECH '+environment+' Project CA','-addext','basicConstraints=critical,CA:TRUE,pathlen:0','-addext','keyUsage=critical,keyCertSign,cRLSign','-addext','subjectKeyIdentifier=hash')

def tls(directory,name,san):
    key=directory/(name+'.key');csr=directory/(name+'.csr');cert=directory/(name+'.crt');ext=directory/(name+'.ext')
    openssl('req','-new','-newkey','rsa:2048','-noenc','-keyout',key,'-out',csr,'-subj','/CN='+name)
    write(ext,'basicConstraints=critical,CA:FALSE\nkeyUsage=critical,digitalSignature,keyEncipherment\nextendedKeyUsage=serverAuth\nsubjectKeyIdentifier=hash\nauthorityKeyIdentifier=keyid:always,issuer\nsubjectAltName='+san+'\n')
    openssl('x509','-req','-in',csr,'-CA',directory/'ca.crt','-CAkey',directory/'ca.key','-CAcreateserial','-out',cert,'-days','90','-sha256','-extfile',ext)

def configure(directory,instance,edge,data,ingress,local=False,template_root=None,production=False):
    require(re.fullmatch('[a-f0-9]{32}',instance) is not None)
    directory=pathlib.Path(directory).absolute();root=directory.resolve()
    require(directory==root and not directory.is_symlink() and not root.exists())
    profile='production' if production else 'staging'
    environment=profile.title()
    hostname=PRODUCTION_HOST if production else 'localhost'
    if local:require(root.is_relative_to(pathlib.Path.cwd().resolve()/'.local'/'phase10') and root.name==profile+'-'+instance)
    elif production:
        from production_approval import approved_budget
        require(str(root)=='/opt/intech-enterprise-platform/production/runtime' and os.geteuid()==0)
        approved_budget(root.parent)
    else:
        require(str(root)=='/opt/intech-enterprise-platform/staging' and os.geteuid()==0)
        receipt=json.loads((root.parent/'approval.json').read_text())
        require(receipt.get('machineIdSha256')==machine_hash() and receipt.get('stagingApproved') is True and receipt.get('resourceBudgetApproved') is True)
    edge=ipaddress.ip_network(edge);data=ipaddress.ip_network(data);ingress=ipaddress.ip_network(ingress)
    require(all(n.version==4 and n.prefixlen==24 and n.is_private for n in [edge,data,ingress]) and not edge.overlaps(data) and not edge.overlaps(ingress) and not data.overlaps(ingress))
    assets=pathlib.Path(template_root or HERE).resolve()
    root.mkdir(mode=0o700);private=root/'secrets';private.mkdir(mode=0o700)
    owner_password=secrets.token_urlsafe(32);migration_password=secrets.token_urlsafe(32);app_password=secrets.token_urlsafe(32);backup_password=secrets.token_urlsafe(32);redis_password=secrets.token_urlsafe(32);dp_password=secrets.token_urlsafe(32)
    storage_access=secrets.token_urlsafe(20);storage_secret=secrets.token_urlsafe(40);database='intech_'+profile+'_'+instance
    write(private/'postgres-owner-password',owner_password,0o440,70)
    write(private/'redis-password',redis_password,0o440,999)
    write(private/'storage-access',storage_access,0o440,10001);write(private/'storage-secret',storage_secret,0o440,10001)
    write(private/'dp-password',dp_password);write(private/'backup-encryption-password',secrets.token_urlsafe(48))
    certificate_authority(private,environment)
    for name,san in [('gateway','DNS:'+hostname),('postgres','DNS:intech-postgres,DNS:localhost,IP:127.0.0.1'),('redis','DNS:intech-redis'),('storage','DNS:intech-storage'),('protection','DNS:intech-protection')]:tls(private,name,san)
    openssl('pkcs12','-export','-inkey',private/'protection.key','-in',private/'protection.crt','-out',private/'protection.pfx','-passout','file:'+str(private/'dp-password'))
    openssl('ecparam','-name','prime256v1','-genkey','-noout','-out',private/'vapid.key')
    secret_der=openssl('ec','-in',private/'vapid.key','-outform','DER');public_der=openssl('pkey','-in',private/'vapid.key','-pubout','-outform','DER')
    require(secret_der[2:7]==b'\x02\x01\x01\x04\x20' and public_der[-65]==4)
    b64=lambda b:base64.urlsafe_b64encode(b).decode().rstrip('=')
    write(private/'push-keys.json',json.dumps({'publicKey':b64(public_der[-65:]),'privateKey':b64(secret_der[7:39])}),0o440,1654)
    base={'AllowedHosts':'localhost','Deployment':{'Approved':True,'Instance':instance,'AccessMode':'LoopbackTls','Synthetic':True,'PublicOrigin':'https://localhost:18081','TrustedProxy':str(edge.network_address+3),'PostgresHost':'intech-postgres','Database':database,'RedisHost':'intech-redis','StorageHost':'intech-storage'},
        'Redis':{'Enabled':True,'Host':'intech-redis','Port':6379,'Tls':True,'Password':redis_password},
        'Storage':{'Enabled':True,'RuntimeVerified':True,'Endpoint':'https://intech-storage:9000','AccessKey':storage_access,'SecretKey':storage_secret,'Bucket':'intech-staging-'+instance},
        'DataProtection':{'Path':'/var/intech/keys/core','CertificateFile':'/run/secrets/protection.pfx','CertificatePassword':dp_password},
        'Notifications':{'Transport':'SyntheticFake','WorkerEnabled':True,'KeyRingPath':'/var/intech/keys/notifications','VapidKeyFile':'/run/secrets/push-keys.json'},
        'Reporting':{'Transport':'SyntheticFake','WorkerEnabled':True},'External':{name:{'Enabled':False} for name in ['Smtp','Erp','Ai','Mqtt','WebPush']}}
    if production:
        base['AllowedHosts']=hostname
        base['Deployment'].update({'Synthetic':False,'AccessMode':'ProductionLoopback','PublicOrigin':'https://'+hostname})
        base['Storage']['Bucket']='intech-production-'+instance
        for component in ['Reporting','Notifications']:base[component].update({'Transport':'Disabled','WorkerEnabled':False})
    for filename,user,password in [('config.json','intech_app',app_password),('migration-config.json','intech_migration',migration_password)]:
        config=copy.deepcopy(base);config['ConnectionStrings']={'Postgres':f'Host=intech-postgres;Port=5432;Database={database};Username={user};Password={password};SSL Mode=VerifyFull;Root Certificate=/run/secrets/project-ca.crt;GSS Encryption Mode=Disable;Maximum Pool Size=20;Timeout=10;Command Timeout=30'}
        write(private/filename,json.dumps(config,indent=2),0o440,1654)
    usernames=['director-demo','admin-demo','manager-isv-demo','manager-insti-demo',*[f'sale-isv-{n:02}' for n in range(1,5)],*[f'sale-insti-{n:02}' for n in range(1,3)],'viewer-isv-demo','viewer-insti-demo']
    if not production:
        write(private/'seed.json',json.dumps([{'username':name,'password':secrets.token_urlsafe(32),'changedPassword':secrets.token_urlsafe(32)} for name in usernames],indent=2),0o440,1654)
    sql=f"CREATE ROLE intech_migration LOGIN PASSWORD '{migration_password}';\nCREATE ROLE intech_app LOGIN PASSWORD '{app_password}';\nCREATE ROLE intech_backup LOGIN PASSWORD '{backup_password}';\nGRANT CONNECT,CREATE,TEMP ON DATABASE {database} TO intech_migration;\nGRANT CONNECT ON DATABASE {database} TO intech_app,intech_backup;\nCOMMENT ON DATABASE {database} IS 'intech-deployment:{instance}';\n"
    if production:sql+=f'REVOKE ALL ON DATABASE {database} FROM PUBLIC;\nREVOKE ALL ON SCHEMA public FROM PUBLIC;\n'
    for schema in STAGING_SCHEMAS:
        if schema!='public':sql+=f'CREATE SCHEMA {schema} AUTHORIZATION intech_migration;\n'
        sql+=f'GRANT USAGE ON SCHEMA {schema} TO intech_app,intech_backup;\nGRANT USAGE,CREATE ON SCHEMA {schema} TO intech_migration;\nALTER DEFAULT PRIVILEGES FOR ROLE intech_migration IN SCHEMA {schema} GRANT SELECT,INSERT,UPDATE,DELETE ON TABLES TO intech_app;\nALTER DEFAULT PRIVILEGES FOR ROLE intech_migration IN SCHEMA {schema} GRANT SELECT ON TABLES TO intech_backup;\nALTER DEFAULT PRIVILEGES FOR ROLE intech_migration IN SCHEMA {schema} GRANT USAGE,SELECT ON SEQUENCES TO intech_app;\n'
    write(private/'postgres-init.sql',sql,0o440,70)
    write(private/'migration.pgpass',f'intech-postgres:5432:{database}:intech_migration:{migration_password}\n',0o440,70)
    write(private/'backup.pgpass',f'intech-postgres:5432:{database}:intech_backup:{backup_password}\n',0o440,70)
    redis=f'bind 0.0.0.0\nport 0\ntls-port 6379\ntls-cert-file /run/secrets/redis-cert\ntls-key-file /run/secrets/redis-key\ntls-ca-cert-file /run/secrets/ca\ntls-auth-clients no\nuser default on #{hashlib.sha256(redis_password.encode()).hexdigest()} ~* +@all\nappendonly yes\nmaxmemory 128mb\nmaxmemory-policy noeviction\n'
    write(private/'redis.conf',redis,0o440,999)
    proxy=(assets.parent/'release'/'proxy.https.conf.template').read_text().replace('${PUBLIC_HOST}',hostname).replace('worker_processes auto;','worker_processes 1;')
    if not production:proxy=proxy.replace('https://localhost$request_uri','https://localhost:18081$request_uri')
    write(private/'gateway.conf',proxy,0o440,101)
    shutil.copyfile(assets/'compose.yaml',root/'compose.yml')
    if production:shutil.copyfile(assets/'production.overlay.yaml',root/'production.overlay.yaml')
    project='intech-'+profile+('-local-'+instance if local else '')
    dynamic=str(ipaddress.ip_network(str(edge.network_address+128)+'/25'))
    state={'instance':instance,'project':project,'environment':environment,'synthetic':not production,'localRehearsal':local,'machineIdSha256':machine_hash(),'dockerEngineId':command(['docker','info','--format','{{.ID}}']).decode().strip(),'edgeSubnet':str(edge),'edgeDynamicRange':dynamic,'dataSubnet':str(data),'ingressSubnet':str(ingress),'trustedProxy':str(edge.network_address+3),'resourceBudget':{'cpu':4,'memoryGiB':8,'storageGiB':40},'assets':str(assets)}
    if production and not local:state['resourceBudget']=approved_budget(root.parent)
    write(root/'ownership.json',json.dumps(state,indent=2))
    # Image refs are supplied later from a reviewed release manifest; no floating defaults.
    write(root/'release.env',f'PROJECT={project}\nINSTANCE={instance}\nSECRET_DIR={private.as_posix()}\nASSET_DIR={assets.as_posix()}\nEDGE_SUBNET={edge}\nEDGE_DYNAMIC_RANGE={dynamic}\nDATA_SUBNET={data}\nINGRESS_SUBNET={ingress}\nTRUSTED_PROXY_IP={edge.network_address+3}\n')
    if production:
        with (root/'release.env').open('a') as stream:stream.write(f'PUBLIC_HOST={hostname}\n')
    if os.name!='nt':
        for path in private.iterdir():
            if path.name in ['config.json','migration-config.json','seed.json','push-keys.json','protection.pfx']:uid=1654
            elif path.name in ['gateway.crt','gateway.key','gateway.conf']:uid=101
            elif path.name in ['postgres.crt','postgres.key','postgres-init.sql','migration.pgpass','backup.pgpass','postgres-owner-password']:uid=70
            elif path.name.startswith('redis'):uid=999
            elif path.name.startswith('storage'):uid=10001
            else:uid=None
            os.chmod(path,0o600 if path.name.endswith('.pgpass') else 0o440 if uid else 0o600)
            if path.name=='ca.crt':os.chmod(path,0o444)
            if uid is not None and os.geteuid()==0:os.chown(path,uid,int(os.environ.get('SUDO_GID','0')))
        if os.geteuid()==0:
            operator_uid=int(os.environ.get('SUDO_UID','0'));operator_gid=int(os.environ.get('SUDO_GID','0'))
            for path in [root,private,root/'ownership.json',root/'release.env',root/'compose.yml']:
                os.chown(path,operator_uid,operator_gid)
            for path in private.iterdir():
                if path.stat().st_uid==0:os.chown(path,operator_uid,operator_gid)
    return state

if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('--directory',required=True);parser.add_argument('--instance',required=True);parser.add_argument('--edge-subnet',required=True);parser.add_argument('--data-subnet',required=True);parser.add_argument('--ingress-subnet',required=True);parser.add_argument('--local',action='store_true');args=parser.parse_args()
    try:configure(args.directory,args.instance,args.edge_subnet,args.data_subnet,args.ingress_subnet,args.local);print('PASS: separate private Staging configuration generated; no existing credential or data overwritten.')
    except Exception:print('REFUSED: Staging configuration failed; private details suppressed.',file=sys.stderr);sys.exit(2)
