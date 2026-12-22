'use strict';
// Operator-provisioned private receipt/bridge, exact localhost tunnel, no arbitrary target URLs.
const fs=require('node:fs'),p=require('node:path'),cp=require('node:child_process'),crypto=require('node:crypto');
const root=p.resolve(__dirname,'..'),directory=p.join(root,'.local/phase10/server-review');
function state(){const s=JSON.parse(fs.readFileSync(p.join(directory,'receipt.json'),'utf8'));
 if(s.serverStagingApproved!==true||s.project!=='intech-staging'||s.synthetic!==true||!/^[a-f0-9]{32}$/.test(s.instance)||!/^[a-f0-9]{40}$/.test(s.sourceCommit)||!/^sha256:[a-f0-9]{64}$/.test(s.gatewayImageDigest)||s.origin!=='https://localhost:18081')throw Error('Approved exact-release Staging receipt required');
 return {...s,directory};}
function compose(args){state();let op;
 if(JSON.stringify(args)===JSON.stringify(['exec','-T','-e','INTECH_HEALTH_HOST=localhost','intech-api','dotnet','Intech.Api.dll','--container-health']))op='api-health';
 else if(JSON.stringify(args)===JSON.stringify(['restart','intech-api','intech-worker','intech-storage']))op='restart-proof';
 else if(JSON.stringify(args)===JSON.stringify(['stop','--timeout','30','intech-api']))op='api-stop';
 else if(JSON.stringify(args)===JSON.stringify(['up','-d','--no-deps','--no-recreate','--wait','--wait-timeout','90','intech-api']))op='api-start';
 else throw Error('Review operation not allowed');
 const bridge=p.join(root,'.local/phase10/server-review-control.cjs'),r=cp.spawnSync(process.execPath,[bridge,op],{cwd:root,encoding:'utf8',windowsHide:true,timeout:180000});if(r.status!==0)throw Error('Project-owned review operation failed');return r;}
function browserOptions(){state();const cert=new crypto.X509Certificate(fs.readFileSync(p.join(directory,'gateway.crt'))),pin=crypto.createHash('sha256').update(cert.publicKey.export({type:'spki',format:'der'})).digest('base64');return {headless:true,args:['--ignore-certificate-errors-spki-list='+pin]};}
module.exports={root,state,compose,browserOptions,server:true};
