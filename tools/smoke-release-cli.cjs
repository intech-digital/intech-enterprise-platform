'use strict';
const cp=require('node:child_process'),path=require('node:path'),fs=require('node:fs');
const root=path.resolve(__dirname,'..'),environment={};for(const name of ['PATH','Path','SystemRoot','WINDIR','TEMP','TMP','DOTNET_ROOT'])if(process.env[name])environment[name]=process.env[name];
environment.DOTNET_ENVIRONMENT='Production';
for(const [project,args,expected]of [['Intech.DataMigration',['--deploy-migrate','migrate'],2],['Intech.DataMigration',['--packaging','migrate'],2],['Intech.Worker',['--container-health'],1]]){
  const file=path.join(root,'src/backend',project,'bin/Debug/net10.0',project+'.dll');if(!fs.existsSync(file))throw Error('CLI build missing');
  const r=cp.spawnSync('dotnet',[file,...args],{env:environment,encoding:'utf8',windowsHide:true,timeout:10000});
  if(r.status!==expected)throw Error('Fail-closed CLI smoke failed');
}
console.log('PASS: maintenance refuses unapproved/missing configuration and Worker health refuses missing heartbeat; no network target configured.');
