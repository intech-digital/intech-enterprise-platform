'use strict';
const fs=require('fs'),cp=require('child_process'),path=require('path');
const root=path.resolve(__dirname,'..');const state=path.join(root,'.local/core-e2e-state.json');
function cleanup(){if(!fs.existsSync(state))return;const s=JSON.parse(fs.readFileSync(state));if(!/^intech_test_[a-f0-9]{32}$/.test(s.database))throw Error('Unverified E2E cleanup refused');const name='intech-core-e2e-'+s.database.slice('intech_test_'.length);try{cp.execFileSync('docker',['stop',name],{stdio:'ignore',windowsHide:true});}catch{}fs.unlinkSync(state);}
if(fs.existsSync(state))throw Error('Existing E2E state must be inspected before new run.');
try{const result=cp.spawnSync(process.execPath,['node_modules/@playwright/test/cli.js','test','--config','playwright.core.config.ts',...process.argv.slice(2)],{cwd:path.join(root,'src/frontend/enterprise-web'),stdio:'inherit',windowsHide:true});process.exitCode=result.status??1;}finally{cleanup();}
