'use strict';
const fs=require('node:fs'),path=require('node:path'),cp=require('node:child_process'),runtime=require('./sales-demo-runtime.cjs');const pointer=path.join(runtime.root,'.local/sales-e2e-pointer.json');
if(fs.existsSync(pointer))throw Error('Previous Sales E2E state exists; inspect owned state before starting.');
try{const result=cp.spawnSync(process.execPath,['node_modules/@playwright/test/cli.js','test','--config','playwright.sales.config.ts',...process.argv.slice(2)],{cwd:path.join(runtime.root,'src/frontend/enterprise-web'),stdio:'inherit',windowsHide:true});process.exitCode=result.status??1;}
finally{if(fs.existsSync(pointer)){const p=JSON.parse(fs.readFileSync(pointer,'utf8'));const relative=path.relative(path.join(runtime.root,'.local'),p.manifest);if(!/^sales-e2e-[a-f0-9]{32}[\\/]manifest\.json$/.test(relative))throw Error('Unverified test cleanup');runtime.stop(p.manifest,true);fs.unlinkSync(pointer);}}
