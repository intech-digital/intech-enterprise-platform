'use strict';
const cp=require('child_process'),fs=require('fs'),path=require('path'),crypto=require('crypto');
const root=path.resolve(__dirname,'..');const suffix=crypto.randomBytes(16).toString('hex');const name='intech-core-e2e-'+suffix;const database='intech_test_'+suffix;
const dir=path.join(root,'.local',name);fs.mkdirSync(dir,{recursive:true});
const secret=crypto.randomBytes(24).toString('hex'),password=crypto.randomBytes(24).toString('base64url');
const envFile=path.join(dir,'db.env');fs.writeFileSync(envFile,'POSTGRES_USER=intech_test\nPOSTGRES_DB='+database+'\nPOSTGRES_PASSWORD='+secret+'\n',{flag:'wx',mode:0o600});
const state=path.join(root,'.local/core-e2e-state.json');if(fs.existsSync(state))throw Error('Previous test state exists: inspect privately before starting.');
const fixture={synthetic:true,database,username:'fixture-bootstrap',password,changedPassword:crypto.randomBytes(24).toString('base64url')};fs.writeFileSync(state,JSON.stringify(fixture),{flag:'wx',mode:0o600});
let child,stopping=false;
const docker=args=>cp.execFileSync('docker',args,{encoding:'utf8',windowsHide:true});
async function stop(){if(stopping)return;stopping=true;if(child)child.kill();try{docker(['stop',name]);}catch{}if(fs.existsSync(state)&&JSON.parse(fs.readFileSync(state)).database===database)fs.unlinkSync(state);}
process.on('SIGINT',()=>{void stop()});process.on('SIGTERM',()=>{void stop()});
(async()=>{try{
docker(['run','--rm','-d','--name',name,'--env-file',envFile,'-p','127.0.0.1::5432','postgres:17.9-alpine@sha256:c7526c0f6c3f30260a563d7bcf8ad778effac59a44f8ffa86678c35418338609']);
for(let i=0;i<60;i++){const r=cp.spawnSync('docker',['exec',name,'pg_isready','-U','intech_test','-d',database],{stdio:'ignore',windowsHide:true});if(r.status===0)break;if(i===59)throw Error('Test PostgreSQL not ready');await new Promise(r=>setTimeout(r,500));}
const inspect=JSON.parse(docker(['inspect','--format','{{json .NetworkSettings.Ports}}',name]));const port=inspect['5432/tcp'][0].HostPort;
const env={};for(const k of ['PATH','Path','SystemRoot','SYSTEMROOT','WINDIR','TEMP','TMP','DOTNET_ROOT'])if(process.env[k])env[k]=process.env[k];
Object.assign(env,{DOTNET_ENVIRONMENT:'Test',ASPNETCORE_ENVIRONMENT:'Test',ASPNETCORE_URLS:'http://127.0.0.1:5180',ConnectionStrings__Postgres:'Host=127.0.0.1;Port='+port+';Database='+database+';Username=intech_test;Password='+secret,Redis__Enabled:'false'});
child=cp.spawn('dotnet',['run','--no-build','--no-launch-profile','--project','src/backend/Intech.Api','--','--core-test-host',state],{cwd:root,env,stdio:'inherit',windowsHide:true});child.on('exit',code=>{if(!stopping){process.exitCode=code||0;void stop();}});
}catch{console.error('Core browser host failed; no credentials displayed.');process.exitCode=1;await stop();}})();
