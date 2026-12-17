'use strict';
const fs=require('node:fs'),path=require('node:path'),cp=require('node:child_process'),crypto=require('node:crypto'),r=require('./release-package.cjs');
const s=r.state(),run=(args,input)=>{const x=cp.spawnSync('docker',args,{input,windowsHide:true,maxBuffer:128*1024*1024,stdio:['pipe','pipe','pipe']});if(x.status!==0)throw Error('Docker backup operation failed');return x.stdout;};
const original=s.project+'-intech-postgres-1',database='intech_package_'+s.instance;
let stage='ownership';
function owned(container,project){const labels=JSON.parse(run(['inspect',container,'--format','{{json .Config.Labels}}']).toString());if(labels['com.docker.compose.project']!==project)throw Error('Ownership mismatch');}
function sql(container,db,text){return run(['exec','-i',container,'psql','-X','-v','ON_ERROR_STOP=1','-U','intech','-d',db,'-At'],text).toString().trim();}
function fingerprint(container,db){
  const names=sql(container,db,"SELECT schemaname||'.'||tablename FROM pg_tables WHERE schemaname NOT IN ('pg_catalog','information_schema') ORDER BY 1").split('\n');
  const queries=names.map(t=>{if(!/^[_a-zA-Z0-9]+\.[_a-zA-Z0-9]+$/.test(t))throw Error('Identifier refused');const q=t.split('.').map(v=>'"'+v+'"').join('.');return "SELECT '"+t+"' k,count(*)::text||':'||md5(coalesce(string_agg(j,',' ORDER BY j),'')) v FROM (SELECT to_jsonb(t)::text j FROM "+q+' t) q';});
  return JSON.parse(sql(container,db,'SELECT json_object_agg(k,v) FROM ('+queries.join(' UNION ALL ')+') hashes'));
}
function tarFingerprint(bytes){const entries=[];for(let offset=0;offset+512<=bytes.length;){const h=bytes.subarray(offset,offset+512);if(h.every(b=>b===0))break;const name=h.subarray(0,100).toString().split('\0')[0],size=parseInt(h.subarray(124,136).toString().replace(/\0/g,'').trim()||'0',8);if(!Number.isSafeInteger(size)||size<0||offset+512+size>bytes.length)throw Error('Archive invalid');if(h[156]===0||h[156]===48)entries.push(name+':'+crypto.createHash('sha256').update(bytes.subarray(offset+512,offset+512+size)).digest('hex'));offset+=512+Math.ceil(size/512)*512;}return crypto.createHash('sha256').update(entries.sort().join('\n')).digest('hex');}
function storageFingerprint(compose){const result=compose(['run','--rm','--no-deps','maintenance','storage-fingerprint']);const value=typeof result==='string'?result:result.stdout.toString();const line=value.split('\n').find(x=>x.startsWith('{"status":"PASS"'));if(!line)throw Error('Storage proof missing');const j=JSON.parse(line);if(!/^[a-f0-9]{64}$/.test(j.storageHash)||j.storageObjects<1)throw Error('Storage proof invalid');return {hash:j.storageHash,objects:j.storageObjects};}
(async()=>{
  owned(original,s.project);r.compose(['stop','--timeout','30','intech-api','intech-worker']);
  stage='source_storage_fingerprint';const objectProof=storageFingerprint(args=>r.compose(args,{stdio:['ignore','pipe','pipe']}));
  r.compose(['stop','--timeout','30','intech-storage']);stage='backup';
  const id=crypto.randomBytes(16).toString('hex'),directory=path.join(s.directory,'backup-'+id);fs.mkdirSync(directory,{mode:0o700});
  const data=run(['exec',original,'pg_dump','-U','intech','-d',database,'-Fc','--no-owner','--no-acl']);fs.writeFileSync(path.join(directory,'postgres.dump'),data,{flag:'wx',mode:0o600});
  const before=fingerprint(original,database),manifest={synthetic:true,instance:s.instance,backup:id,files:{},tables:Object.keys(before).length};
  for(const [volume,user]of [['storage','10001:10001'],['keys','1654:1654']]){
    const tar=run(['run','--rm','--network','none','--user',user,'--cap-drop','ALL','--read-only','--mount','type=volume,source='+s.project+'_'+volume+',target=/source,readonly','--entrypoint','tar','intech-local/intech-web:v0.1.0-rc.1','-C','/source','-cf','-','.']);
    fs.writeFileSync(path.join(directory,volume+'.tar'),tar,{flag:'wx',mode:0o600});
  }
  for(const name of ['postgres.dump','storage.tar','keys.tar'])manifest.files[name]=crypto.createHash('sha256').update(fs.readFileSync(path.join(directory,name))).digest('hex');
  fs.writeFileSync(path.join(directory,'manifest.json'),JSON.stringify(manifest,null,2),{flag:'wx',mode:0o600});
  const restoreProject=s.project+'-restore-'+id;
  const env={...process.env,INSTANCE:s.instance,SECRET_DIR:s.directory.replace(/\\/g,'/')};
  const compose=(args)=>{const x=cp.spawnSync('docker',['compose','-p',restoreProject,'-f',path.join(r.root,'infrastructure/release/compose.yaml'),...args],{env,windowsHide:true,encoding:'utf8',stdio:['ignore','pipe','pipe']});if(x.status!==0)throw Error('Restore Compose failed');return x.stdout;};
  stage='restore_create';compose(['create','intech-storage']);
  // Volumes were just allocated by this new project. Refuse to restore into an existing project.
  for(const volume of ['storage','keys']){
    const name=restoreProject+'_'+volume;
    if(volume==='keys')run(['volume','create','--label','com.docker.compose.project='+restoreProject,name]);
    const labels=JSON.parse(run(['volume','inspect',name,'--format','{{json .Labels}}']).toString());if(labels['com.docker.compose.project']!==restoreProject)throw Error('Restore volume ownership failed');
    stage='restore_'+volume;const uid=volume==='keys'?'1654:1654':'10001:10001';
    run(['run','--rm','--network','none','--user','0:0','--cap-drop','ALL','--cap-add','CHOWN','--read-only','--mount','type=volume,source='+name+',target=/restore','--entrypoint','chown','intech-local/intech-web:v0.1.0-rc.1',uid,'/restore']);
    run(['run','--rm','-i','--network','none','--user',uid,'--cap-drop','ALL','--read-only','--mount','type=volume,source='+name+',target=/restore','--entrypoint','tar','intech-local/intech-web:v0.1.0-rc.1','-C','/restore','--no-same-owner','-xpf','-'],fs.readFileSync(path.join(directory,volume+'.tar')));
    const verified=run(['run','--rm','--network','none','--user',uid,'--cap-drop','ALL','--read-only','--mount','type=volume,source='+name+',target=/source,readonly','--entrypoint','tar','intech-local/intech-web:v0.1.0-rc.1','-C','/source','-cf','-','.']);
    if(tarFingerprint(verified)!==tarFingerprint(fs.readFileSync(path.join(directory,volume+'.tar'))))throw Error('Restored archive content mismatch');
  }
  stage='restore_start';compose(['up','-d','--wait','--wait-timeout','120','intech-postgres','intech-redis','intech-storage']);
  const restored=restoreProject+'-intech-postgres-1';owned(restored,restoreProject);
  if(Number(sql(restored,database,"SELECT count(*) FROM information_schema.tables WHERE table_schema NOT IN ('information_schema','pg_catalog')"))!==0)throw Error('Restore database is not empty');
  stage='restore_postgres';run(['exec','-i',restored,'pg_restore','-U','intech','-d',database,'--no-owner','--no-acl','--exit-on-error'],data);
  const after=fingerprint(restored,database);if(JSON.stringify(before)!==JSON.stringify(after))throw Error('Restore fingerprint mismatch');
  sql(restored,database,'COMMENT ON DATABASE "'+database+'" IS \'intech-packaging:'+s.instance+'\'');
  stage='restore_storage_fingerprint';const restoredObjects=storageFingerprint(compose);if(JSON.stringify(restoredObjects)!==JSON.stringify(objectProof))throw Error('Restored S3 bytes mismatch');
  stage='restore_storage_smoke';compose(['run','--rm','--no-deps','maintenance','storage-smoke']);
  compose(['stop','--timeout','30']); // Retain restored resources and all backup files; never down -v.
  r.compose(['up','-d','--wait','--wait-timeout','180']);
  const report={status:'PASS',synthetic:true,postgresTablesMatched:manifest.tables,postgresDumpSha256:manifest.files['postgres.dump'],storageArchiveSha256:manifest.files['storage.tar'],keyRingArchiveSha256:manifest.files['keys.tar'],restoredS3ObjectsMatched:objectProof.objects,archiveContentsMatched:true,isolatedRestoreProject:true,volumesRetained:true,originalServicesRestarted:true};
  fs.writeFileSync(path.join(r.root,'artifacts/phase101-packaged-backup-restore.json'),JSON.stringify(report,null,2));console.log('PASS: packaged synthetic backup and isolated restore; '+manifest.tables+' tables matched, storage/key-ring archives retained privately.');
})().catch(()=>{console.error('FAIL: packaged backup/restore failed at '+stage+'; private details suppressed, existing volumes retained.');process.exitCode=1;});
