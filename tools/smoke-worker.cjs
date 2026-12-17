'use strict';
const cp = require('child_process');
const env = {};
for (const k of ['PATH','Path','SystemRoot','SYSTEMROOT','WINDIR','TEMP','TMP','DOTNET_ROOT']) if(process.env[k])env[k]=process.env[k];
env.DOTNET_ENVIRONMENT='Test';
const result = cp.spawnSync('dotnet',['run','--no-build','--project','src/backend/Intech.Worker','--','--smoke'],{env,encoding:'utf8',timeout:15000});
if(result.status!==0 || !result.stdout.includes('worker_started_v0.1.0') || !result.stdout.includes('worker_stopped'))throw Error('Worker lifecycle smoke failed.');
console.log('PASS: Worker startup, host cancellation and graceful shutdown.');
