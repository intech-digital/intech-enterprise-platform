#!/usr/bin/env python3
"""Manual environment-scoped operations."""
import argparse, contextlib, hashlib, http.client, ipaddress, json, os, pathlib, re, shutil, socket, ssl, subprocess, sys, time, urllib.error, urllib.request
from configure import PRODUCTION_HOST, Refused, machine_hash, require
from networking import occupied,validate_proxy_reservation

ROOT=pathlib.Path('/opt/intech-enterprise-platform')
PRESERVATION_FIELDS=('name','project','state','health','restartCount','startedAt','image','networks','mounts','ports','limits')
SUPPLEMENT_NAME='preservation-rc.6.json'
INSPECT='{"id":{{json .Id}},"name":{{json .Name}},"project":{{json (index .Config.Labels "com.docker.compose.project")}},"instance":{{json (index .Config.Labels "com.intech.instance")}},"service":{{json (index .Config.Labels "com.docker.compose.service")}},"state":{{json .State.Status}},"health":{{with index .State "Health"}}{{json .Status}}{{else}}null{{end}},"restartCount":{{.RestartCount}},"startedAt":{{json .State.StartedAt}},"image":{{json .Image}},"networks":{{json .NetworkSettings.Networks}},"mounts":{{json .Mounts}},"ports":{{json .HostConfig.PortBindings}},"limits":{"nanoCpus":{{.HostConfig.NanoCpus}},"memory":{{.HostConfig.Memory}},"pids":{{json .HostConfig.PidsLimit}}},"security":{"privileged":{{.HostConfig.Privileged}},"pidMode":{{json .HostConfig.PidMode}},"networkMode":{{json .HostConfig.NetworkMode}},"capDrop":{{json .HostConfig.CapDrop}},"securityOpt":{{json .HostConfig.SecurityOpt}}}}'

def execute(args,env=None,input=None,timeout=180):
    r=subprocess.run(args,input=input,capture_output=True,env=env,timeout=timeout)
    if r.returncode:raise Refused()
    return r.stdout
def parse_env(file):
    result={}
    for line in file.read_text().splitlines():
        if not line or line.startswith('#'):continue
        key,value=line.split('=',1);require(re.fullmatch('[A-Z_][A-Z_0-9]*',key) and '\x00' not in value and key not in result);result[key]=value
    return result
def inspect(ids):
    if not ids:return []
    require(all(re.fullmatch('[a-f0-9]{64}',value) for value in ids))
    return [json.loads(line) for line in execute(['docker','inspect','--format',INSPECT,*ids]).decode().splitlines()]

def preservation_value(field,value):
    # Docker's Mounts array has no stable ordering. Compare every mount attribute
    # while retaining multiplicity; never discard source, destination or RW mode.
    if field=='mounts' and isinstance(value,list):return sorted(json.dumps(item,sort_keys=True) for item in value)
    return value
def cpu_sample():
    def sample():
        values=list(map(int,pathlib.Path('/proc/stat').read_text().splitlines()[0].split()[1:]));return sum(values[:8]),values[3]+values[4],values[4]
    a=sample();time.sleep(1);b=sample();total=max(1,b[0]-a[0]);return {'busyPercent':100*(1-(b[1]-a[1])/total),'ioWaitPercent':100*(b[2]-a[2])/total}

class Project:
    def __init__(self,directory,local=False,production=False):
        self.directory=pathlib.Path(directory).absolute();require(self.directory==self.directory.resolve() and not self.directory.is_symlink())
        self.state=json.loads((self.directory/'ownership.json').read_text());self.local=local
        self.instance=self.state['instance'];self.name=self.state['project'];require(re.fullmatch('[a-f0-9]{32}',self.instance))
        self.production=production
        profile='production' if production else 'staging'
        self.port='18080' if production else '18081'
        self.database='intech_'+profile+'_'+self.instance
        if local:require(self.state.get('localRehearsal') is True and self.name=='intech-'+profile+'-local-'+self.instance and self.directory.is_relative_to(pathlib.Path.cwd().resolve()/'.local'/'phase10') and self.directory.name==profile+'-'+self.instance)
        elif production:
            from production_approval import approved_budget
            require(self.directory==ROOT/'production'/'runtime' and self.name=='intech-production' and not self.state['localRehearsal'] and os.geteuid()==0)
            require(self.state['resourceBudget']==approved_budget(self.directory.parent))
        else:
            require(self.directory==ROOT/'staging' and self.name=='intech-staging' and self.state.get('localRehearsal') is False and os.geteuid()==0)
            approval=json.loads((ROOT/'approval.json').read_text());require(approval.get('stagingApproved') is True and approval.get('resourceBudgetApproved') is True and approval['machineIdSha256']==machine_hash())
        require(self.state['environment']==profile.title() and self.state['synthetic'] is (not production) and self.state['machineIdSha256']==machine_hash())
        self.variables=parse_env(self.directory/'release.env');require(self.variables['PROJECT']==self.name and self.variables['INSTANCE']==self.instance)
        self.env={**os.environ,**self.variables}
        if not local and not production:self.env['DOCKER_CONFIG']=str(self.directory/'registry')
        require(execute(['docker','info','--format','{{.ID}}'],self.env).decode().strip()==self.state['dockerEngineId'])
        self.compose_args=['docker','compose','--env-file',str(self.directory/'release.env'),'-p',self.name,'-f',str(self.directory/'compose.yml')]
        if production:
            overlay=self.directory/'production.overlay.yaml'
            require(not overlay.is_symlink() and overlay.read_bytes()==pathlib.Path(__file__).with_name(overlay.name).read_bytes())
            require(self.variables.get('PUBLIC_HOST')==PRODUCTION_HOST)
            self.compose_args+=['-f',str(overlay)]
            self.access={'mode':'ProductionLoopback','origin':'https://'+PRODUCTION_HOST,'allowedHosts':PRODUCTION_HOST,'bindings':['127.0.0.1']}
        else:
            from access import read_access
            self.access=read_access(self.directory,self.state)
        if self.access['mode']=='LanTls':
            overlay=self.directory/'lan.overlay.yaml';require(not overlay.is_symlink() and overlay.read_bytes()==(pathlib.Path(__file__).parent/'lan.overlay.yaml').read_bytes())
            self.env['LAN_BIND_IP']=self.access['address'];self.compose_args+=['-f',str(overlay)]
        self.private=self.directory/'secrets'
        require(pathlib.Path(self.variables['SECRET_DIR']).resolve()==self.private.resolve())
        self.record('target',{'verified':True})
    def record(self,name,value):
        reports=self.directory/'evidence';reports.mkdir(mode=0o700,exist_ok=True)
        target=reports/(name+'.json');data={'at':time.time(),'instance':self.instance,**value};temporary=target.with_suffix('.tmp')
        fd=os.open(temporary,os.O_WRONLY|os.O_CREAT|os.O_TRUNC,0o600)
        with os.fdopen(fd,'w') as stream:json.dump(data,stream,indent=2)
        os.replace(temporary,target)
    def compose(self,*args,timeout=240):return execute([*self.compose_args,*args],self.env,timeout=timeout)
    def containers(self):
        ids=execute(['docker','ps','-aq','--no-trunc','--filter','label=com.docker.compose.project='+self.name],self.env).decode().splitlines()
        result=inspect(ids)
        require(all(x['project']==self.name and x['instance']==self.instance for x in result));return result
    def preserved(self):
        if self.local:return {'scope':'Local-owned rehearsal; no server baseline assertion'}
        file=self.directory/'preservation-baseline.json' if getattr(self,'production',False) else ROOT/'existing-systems-baseline.json'
        original=file.read_bytes()
        baseline=json.loads(original)['containers']['output']
        evidence='existing-systems'
        digest=os.environ.get('INTECH_STAGING_PRESERVATION_SHA256')
        if digest and not getattr(self,'production',False):
            require(self.directory==ROOT/'staging' and re.fullmatch('[a-f0-9]{64}',digest))
            supplement=self.directory/'evidence'/SUPPLEMENT_NAME
            require(supplement.is_file() and supplement.resolve()==supplement and supplement.stat().st_uid==0 and supplement.stat().st_mode&0o077==0)
            payload=supplement.read_bytes()
            require(hashlib.sha256(payload).hexdigest()==digest)
            approved=json.loads(payload)
            require(approved['version']=='v0.1.0-rc.6' and approved['instance']==self.instance and approved['originalSha256']==hashlib.sha256(original).hexdigest())
            replacement=approved['containers']['output']
            require({c['id'] for c in baseline}.issubset({c['id'] for c in replacement}))
            baseline=replacement
            evidence='existing-systems-rc.6'
        old={c['id']:c for c in baseline}
        require(len(old)==len(baseline))
        current={c['id']:c for c in inspect(list(old))};changed=[]
        for identity,before in old.items():
            for field in PRESERVATION_FIELDS:
                if identity not in current or preservation_value(field,before[field])!=preservation_value(field,current[identity].get(field)):changed.append({'containerId':identity,'field':field})
        report={'compared':len(old),'changed':changed,'matched':not changed,'functionalSmokeOfOtherApplications':'NOT RUN; only defined container health and resource observations'};self.record(evidence,report);require(not changed);return report
    def validate(self):
        spec=json.loads(self.compose('--profile','maintenance','config','--format','json'));services=spec['services'];require(set(services)=={'intech-api','intech-web','intech-worker','intech-nginx','intech-postgres','intech-redis','intech-storage','maintenance'})
        cpu=0;memory=0
        for name,s in services.items():
            require(s.get('privileged',False) is False and s.get('pid')!='host' and s.get('network_mode')!='host')
            require(float(s.get('cpus',0))>0 and int(s.get('pids_limit',0))>0 and int(s.get('mem_limit',0))>0)
            require('no-new-privileges:true' in s.get('security_opt',[]) and 'ALL' in s.get('cap_drop',[]))
            cpu+=float(s['cpus']);memory+=int(s['mem_limit'])
            ports=s.get('ports',[])
            require(bool(ports)==(name=='intech-nginx'))
            require(not ports or len(ports)==len(self.access['bindings']) and sorted(item['host_ip'] for item in ports)==sorted(self.access['bindings']) and all(str(item['published'])==self.port and item['target']==8443 for item in ports))
            for volume in s.get('volumes',[]):require(volume.get('source') not in ['/','/opt','/var/www','/var/run/docker.sock'] and '/docker.sock' not in volume.get('target',''))
        budget=self.state['resourceBudget'];require(cpu<=budget['cpu']+0.0001 and memory<=budget['memoryGiB']*1024**3)
        edge=spec['networks']['edge'];data=spec['networks']['data'];require(edge['internal'] is True and data['internal'] is True)
        dynamic=ipaddress.ip_network(edge['ipam']['config'][0]['ip_range']);proxy=ipaddress.ip_address(self.variables['TRUSTED_PROXY_IP']);validate_proxy_reservation(self.variables['EDGE_SUBNET'],str(dynamic),str(proxy))
        for name,s in services.items():require('ingress' not in s.get('networks',{}) or name=='intech-nginx')
        config=json.loads((self.private/'config.json').read_text());require(config['Deployment']['Instance']==self.instance and config['Deployment']['PublicOrigin']==self.access['origin'] and config['Deployment']['TrustedProxy']==str(proxy) and config['AllowedHosts']==self.access['allowedHosts'] and config['Deployment']['AccessMode']==self.access['mode'])
        if self.access['mode']=='LanTls':require(config['Deployment'].get('LanAccessApproved') is True and config['Deployment'].get('LanAddress')==self.access['address'] and config['Deployment'].get('Synthetic') is True)
        if self.production:
            require(config['Deployment'].get('Synthetic') is False and config['Deployment']['Database']==self.database)
            require(all(services[name]['environment']['DOTNET_ENVIRONMENT']=='Production' for name in ['intech-api','intech-worker','maintenance']))
            require(not (self.private/'seed.json').exists())
            require(all(config[name]['Transport']=='Disabled' and config[name]['WorkerEnabled'] is False for name in ('Reporting','Notifications')))
        if not self.local:
            manifest=json.loads((self.directory/'release-manifest.json').read_text());require(re.fullmatch('[a-f0-9]{40}',manifest['gitCommit']) and manifest['version']!='v0.1.0-rc.1')
            refs={i['name']:i['immutable'] for i in manifest['images']};require(set(refs)=={'intech-api','intech-web','intech-worker','intech-maintenance'})
            for name,key in [('intech-api','API_IMAGE'),('intech-web','WEB_IMAGE'),('intech-worker','WORKER_IMAGE'),('intech-maintenance','MAINTENANCE_IMAGE')]:require(self.variables[key]==refs[name] and re.fullmatch('ghcr.io/intech-digital/'+name+'@sha256:[a-f0-9]{64}',refs[name]))
            dependencies=json.loads((self.directory/'dependency-images.json').read_text())
            for name in ['POSTGRES_IMAGE','REDIS_IMAGE','STORAGE_IMAGE']:require(self.variables[name]==dependencies[name] and re.fullmatch('sha256:[a-f0-9]{64}',dependencies[name]))
        self.record('configuration',{'status':'PASS','cpuCapIncludingMaintenance':cpu,'memoryCapIncludingMaintenance':memory,'gatewayLoopbackOnly':self.access['bindings']==['127.0.0.1'],'accessMode':self.access['mode'],'proxyOutsideDynamicRange':True,'dataAndApplicationInternal':True});return spec
    def network_check(self):
        names=[];devices=[]
        for suffix in ['edge','data','ingress']:
            name=self.name+'_'+suffix
            r=subprocess.run(['docker','network','inspect',name,'--format','{"id":{{json .Id}},"project":{{json (index .Labels "com.docker.compose.project")}}}'],capture_output=True,text=True)
            if r.returncode==0:
                info=json.loads(r.stdout);require(info['project']==self.name);names.append(name);devices.append('br-'+info['id'][:12])
        existing=occupied(names,devices)
        for key in ['EDGE_SUBNET','DATA_SUBNET','INGRESS_SUBNET']:
            target=ipaddress.ip_network(self.variables[key]);require(all(target.version!=n.version or not target.overlaps(n) for n in existing))
    def resource_check(self):
        usage=shutil.disk_usage(self.directory);report={'diskFree':usage.free,'diskUsedPercent':100*usage.used/usage.total,'hardStorageQuotaEnforced':False,'storageManagementBudgetGiB':self.state['resourceBudget']['storageGiB']}
        # Ephemeral Local/CI runners share their filesystem with preinstalled tools.
        # Their isolated synthetic rehearsal still requires absolute backup headroom;
        # the shared Staging server additionally enforces the utilization threshold.
        report['diskUtilizationGuardEnforced']=not self.local
        disk_allowed=usage.free>=6*1024**3 and (self.local or report['diskUsedPercent']<80)
        self.record('resources',report)
        if not disk_allowed:
            print(json.dumps({'status':'REFUSED','operation':'resources','diskFreeGiB':round(usage.free/1024**3,2),'diskUsedPercent':round(report['diskUsedPercent'],2),'minimumFreeGiB':6,'utilizationGuardEnforced':not self.local}),file=sys.stderr)
        require(disk_allowed)
        if not self.local:
            available=int(re.search(r'^MemAvailable:\s+(\d+)',pathlib.Path('/proc/meminfo').read_text(),re.M)[1])*1024;report['hostMemoryAvailable']=available;require(available>=12*1024**3)
            fs=os.statvfs(self.directory);require(fs.f_favail/max(1,fs.f_files)>=0.1);report['cpu']=cpu_sample();require(report['cpu']['busyPercent']<80 and report['cpu']['ioWaitPercent']<30)
            paths=[str(self.directory.parent)]
            if getattr(self,'production',False):paths.append(str(ROOT/'backups'/'production'))
            volumes=execute(['docker','volume','ls','-q','--filter','label=com.intech.instance='+self.instance],self.env).decode().splitlines()
            for volume in volumes:
                metadata=json.loads(execute(['docker','volume','inspect',volume,'--format','{{json .}}'],self.env).decode());require(metadata['Labels'].get('com.intech.instance')==self.instance and metadata['Mountpoint'].startswith('/var/lib/docker/volumes/'))
                paths.append(metadata['Mountpoint'])
            bytes_used=sum(int(execute(['du','-sx','--block-size=1',path]).decode().split()[0]) for path in paths)
            report['projectDirectoryAndOwnedVolumeBytes']=bytes_used
            image_ids=set();image_bytes=0
            for key in ['API_IMAGE','WEB_IMAGE','WORKER_IMAGE','MAINTENANCE_IMAGE','POSTGRES_IMAGE','REDIS_IMAGE','STORAGE_IMAGE']:
                r=subprocess.run(['docker','image','inspect',self.variables[key],'--format','{"id":{{json .Id}},"size":{{.Size}}}'],capture_output=True,text=True)
                if r.returncode==0:
                    image=json.loads(r.stdout)
                    if image['id'] not in image_ids:image_ids.add(image['id']);image_bytes+=image['size']
            report['conservativeImageBytes']=image_bytes;require(bytes_used+image_bytes<self.state['resourceBudget']['storageGiB']*1024**3)
            report['imageLayerAccounting']='Sum unique owned image sizes conservatively double-counts shared layers; not an independent filesystem quota'
        self.record('resources',report);return report
    def health(self):
        if self.production:
            context=ssl.create_default_context(cafile=str(self.private/'ca.crt'))
            for attempt in range(20):
                try:
                    with socket.create_connection(('127.0.0.1',int(self.port)),timeout=5) as tcp:
                        with context.wrap_socket(tcp,server_hostname=PRODUCTION_HOST) as tls:
                            tls.sendall(f'GET /health/ready HTTP/1.1\r\nHost: {PRODUCTION_HOST}\r\nConnection: close\r\n\r\n'.encode('ascii'))
                            with http.client.HTTPResponse(tls) as response:
                                response.begin()
                                require(response.status==200 and json.loads(response.read(4096))['status']=='Healthy')
                    return
                except (Refused,OSError,http.client.HTTPException,ValueError):
                    if attempt==19:raise
                    time.sleep(2)
        context=ssl.create_default_context(cafile=str(self.private/'ca.crt'))
        for attempt in range(30):
            try:
                with urllib.request.urlopen('https://localhost:18081/health/ready',context=context,timeout=5) as r:
                    require(r.status==200 and json.load(r)['status']=='Healthy');return
            except Exception as error:
                if attempt==29:
                    report={'errorClass':type(error).__name__,'tlsVerificationCode':getattr(getattr(error,'reason',None),'verify_code',None),'httpStatus':getattr(error,'code',None)}
                    self.record('readiness-last-failure',report);print(json.dumps({'status':'REFUSED','operation':'readiness',**report}),file=sys.stderr);raise Refused()
                time.sleep(2)
    def runtime(self):
        containers=self.containers();running=[c for c in containers if c['service']!='maintenance'];require(len(running)==7)
        for c in running:
            require(c['state']=='running' and c['health']=='healthy' and c['limits']['nanoCpus']>0 and c['limits']['memory']>0 and c['limits']['pids']>0)
            bindings=c['ports'] or {};expected=[{'HostIp':address,'HostPort':self.port} for address in self.access['bindings']]
            require(bool(bindings)==(c['service']=='intech-nginx'))
            require(not bindings or set(bindings)=={'8443/tcp'} and sorted(bindings['8443/tcp'],key=lambda x:x['HostIp'])==sorted(expected,key=lambda x:x['HostIp']))
            require(all(name in [self.name+'_edge',self.name+'_data',self.name+'_ingress'] for name in c['networks']))
            require(not c['security']['privileged'] and c['security']['pidMode']!='host' and c['security']['networkMode']!='host')
            if not self.local:
                key={'intech-api':'API_IMAGE','intech-worker':'WORKER_IMAGE','intech-web':'WEB_IMAGE','intech-nginx':'WEB_IMAGE','intech-postgres':'POSTGRES_IMAGE','intech-redis':'REDIS_IMAGE','intech-storage':'STORAGE_IMAGE'}[c['service']]
                expected=execute(['docker','image','inspect',self.variables[key],'--format','{{.Id}}'],self.env).decode().strip();require(c['image']==expected)
        self.record('runtime',{'status':'PASS','containers':running});return running
    def maintenance(self,command):
        require(command in ['migrate','seed','status','storage-smoke','storage-fingerprint'] and not (self.production and command=='seed'));output=self.compose('run','--rm','--no-deps','maintenance',command)
        lines=[line for line in output.decode().splitlines() if line.startswith('{')];require(lines);report=json.loads(lines[-1]);require(report['status']=='PASS');self.record('maintenance-'+command,report);return report
    def revoke_history_writes(self):
        sql='REVOKE INSERT,UPDATE,DELETE ON public."__EFMigrationsHistory",sales."__SalesMigrationsHistory",notifications."__NotificationMigrationsHistory" FROM intech_app;'
        self.pg_owner(sql)
    def pg_owner(self,sql):return execute([*self.compose_args,'exec','-T','intech-postgres','psql','-XAt','-v','ON_ERROR_STOP=1','-U','intech_owner','-d',self.database],self.env,input=sql.encode())
    def migration_gate(self):
        count=int(self.pg_owner("SELECT count(*) FROM information_schema.tables WHERE table_schema NOT IN ('pg_catalog','information_schema');").decode().strip())
        if count==0 or self.local:return
        manifest=json.loads((self.directory/'release-manifest.json').read_text())
        actual={}
        for module,table in [('core','public."__EFMigrationsHistory"'),('sales','sales."__SalesMigrationsHistory"'),('notifications','notifications."__NotificationMigrationsHistory"')]:
            actual[module]=self.pg_owner('SELECT "MigrationId" FROM '+table+' ORDER BY "MigrationId";').decode().splitlines()
        if actual==manifest['migrations']:return
        backup=json.loads((self.directory/'evidence'/'backup-latest.json').read_text())
        require(backup['status']=='PASS' and backup['instance']==self.instance and time.time()-backup['at']<3600)
    def restart(self,service):
        require(service in ['intech-api','intech-worker','intech-storage']);self.containers();self.compose('restart','--timeout','30',service);self.health()

@contextlib.contextmanager
def exclusive(project):
    file=project.directory/'operation.lock'
    with open(file,'a+b') as stream:
        if os.name=='nt':
            import msvcrt
            stream.seek(0);stream.write(b'0');stream.flush();stream.seek(0);msvcrt.locking(stream.fileno(),msvcrt.LK_NBLCK,1)
        else:
            import fcntl
            fcntl.flock(stream,fcntl.LOCK_EX|fcntl.LOCK_NB)
        yield

def main():
    parser=argparse.ArgumentParser();parser.add_argument('operation',choices=['preflight','config','resource-check','pull','dependencies','migrate','seed','storage-smoke','storage-fingerprint','start','stop','status','health','restart']);parser.add_argument('--directory',default=str(ROOT/'staging'));parser.add_argument('--local',action='store_true');parser.add_argument('--service');args=parser.parse_args()
    stage='target'
    try:
        project=Project(args.directory,args.local)
        with exclusive(project):
            stage='configuration';project.validate();stage='preservation';project.preserved()
            if args.operation in ['preflight','resource-check','pull','dependencies','migrate','seed','storage-smoke','start','restart']:
                stage='resources';project.resource_check();stage='network';project.network_check()
            stage=args.operation
            if args.operation=='pull':project.compose('pull','intech-api','intech-worker','intech-web','intech-nginx','maintenance')
            elif args.operation=='dependencies':project.compose('up','-d','--wait','--wait-timeout','180','intech-postgres','intech-redis','intech-storage')
            elif args.operation in ['migrate','seed','storage-smoke','storage-fingerprint']:
                if args.operation=='migrate' and not args.local:
                    project.migration_gate()
                project.maintenance(args.operation)
                if args.operation=='migrate':project.revoke_history_writes()
            elif args.operation=='start':project.compose('up','-d','--wait','--wait-timeout','180');project.health();project.runtime()
            elif args.operation=='stop':project.containers();project.compose('stop','--timeout','30')
            elif args.operation=='restart':project.restart(args.service);project.runtime()
            elif args.operation in ['health','status']:project.health();project.runtime()
            project.preserved()
        print(json.dumps({'status':'PASS','operation':args.operation}))
    except Exception:
        print('REFUSED: project operation at '+stage+'; private details suppressed.',file=sys.stderr);return 2
    return 0
if __name__=='__main__':sys.exit(main())
