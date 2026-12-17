'use strict';
const fs=require('node:fs'),path=require('node:path'),cp=require('node:child_process'),crypto=require('node:crypto');
const root=path.resolve(__dirname,'..'),pointer=path.join(root,'.local/staging-rehearsal-pointer.json');
function run(exe,args,options={}){const r=cp.spawnSync(exe,args,{cwd:root,encoding:'utf8',windowsHide:true,maxBuffer:16*1024*1024,stdio:['ignore','pipe','pipe'],...options});if(r.status!==0)throw Error('Owned Staging rehearsal operation failed');return r;}
function state(){const s=JSON.parse(fs.readFileSync(pointer,'utf8'));if(!s.localRehearsal||!s.synthetic||!/^[a-f0-9]{32}$/.test(s.instance)||s.project!=='intech-staging-local-'+s.instance||path.resolve(s.rootDirectory)!==path.join(root,'.local/phase10','staging-'+s.instance)||path.resolve(s.directory)!==path.join(s.rootDirectory,'secrets'))throw Error('Owned Local synthetic Staging required');
 const actual=JSON.parse(fs.readFileSync(path.join(s.rootDirectory,'ownership.json'),'utf8'));if(actual.dockerEngineId!==run('docker',['info','--format','{{.ID}}']).stdout.trim())throw Error('Docker target changed');return {...s,ownership:actual};}
function compose(args,options={}){const s=state();const ids=run('docker',['ps','-aq','--no-trunc','--filter','label=com.docker.compose.project='+s.project]).stdout.trim().split('\n').filter(Boolean);if(ids.length){const labels=run('docker',['inspect','--format','{{json .Config.Labels}}',...ids]).stdout.trim().split('\n').map(x=>JSON.parse(x));if(labels.some(x=>x['com.intech.instance']!==s.instance))throw Error('Container ownership drift');}
 return run('docker',['compose','--env-file',path.join(s.rootDirectory,'release.env'),'-p',s.project,'-f',path.join(s.rootDirectory,'compose.yml'),...args],options);}
function init(){if(fs.existsSync(pointer))return state();const instance=crypto.randomBytes(16).toString('hex'),directory=path.join(root,'.local/phase10','staging-'+instance);fs.mkdirSync(path.dirname(directory),{recursive:true,mode:0o700});
 const python=process.env.INTECH_PYTHON||'python3',plan=JSON.parse(run(python,['infrastructure/staging/networking.py']).stdout);
 const args=['infrastructure/staging/configure.py','--local','--directory',directory,'--instance',instance,'--edge-subnet',plan.edgeSubnet,'--data-subnet',plan.dataSubnet,'--ingress-subnet',plan.ingressSubnet];
 if(process.platform==='linux'&&process.getuid()!==0)run('sudo',['-n',python,...args]);else run(python,args);
 fs.writeFileSync(pointer,JSON.stringify({synthetic:true,localRehearsal:true,instance,project:'intech-staging-local-'+instance,rootDirectory:directory,directory:path.join(directory,'secrets')}),{flag:'wx',mode:0o600});
 return state();}
function images(){const s=state(),prefix=process.env.IMAGE_PREFIX||'intech-local',tag=process.env.IMAGE_TAG||'v0.1.0-rc.1',refs={};
 for(const name of ['api','web','worker','maintenance'])refs[name.toUpperCase()+'_IMAGE']=prefix+'/intech-'+name+':'+tag;
 for(const [name,ref]of Object.entries({POSTGRES_IMAGE:'intech-local/intech-postgres:17.12-patched',REDIS_IMAGE:'intech-local/intech-redis:7.4.12-patched',STORAGE_IMAGE:'intech-local/intech-storage:rustfs1.0.7-patched'}))refs[name]=run('docker',['image','inspect',ref,'--format','{{.Id}}']).stdout.trim();
 fs.appendFileSync(path.join(s.rootDirectory,'release.env'),Object.entries(refs).map(([k,v])=>k+'='+v).join('\n')+'\n');compose(['--profile','maintenance','config','--quiet']);}
function browserOptions(){const s=state(),cert=new crypto.X509Certificate(fs.readFileSync(path.join(s.directory,'gateway.crt'))),pin=crypto.createHash('sha256').update(cert.publicKey.export({type:'spki',format:'der'})).digest('base64');return {headless:true,args:['--ignore-certificate-errors-spki-list='+pin]};}
module.exports={root,state,compose,init,browserOptions};
if(require.main===module){try{const op=process.argv[2];if(op==='init'){init();images();}else if(op==='dependencies')compose(['up','-d','--wait','--wait-timeout','180','intech-postgres','intech-redis','intech-storage']);else if(['migrate','seed','storage-smoke','storage-fingerprint'].includes(op))compose(['run','--rm','--no-deps','maintenance',op]);else if(op==='start')compose(['up','-d','--wait','--wait-timeout','180']);else if(op==='stop')compose(['stop','--timeout','30']);else if(op==='test'){
 const s=state(),env={...process.env,INTECH_STAGING_REHEARSAL:'true',NODE_EXTRA_CA_CERTS:path.join(s.directory,'ca.crt')};run(process.execPath,['tools/test-package.cjs'],{env,stdio:'inherit'});
}else if(op==='session'){const s=state();run(process.execPath,['tools/test-staging-session.cjs'],{env:{...process.env,NODE_EXTRA_CA_CERTS:path.join(s.directory,'ca.crt')},stdio:'inherit'});
}else if(op==='acceptance'){const s=state();run(process.execPath,['tools/test-staging-acceptance.cjs'],{env:{...process.env,NODE_EXTRA_CA_CERTS:path.join(s.directory,'ca.crt')},stdio:'inherit'});
}else if(op==='recovery'){
 const s=state(),python=process.env.INTECH_PYTHON||'python3',reports=[];
 for(const task of ['backup','restore']){const args=['infrastructure/staging/recovery.py',task,'--local','--directory',s.rootDirectory];const r=process.platform==='linux'&&process.getuid()!==0?run('sudo',['-n',python,...args]):run(python,args);const report=JSON.parse(r.stdout.trim());if(report.status!=='PASS')throw Error('Recovery failed');reports.push(report);}
 fs.writeFileSync(path.join(root,'artifacts/phase10-staging-recovery.json'),JSON.stringify({status:'PASS',backup:reports[0],restore:reports[1],productionRto:'NOT CLAIMED',offServerBackup:'NOT VERIFIED'},null,2));
}else throw Error('Unknown operation');console.log('PASS: owned Local Staging '+op);}catch{console.error('FAIL: Local Staging operation; private details suppressed.');process.exitCode=1;}}
