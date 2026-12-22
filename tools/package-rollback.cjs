'use strict';
const fs=require('node:fs'),path=require('node:path'),cp=require('node:child_process'),r=require('./release-package.cjs');
(async()=>{
  const s=r.state(),current='intech-local/intech-web:v0.1.0-rc.1',previous='intech-local/intech-web:v0.1.0-rc.0-rehearsal';
  // First release: a separately built label version exercises routing/volume mechanics, not historic binary compatibility.
  const built=cp.spawnSync('docker',['build','-f','-','-t',previous,'.'],{
    cwd:r.root,stdio:['pipe','ignore','ignore'],windowsHide:true,
    input:'FROM '+current+'\nLABEL org.opencontainers.image.version=v0.1.0-rc.0-rehearsal\n',
  });
  if(built.status!==0)throw Error('Rehearsal image preparation failed');
  const id=ref=>cp.execFileSync('docker',['image','inspect',ref,'--format','{{.Id}}'],{encoding:'utf8'}).trim(),before=id(current),old=id(previous);
  if(before===old)throw Error('Distinct image identities required');
  const override=path.join(s.directory,'rollback.yaml');fs.writeFileSync(override,'services:\n  intech-web:\n    image: '+old+'\n  intech-nginx:\n    image: '+old+'\n',{mode:0o600});
  const healthy=async()=>{for(let n=0;n<60;n++){try{if((await fetch('http://127.0.0.1:5188/health/ready')).ok&&(await fetch('http://127.0.0.1:5188/notifications/')).ok)return;}catch{}await new Promise(resolve=>setTimeout(resolve,500));}throw Error('Rollback health failed');};
  r.compose(['-f',override,'up','-d','--no-deps','--wait','--wait-timeout','120','intech-web','intech-nginx']);await healthy();
  r.compose(['up','-d','--no-deps','--wait','--wait-timeout','120','intech-web','intech-nginx']);await healthy();
  if(id(current)!==before)throw Error('Current candidate mutated');
  fs.writeFileSync(path.join(r.root,'artifacts/phase101-rollback.json'),JSON.stringify({status:'PASS',previous:old,current:before,scope:'same-schema image/routing rollback and return; identical application source, distinct OCI versions',historicBinaryCompatibility:'NOT RUN - first packaged release',databaseDownMigration:false,volumeRemoval:false},null,2));
  console.log('PASS: same-schema packaged image rollback and return; no migration or volume deletion. Historic binary compatibility NOT RUN.');
})().catch(()=>{console.error('FAIL: owned rollback rehearsal failed; volumes retained.');process.exitCode=1;});
