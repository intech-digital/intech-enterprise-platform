'use strict';
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto'),runtime=require('./sales-demo-runtime.cjs');
const dir=path.join(runtime.root,'.local/sales-e2e-'+crypto.randomBytes(16).toString('hex'));fs.mkdirSync(dir,{recursive:true});const file=path.join(dir,'manifest.json');fs.writeFileSync(path.join(runtime.root,'.local/sales-e2e-pointer.json'),JSON.stringify({manifest:file}),{flag:'wx',mode:0o600});
runtime.serve(file,true).catch(()=>{console.error('Sales E2E host preparation failed; no credentials displayed.');process.exitCode=1;});
