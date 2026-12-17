'use strict';
const fs=require('node:fs'),path=require('node:path'),cp=require('node:child_process'),crypto=require('node:crypto');
process.on('uncaughtException',()=>{console.error('BLOCKED: preservation operation failed safely; no row values or connection strings emitted.');process.exitCode=1;});
const root=path.resolve(__dirname,'..'),privateRoot='C:/Intech_2026/.private/migration',mode=process.argv[2];
const docker=(args,input)=>cp.execFileSync('docker',args,{input,encoding:'utf8',windowsHide:true,stdio:['pipe','pipe','pipe'],maxBuffer:16*1024*1024}).trim();
const baselineFile=path.join(root,'.local/phase101-database-baseline.json');
const demo=JSON.parse(fs.readFileSync(path.join(root,'.local/demo/manifest.json'),'utf8'));
if(!demo.synthetic||!/^intech_demo_[a-f0-9]{32}$/.test(demo.database)||demo.container!=='intech-sales-demo-'+demo.database.split('_').pop())throw Error('Demo identity invalid');
const profiles=[{profile:'Foundation',container:'intech-ep-foundation-postgres-1',database:'intech_foundation',user:'intech_local'},{profile:'Demo',container:demo.container,database:demo.database,user:'intech_demo'}];
for(const [profile,file] of [['Staging','owner.json'],['Application','application-owner.json']]){const m=JSON.parse(fs.readFileSync(path.join(privateRoot,file),'utf8'));if(!/^[a-f0-9]{32}$/.test(m.instance)||m.container!=='intech-migration-'+m.instance||m.database!=='intech_migration_'+m.instance)throw Error('Migration identity invalid');profiles.push({profile,container:m.container,database:m.database,user:'intech_migration',instance:m.instance});}
const results={};
for(const p of profiles){
  const info=JSON.parse(docker(['inspect','--format','{{json .}}',p.container])),labels=info.Config.Labels;
  if(p.profile==='Foundation'?labels['com.docker.compose.project']!=='intech-ep-foundation':p.profile==='Demo'?labels['com.intech.synthetic.database']!==p.database:labels['com.intech.migration.instance']!==p.instance)throw Error('Container ownership invalid');
  const bindings=info.HostConfig.PortBindings['5432/tcp'];if(bindings.length!==1||bindings[0].HostIp!=='127.0.0.1')throw Error('Non-loopback binding');
  if(!info.State.Running){if(mode!=='capture')throw Error('Preservation target stopped');docker(['start',p.container]);}
  for(let n=0;n<120;n++){if(cp.spawnSync('docker',['exec',p.container,'pg_isready','-h','127.0.0.1','-U',p.user,'-d',p.database],{stdio:'ignore',windowsHide:true}).status===0)break;if(n===119)throw Error('Readiness timeout');Atomics.wait(new Int32Array(new SharedArrayBuffer(4)),0,0,250);}
  const sql=(database,q)=>docker(['exec','-i',p.container,'psql','-X','-v','ON_ERROR_STOP=1','-U',p.user,'-d',database,'-At'],q);
  // No application hosts are started; restoring databases are included without exposing any row values.
  const databases=[p.database];if(p.instance)databases.push(...sql(p.database,"SELECT datname FROM pg_database WHERE datname ~ '^intech_restore_[a-f0-9]{32}$' ORDER BY 1").split('\n').filter(Boolean));
  for(const database of databases){
    const names=sql(database,"SELECT schemaname||'.'||tablename FROM pg_tables WHERE schemaname NOT IN ('pg_catalog','information_schema') ORDER BY 1").split('\n');
    const selects=names.map(t=>{if(!/^[_a-zA-Z0-9]+\.[_a-zA-Z0-9]+$/.test(t))throw Error('Unexpected identifier');const quoted=t.split('.').map(n=>'"'+n+'"').join('.');return "SELECT '"+t+"' AS k,count(*)::text||':'||md5(coalesce(string_agg(j,',' ORDER BY j),'')) AS v FROM (SELECT to_jsonb(t)::text AS j FROM "+quoted+' t) q';});
    results[p.profile+'/'+database]=JSON.parse(sql(database,"SELECT json_object_agg(k,v) FROM ("+selects.join(' UNION ALL ')+') hashes'));
  }
}
if(mode==='capture'){
  fs.writeFileSync(baselineFile,JSON.stringify({capturedAt:new Date().toISOString(),quiescent:true,fingerprints:results},null,2),{flag:'wx',mode:0o600});
  console.log('PASS: controlled database baseline captured; '+Object.keys(results).length+' separate databases, no row values emitted. Original Phase08 FAIL retained.');
}else if(mode==='verify'){
  const old=JSON.parse(fs.readFileSync(baselineFile,'utf8')),changed=[];for(const [db,tables]of Object.entries(old.fingerprints))for(const [table,hash]of Object.entries(tables))if(results[db]?.[table]!==hash)changed.push({profile:db.split('/')[0],table});
  const report={verifiedAt:new Date().toISOString(),databasesCompared:Object.keys(old.fingerprints).length,tablesCompared:Object.values(old.fingerprints).reduce((n,t)=>n+Object.keys(t).length,0),changedTables:changed,matched:changed.length===0};fs.writeFileSync(path.join(root,'artifacts/phase101-database-preservation.json'),JSON.stringify(report,null,2));console.log(JSON.stringify(report));if(changed.length)process.exitCode=1;
}else throw Error('Use capture or verify');
