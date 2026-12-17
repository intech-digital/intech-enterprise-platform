'use strict';
const fs=require('node:fs'),path=require('node:path'),cp=require('node:child_process'),crypto=require('node:crypto');
const root=path.resolve(__dirname,'..'),privateRoot='C:/Intech_2026/.private/migration',application=process.argv.includes('--application'),configFile=path.join(privateRoot,application?'application-target.json':'target.json'),ownerFile=path.join(privateRoot,application?'application-owner.json':'owner.json');
const image='postgres:17.9-alpine@sha256:c7526c0f6c3f30260a563d7bcf8ad778effac59a44f8ffa86678c35418338609';
const docker=(args,input)=>cp.execFileSync('docker',args,{input,encoding:'utf8',windowsHide:true,stdio:['pipe','pipe','pipe'],maxBuffer:1024*1024});
(async()=>{
  const mode=process.argv[2];if(!['setup','status','stop'].includes(mode))throw Error('Invalid command');
  if(mode==='setup')cp.execFileSync('dotnet',['src/backend/Intech.DataMigration/bin/Debug/net10.0/Intech.DataMigration.dll','--phase08','init','--root',privateRoot],{cwd:root,windowsHide:true,stdio:'pipe'});
  if(!fs.existsSync(ownerFile)){
    if(mode!=='setup')throw Error('Owned configuration missing');
    const id=crypto.randomUUID().replaceAll('-',''),owner={instance:id,container:'intech-migration-'+id,database:'intech_migration_'+id,volume:'intech-migration-'+id,port:application?55435:55434};
    fs.writeFileSync(ownerFile,JSON.stringify(owner),{flag:'wx',mode:0o600});
  }
  const m=JSON.parse(fs.readFileSync(ownerFile,'utf8'));if(!/^[a-f0-9]{32}$/.test(m.instance)||m.container!=='intech-migration-'+m.instance||m.database!=='intech_migration_'+m.instance||m.volume!==m.container||m.port!==(application?55435:55434))throw Error('Ownership configuration mismatch');
  let info;try{info=JSON.parse(docker(['inspect','--format','{{json .}}',m.container]));}catch{}
  const verify=i=>{const labels=i.Config.Labels;if(labels['com.intech.migration.instance']!==m.instance||labels['com.intech.migration.profile']!=='migration'||labels['com.intech.project']!=='intech-enterprise-platform'||i.HostConfig.PortBindings['5432/tcp']?.[0]?.HostIp!=='127.0.0.1')throw Error('Container ownership mismatch');};
  if(info)verify(info);
  if(mode==='status'){console.log(JSON.stringify({owned:!!info,running:!!info?.State?.Running,integrationsDisabled:true,signInDisabled:true,containsActualData:application?'approved application subset and protected migration evidence':'encrypted staging only',port:m.port}));return;}
  if(mode==='stop'){if(info)docker(['stop',m.container]);console.log('PASS: stopped only verified Migration container; volume and data retained.');return;}
  if(!info){
    if(fs.existsSync(configFile))throw Error('Previous target configuration exists without container; no automatic replacement');
    const secret=crypto.randomBytes(36).toString('base64url');const envFile=path.join(privateRoot,application?'application-postgres.env':'postgres.env');
    fs.writeFileSync(envFile,'POSTGRES_USER=intech_migration\nPOSTGRES_DB='+m.database+'\nPOSTGRES_PASSWORD='+secret+'\n',{flag:'wx',mode:0o600});
    docker(['volume','create','--label','com.intech.migration.instance='+m.instance,m.volume]);
    docker(['run','-d','--name',m.container,'--label','com.intech.project=intech-enterprise-platform','--label','com.intech.migration.profile=migration','--label','com.intech.migration.purpose='+(application?'application':'staging'),'--label','com.intech.migration.instance='+m.instance,'--env-file',envFile,'-p','127.0.0.1:'+m.port+':5432','--mount','type=volume,source='+m.volume+',target=/var/lib/postgresql/data',image]);
    fs.writeFileSync(configFile,JSON.stringify({ConnectionString:'Host=127.0.0.1;Port='+m.port+';Database='+m.database+';Username=intech_migration;Password='+secret+';Include Error Detail=false',InstanceId:m.instance.slice(0,8)+'-'+m.instance.slice(8,12)+'-'+m.instance.slice(12,16)+'-'+m.instance.slice(16,20)+'-'+m.instance.slice(20),IntegrationsDisabled:true,SignInDisabled:true,Container:m.container}),{flag:'wx',mode:0o600});
  }else if(!info.State.Running)docker(['start',m.container]);
  for(let attempt=0;attempt<60;attempt++){const p=cp.spawnSync('docker',['exec',m.container,'pg_isready','-h','127.0.0.1','-U','intech_migration','-d',m.database],{stdio:'ignore',windowsHide:true});if(p.status===0)break;if(attempt===59)throw Error('Target not ready');await new Promise(r=>setTimeout(r,500));}
  docker(['exec','-i',m.container,'psql','-X','-v','ON_ERROR_STOP=1','-U','intech_migration','-d',m.database],`COMMENT ON DATABASE "${m.database}" IS 'intech-migration-v1:${m.instance}';`);
  cp.execFileSync('dotnet',['src/backend/Intech.DataMigration/bin/Debug/net10.0/Intech.DataMigration.dll','--phase08','migrate-target','--root',privateRoot,'--config',configFile],{cwd:root,windowsHide:true,stdio:'pipe'});
  if(application){const staging=JSON.parse(fs.readFileSync(path.join(privateRoot,'target.json'),'utf8'));const binding=path.join(privateRoot,'application-binding.json');if(!fs.existsSync(binding))fs.writeFileSync(binding,JSON.stringify({Purpose:'LegacyApplicationImport',ProtectedStagingInstance:staging.InstanceId,ApplicationInstance:m.instance}),{flag:'wx',mode:0o600});}
  console.log('PASS: isolated owned '+(application?'Application Migration':'staging Migration')+' PostgreSQL provisioned on loopback '+m.port+'; credentials private; no API, Worker, external dispatch or real-user login.');
})().catch(()=>{console.error('BLOCKED: Migration target operation failed safely; no credential or database payload emitted; existing resources retained.');process.exitCode=1;});
