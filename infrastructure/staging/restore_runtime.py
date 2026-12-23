#!/usr/bin/env python3
"""Synthetic Staging API proof on a new restored database; no Worker or public port."""
import json,pathlib,sys,os,secrets,re,traceback
sys.path.insert(0,'/opt/intech-enterprise-platform/scripts/staging')
from manage import Project,exclusive,execute,require
from recovery import fingerprint
from configure import STAGING_SCHEMAS

def cleanup(p,active,aborted=False):
 require(active['instance']==p.instance and re.fullmatch('[a-f0-9]{32}',active['proofInstance']))
 require(active['proofProject']=='intech-staging-recovery-'+active['proofInstance'])
 ids=execute(['docker','ps','-aq','--no-trunc','--filter','label=com.docker.compose.project='+active['proofProject']],p.env).decode().splitlines();require(len(ids)<=1)
 for identity in ids:
  require(re.fullmatch('[a-f0-9]{64}',identity))
  info=json.loads(execute(['docker','inspect',identity,'--format','{"labels":{{json .Config.Labels}},"image":{{json .Image}},"ports":{{json .HostConfig.PortBindings}}}'],p.env).decode())
  require(info['labels'].get('com.intech.restore.source')==p.instance and info['labels'].get('com.intech.instance')==active['proofInstance'] and info['labels'].get('com.docker.compose.project')==active['proofProject'] and not info['ports'])
  expected=execute(['docker','image','inspect',p.variables['API_IMAGE'],'--format','{{.Id}}'],p.env).decode().strip();require(info['image']==expected)
  execute(['docker','stop','--time','30',identity],p.env);execute(['docker','rm',identity],p.env)
 before=active.get('sourceFingerprints');unchanged=fingerprint(p,'intech_staging_'+p.instance)==before if before else None
 p.containers();p.compose('up','-d','--no-deps','--no-recreate','--wait','--wait-timeout','120','intech-api','intech-worker');p.health();p.runtime();p.preserved()
 status='ABORTED' if aborted else 'PASS' if unchanged is True else 'REFUSED'
 p.record('runtime-restore-finished',{'status':status,'originalDatabaseFingerprintsUnchanged':unchanged,'temporaryApiRemoved':True,'restoredDatabaseRetained':active['restoredDatabase'],'originalStackResumed':True})
 active['status']='ABORTED' if aborted else 'FINISHED' if unchanged is True else 'FAILED';p.record('runtime-restore-active',active)
 if not aborted:require(unchanged is True)

def begin():
 p=Project('/opt/intech-enterprise-platform/staging');require(p.access['mode']=='LoopbackTls');p.validate();p.resource_check();p.preserved()
 with exclusive(p):
  restored=json.loads((p.directory/'evidence/restore-latest.json').read_text());require(restored['status']=='PASS' and restored['instance']==p.instance and restored['restoredKeyDecryptsOriginalProof'])
  source=restored['restoreDatabase'];require(re.fullmatch(r'intech_restore_[a-f0-9]{32}',source))
  comment=p.pg_owner("SELECT shobj_description(oid,'pg_database') FROM pg_database WHERE datname='"+source+"';").decode().strip();require(comment=='intech-restore:'+source.removeprefix('intech_restore_'))
  require(len(fingerprint(p,source))==restored['postgresTablesMatched'])
  token=secrets.token_hex(16);db='intech_staging_'+token;project='intech-staging-recovery-'+token;name=project+'-api'
  p.record('runtime-restore-active',{'status':'INTENT','instance':p.instance,'proofInstance':token,'proofProject':project,'sourceFingerprints':None,'restoredDatabase':db})
  p.compose('stop','--timeout','30','intech-api','intech-worker');before=fingerprint(p,'intech_staging_'+p.instance)
  p.record('runtime-restore-active',{'status':'STOPPED','instance':p.instance,'proofInstance':token,'proofProject':project,'sourceFingerprints':before,'restoredDatabase':db})
  p.pg_owner(f"CREATE DATABASE {db} TEMPLATE {source}; COMMENT ON DATABASE {db} IS 'intech-deployment:{token}'; GRANT CONNECT ON DATABASE {db} TO intech_app;")
  sql=''
  for schema in STAGING_SCHEMAS:
   sql+=f'GRANT USAGE ON SCHEMA {schema} TO intech_app; GRANT SELECT,INSERT,UPDATE,DELETE ON ALL TABLES IN SCHEMA {schema} TO intech_app; GRANT USAGE,SELECT ON ALL SEQUENCES IN SCHEMA {schema} TO intech_app;'
  sql+='REVOKE INSERT,UPDATE,DELETE ON public."__EFMigrationsHistory",sales."__SalesMigrationsHistory",notifications."__NotificationMigrationsHistory" FROM intech_app;'
  execute([*p.compose_args,'exec','-T','intech-postgres','psql','-XAt','-v','ON_ERROR_STOP=1','-U','intech_owner','-d',db],p.env,input=sql.encode())
  config=json.loads((p.private/'config.json').read_text());config['Deployment']['Instance']=token;config['Deployment']['Database']=db
  old='Database=intech_staging_'+p.instance+';';require(old in config['ConnectionStrings']['Postgres']);config['ConnectionStrings']['Postgres']=config['ConnectionStrings']['Postgres'].replace(old,'Database='+db+';')
  config['Redis']['Enabled']=False;config['Storage']['Enabled']=False
  for module in ['Notifications','Reporting']:config[module]['WorkerEnabled']=False;config[module]['Transport']='Disabled'
  directory=p.directory/('runtime-restore-'+token);directory.mkdir(mode=0o700);file=directory/'config.json';file.write_text(json.dumps(config));os.chown(file,1654,int(os.environ.get('SUDO_GID','0')));os.chmod(file,0o440)
  keys=next(v['volume'] for v in restored['restoredVolumes'] if v['kind']=='keys');metadata=json.loads(execute(['docker','volume','inspect',keys,'--format','{{json .Labels}}']).decode());require(metadata.get('com.intech.instance')==p.instance)
  args=['docker','create','--name',name,'--network',p.name+'_edge','--network-alias','intech-api','--label','com.docker.compose.project='+project,'--label','com.intech.instance='+token,'--label','com.intech.restore.source='+p.instance,'--read-only','--cap-drop','ALL','--security-opt','no-new-privileges:true','--cpus','1','--memory','1536m','--pids-limit','128','--tmpfs','/tmp:rw,noexec,nosuid,size=64m,mode=1777','--mount','type=bind,source='+str(file)+',target=/run/secrets/config.json,readonly','--mount','type=bind,source='+str(p.private/'ca.crt')+',target=/run/secrets/project-ca.crt,readonly','--mount','type=bind,source='+str(p.private/'protection.pfx')+',target=/run/secrets/protection.pfx,readonly','--mount','type=volume,source='+keys+',target=/var/intech/keys']
  for k,v in {'DOTNET_ENVIRONMENT':'Staging','ASPNETCORE_ENVIRONMENT':'Staging','ASPNETCORE_URLS':'http://+:8080','INTECH_CONFIG_FILE':'/run/secrets/config.json','INTECH_HEALTH_HOST':'localhost','SSL_CERT_FILE':'/run/secrets/project-ca.crt'}.items():args+=['--env',k+'='+v]
  args.append(p.variables['API_IMAGE']);identity=execute(args,p.env).decode().strip();execute(['docker','network','connect',p.name+'_data',identity],p.env)
  p.record('runtime-restore-active',{'status':'PREPARED','containerId':identity,'instance':p.instance,'proofInstance':token,'proofProject':project,'sourceFingerprints':before,'restoredDatabase':db,'originalServicesStopped':['intech-api','intech-worker']})
  execute(['docker','start',identity],p.env);p.health();p.preserved();print(json.dumps({'status':'PASS','operation':'runtime-restore-begin','originalDatabaseUsed':False,'workerEnabled':False,'publicPortAdded':False}))
def end():
 p=Project('/opt/intech-enterprise-platform/staging');p.validate()
 with exclusive(p):
  active=json.loads((p.directory/'evidence/runtime-restore-active.json').read_text());require(active['instance']==p.instance)
  require(active['status']=='PREPARED');cleanup(p,active)
  print(json.dumps({'status':'PASS','operation':'runtime-restore-end','originalDataUnchanged':True,'originalStackResumed':True}))
if __name__=='__main__':
 try:begin() if sys.argv[1]=='begin' else end() if sys.argv[1]=='end' else (_ for _ in ()).throw(ValueError())
 except Exception as error:
  cleanup_status='NOT NEEDED'
  if len(sys.argv)>1 and sys.argv[1]=='begin':
   try:
    p=Project('/opt/intech-enterprise-platform/staging');p.validate()
    with exclusive(p):
     receipt=p.directory/'evidence/runtime-restore-active.json'
     if receipt.is_file():
      active=json.loads(receipt.read_text())
      if active.get('status') in ['INTENT','STOPPED','PREPARED']:cleanup_status='ATTEMPTED';cleanup(p,active,True);cleanup_status='PASS'
   except Exception:cleanup_status='REFUSED; operator inspection required'
  print(json.dumps({'status':'REFUSED','operation':'runtime-restore','errorClass':type(error).__name__,'cleanup':cleanup_status,'frames':[{'file':pathlib.Path(f.filename).name,'line':f.lineno} for f in traceback.extract_tb(error.__traceback__)]}));raise SystemExit(2)
