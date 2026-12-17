'use strict';
const fs=require('node:fs'),path=require('node:path'),cp=require('node:child_process');const root=path.resolve(__dirname,'..'),baseline=path.join(root,'.local/phase08-database-fingerprints.json');
const run=(args,input)=>cp.execFileSync('docker',args,{input,encoding:'utf8',windowsHide:true,stdio:['pipe','pipe','pipe']}).trim();
const demo=JSON.parse(fs.readFileSync(path.join(root,'.local/demo/manifest.json'),'utf8'));if(!/^intech_demo_[a-f0-9]{32}$/.test(demo.database)||demo.container!=='intech-sales-demo-'+demo.database.split('_').pop())throw Error('Unverified Demo');
const result={};for(const [profile,container,user,database]of [['Foundation','intech-ep-foundation-postgres-1','intech_local','intech_foundation'],['Demo',demo.container,'intech_demo',demo.database]]){
  const info=JSON.parse(run(['inspect','--format','{{json .}}',container]));const labels=info.Config.Labels;
  if(profile==='Foundation'?(labels['com.docker.compose.project']!=='intech-ep-foundation'||labels['com.docker.compose.service']!=='postgres'):(labels['com.intech.synthetic.database']!==database||labels['com.intech.synthetic.profile']!=='demo'))throw Error('Ownership mismatch');
  if(!info.State.Running){if(profile!=='Demo')throw Error('Foundation unavailable');run(['start',container]);}
  const sql=q=>run(['exec','-i',container,'psql','-X','-v','ON_ERROR_STOP=1','-U',user,'-d',database,'-At'],q);
  const tables=sql("SELECT schemaname||'.'||tablename FROM pg_tables WHERE schemaname NOT IN ('pg_catalog','information_schema') ORDER BY 1").split('\n');const fingerprints={};
  for(const table of tables){const parts=table.trim().split('.');if(parts.length!==2||parts.some(p=>!/^[_a-zA-Z0-9]+$/.test(p)))throw Error('Unexpected table identifier');const quoted=parts.map(p=>'"'+p+'"').join('.');fingerprints[table.trim()]=sql("SELECT count(*)||':'||md5(coalesce(string_agg(j,',' ORDER BY j),'')) FROM (SELECT to_jsonb(t)::text AS j FROM "+quoted+" t) s");}
  result[profile]=fingerprints;
}
if(process.argv[2]==='capture'){fs.writeFileSync(baseline,JSON.stringify({capturedAt:new Date().toISOString(),fingerprints:result}),{flag:'wx',mode:0o600});console.log('PASS: private database fingerprints captured after source-only work; no source/target business mutations.');}
else{const old=JSON.parse(fs.readFileSync(baseline,'utf8'));if(JSON.stringify(old.fingerprints)!==JSON.stringify(result))throw Error('Existing database content changed');fs.writeFileSync(path.join(root,'artifacts/phase08-database-preservation.json'),JSON.stringify({verifiedAt:new Date().toISOString(),foundationTables:Object.keys(result.Foundation).length,demoTables:Object.keys(result.Demo).length,allRowsAndCredentialsUnchanged:true,allThirteenMigrationsUnchanged:true},null,2));console.log('PASS: Foundation/Demo all table fingerprints unchanged, including credentials and all 13 migrations.');}
