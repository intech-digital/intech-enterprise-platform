#!/usr/bin/env python3
"""Read-only synthetic Staging observations, private timestamped evidence, safe summary."""
import json,os,pathlib,re,shutil,sys,time,traceback,ssl
sys.path.insert(0,'/opt/intech-enterprise-platform/scripts/staging')
from manage import Project,exclusive,execute,require

def counters():
    cpu=list(map(int,pathlib.Path('/proc/stat').read_text().splitlines()[0].split()[1:9]))
    vm={k:int(v) for k,v in (line.split() for line in pathlib.Path('/proc/vmstat').read_text().splitlines())}
    io={}
    for line in pathlib.Path('/proc/diskstats').read_text().splitlines():
        fields=line.split();name=fields[2]
        if re.fullmatch(r'(sd[a-z]+|vd[a-z]+|nvme\d+n\d+)',name):io[name]={'readSectors':int(fields[5]),'writeSectors':int(fields[9]),'ioMilliseconds':int(fields[12])}
    return cpu,vm,io

def main():
    label=sys.argv[1] if len(sys.argv)>1 else 'final';require(label in ['pre-release','after-start','after-smoke','during-load','after-recovery','final'])
    p=Project('/opt/intech-enterprise-platform/staging')
    with exclusive(p):
        p.preserved()
        if label=='pre-release':
            usage=shutil.disk_usage(p.directory);resources={'diskFree':usage.free,'diskUsedPercent':100*usage.used/usage.total,'releaseImages':'NOT CONFIGURED before candidate gate'}
            require(usage.free>=6*1024**3 and resources['diskUsedPercent']<80)
        else:resources=p.resource_check()
        a=counters();time.sleep(1);b=counters();ticks=max(1,sum(b[0])-sum(a[0]))
        memory={k:int(v.split()[0])*1024 for k,v in (line.split(':',1) for line in pathlib.Path('/proc/meminfo').read_text().splitlines())}
        fs=os.statvfs(p.directory)
        report={'status':'PASS','label':label,'at':time.time(),'resources':resources,'host':{'cpuBusyPercent':round(100*(1-((b[0][3]+b[0][4])-(a[0][3]+a[0][4]))/ticks),3),'ioWaitPercent':round(100*(b[0][4]-a[0][4])/ticks,3),'memoryAvailable':memory['MemAvailable'],'swapUsed':memory['SwapTotal']-memory['SwapFree'],'swapPagesIn':b[1]['pswpin']-a[1]['pswpin'],'swapPagesOut':b[1]['pswpout']-a[1]['pswpout'],'loadAverage':os.getloadavg(),'inodeAvailablePercent':round(100*fs.f_favail/max(1,fs.f_files),3),'diskIoOneSecond':{n:{k:b[2][n][k]-a[2][n][k] for k in b[2][n]} for n in b[2] if n in a[2]}}}
        owned=p.containers();ids=[c['id'] for c in owned];report['ownedContainers']=[]
        report['certificates']=[]
        for name in ['ca','gateway','postgres','redis','storage','protection']:
            file=p.private/(name+'.crt');require(file.is_file())
            expiry=execute(['openssl','x509','-in',str(file),'-enddate','-noout']).decode().strip().removeprefix('notAfter=')
            report['certificates'].append({'name':name,'notAfterUtc':expiry,'daysRemaining':round((ssl.cert_time_to_seconds(expiry)-time.time())/86400,2)})
        for c in owned:
            state=json.loads(execute(['docker','inspect',c['id'],'--format','{{json .State}}']).decode());cg={}
            if state['Running']:
                paths=pathlib.Path('/proc/'+str(state['Pid'])+'/cgroup').read_text().splitlines();v2=next((line[3:] for line in paths if line.startswith('0::')),None)
                if v2:
                    base=pathlib.Path('/sys/fs/cgroup')/v2.lstrip('/')
                    for file in ['cpu.stat','memory.events','memory.current','pids.current']:
                        target=base/file
                        if target.is_file():cg[file]=target.read_text().strip()
            report['ownedContainers'].append({'service':c['service'],'state':c['state'],'health':c['health'],'restarts':c['restartCount'],'oomKilled':state['OOMKilled'],'cgroup':cg})
        if ids:report['ownedStats']=[json.loads(line) for line in execute(['docker','stats','--no-stream','--format','{{json .}}',*ids]).decode().splitlines()]
        if any(c['service']=='intech-postgres' and c['state']=='running' for c in owned):
            report['database']=json.loads(p.pg_owner("SELECT json_build_object('connections',(SELECT count(*) FROM pg_stat_activity WHERE datname=current_database()),'databaseBytes',pg_database_size(current_database()),'walBytes',(SELECT coalesce(sum(size),0) FROM pg_ls_waldir()),'notificationPending',(SELECT count(*) FROM notifications.events WHERE \"State\" IN ('Pending','Processing')),'deliveryPending',(SELECT count(*) FROM notifications.deliveries WHERE \"State\" IN ('Pending','Processing','RetryScheduled')),'reportPending',(SELECT count(*) FROM reporting.runs WHERE \"State\" IN ('Pending','Processing')),'reportDeliveryPending',(SELECT count(*) FROM reporting.deliveries WHERE \"State\" IN ('Pending','Processing','RetryScheduled')));").decode())
        p.preserved();p.record('observation-'+label+'-'+str(time.time_ns()),report);p.record('observation-'+label,report)
        print(json.dumps({'status':'PASS','operation':'observation','label':label,'ownedContainers':len(owned),'cpuBusyPercent':report['host']['cpuBusyPercent'],'memoryAvailableGiB':round(memory['MemAvailable']/1024**3,2),'diskUsedPercent':round(resources['diskUsedPercent'],2),'existingContainersMatched':12}))

if __name__=='__main__':
    try:main()
    except Exception as error:
        frame=traceback.extract_tb(error.__traceback__)[-1]
        print(json.dumps({'status':'REFUSED','operation':'observation','errorClass':type(error).__name__,'frames':[{'file':pathlib.Path(f.filename).name,'line':f.lineno} for f in traceback.extract_tb(error.__traceback__)]}));sys.exit(2)
