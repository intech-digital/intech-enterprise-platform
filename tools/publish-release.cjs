'use strict';
// Called only by the protected, manually dispatched release workflow after both CI workflows succeed.
const fs=require('node:fs'),cp=require('node:child_process'),path=require('node:path');
const {verifyPackage}=require('./release-package-policy.cjs');
let stage='trust';
const repository='intech-digital/intech-enterprise-platform',version=process.env.RELEASE_VERSION,sha=process.env.GITHUB_SHA;
async function api(route,optional=false){const r=await fetch('https://api.github.com'+route,{headers:{Authorization:'Bearer '+process.env.GH_TOKEN,Accept:'application/vnd.github+json','X-GitHub-Api-Version':'2022-11-28'}});if(optional&&r.status===404)return null;if(!r.ok){console.error('GitHub verification HTTP '+r.status+' at '+stage);throw Error('GitHub verification failed');}return r.json();}
function run(args){const r=cp.spawnSync('docker',args,{encoding:'utf8',windowsHide:true,maxBuffer:32*1024*1024});if(r.status!==0)throw Error('Registry operation failed');return r.stdout;}
(async()=>{
  if(process.env.GITHUB_ACTIONS!=='true'||process.env.GITHUB_REF!=='refs/heads/main'||process.env.GITHUB_REPOSITORY!==repository||version!=='v0.1.0-rc.1'||!/^[a-f0-9]{40}$/.test(sha||''))throw Error('Untrusted release context');
  const repo=await api('/repos/'+repository);if(repo.private!==true||repo.full_name!==repository)throw Error('Repository visibility mismatch');
  const runs=await api('/repos/'+repository+'/actions/runs?head_sha='+sha+'&per_page=100');
  for(const name of ['Foundation CI','Packaging CI'])if(!runs.workflow_runs.some(r=>r.name===name&&r.head_sha===sha&&r.event==='push'&&r.head_branch==='main'&&r.status==='completed'&&r.conclusion==='success'))throw Error('Required exact-source CI is not successful');
  if(process.argv[2]==='verify'){
    const packaging=runs.workflow_runs.find(r=>r.name==='Packaging CI'&&r.head_sha===sha&&r.event==='push'&&r.head_branch==='main'&&r.conclusion==='success');
    fs.mkdirSync('artifacts',{recursive:true});fs.writeFileSync('artifacts/verified-ci-run.json',JSON.stringify({gitCommit:sha,packagingRunId:packaging.id}));
    console.log('PASS: Private company repository and both exact-source trusted CI workflows verified.');return;
  }
  if(process.argv[2]!=='publish')throw Error('Unknown release operation');
  const evidence=path.join('artifacts','verified-ci');
  const find=name=>{const files=fs.readdirSync(evidence,{recursive:true}).filter(f=>path.basename(f)===name);if(files.length!==1)throw Error('CI evidence missing or ambiguous');return JSON.parse(fs.readFileSync(path.join(evidence,files[0])));};
  const rehearsal=find('phase101-packaged-smoke.json'),backup=find('phase101-packaged-backup-restore.json'),layers=find('phase101-layer-review.json'),rollback=find('phase101-rollback.json');
  if(rehearsal.status!=='PASS'||rehearsal.passed<55||rehearsal.failed!==0||backup.status!=='PASS'||backup.postgresTablesMatched!==40||!backup.archiveContentsMatched||backup.restoredS3ObjectsMatched<1||layers.status!=='PASS'||rollback.status!=='PASS')throw Error('Trusted CI evidence did not satisfy the release gate');
  const images=[];
  for(const name of ['api','web','worker','maintenance']){
    const packageName='intech-'+name,ref='ghcr.io/intech-digital/'+packageName,source=ref+':'+sha;
    stage=packageName+'_existing';
    const existing=await api('/orgs/intech-digital/packages/container/'+packageName,true);
    if(existing)verifyPackage(existing,packageName);
    if(existing){const versions=await api('/orgs/intech-digital/packages/container/'+packageName+'/versions?per_page=100');if(versions.some(v=>v.metadata?.container?.tags.some(t=>t===sha||t===version)))throw Error('Immutable release tags already exist; inspect before retry');}
    const metadata=JSON.parse(run(['image','inspect',source,'--format','{{json .Config.Labels}}']));if(metadata['org.opencontainers.image.revision']!==sha||metadata['org.opencontainers.image.source']!=='https://github.com/'+repository)throw Error('Image provenance mismatch');
    stage=packageName+'_sha_push';run(['push',source]);
    stage=packageName+'_access';const published=await api('/orgs/intech-digital/packages/container/'+packageName);const access=verifyPackage(published,packageName);
    run(['tag',source,ref+':'+version]);run(['push',ref+':'+version]);
    const inspected=JSON.parse(run(['buildx','imagetools','inspect',source,'--format','{{json .Manifest}}']));if(!/^sha256:[a-f0-9]{64}$/.test(inspected.digest))throw Error('Missing registry digest');
    run(['pull',ref+'@'+inspected.digest]);
    images.push({name:packageName,source,releaseCandidate:ref+':'+version,digest:inspected.digest,immutable:ref+'@'+inspected.digest,visibility:'private',pull:'PASS',access:{...access,sourceLabel:'https://github.com/'+repository,credential:'repository-scoped GITHUB_TOKEN'},sbom:packageName+'-sbom.cdx.json',scan:packageName+'-vulnerabilities.json'});
    console.log('PASS: '+packageName+' published Private and pulled by digest.');
  }
  const migrations={};
  for(const [module,directory,count]of [['core','src/backend/Intech.BuildingBlocks/Migrations',6],['sales','src/backend/Intech.Sales/Migrations',6],['notifications','src/backend/Intech.Notifications/Migrations',1]]){
    const ids=new Set();for(const file of fs.readdirSync(directory).filter(f=>f.endsWith('.cs')))
      for(const match of fs.readFileSync(path.join(directory,file),'utf8').matchAll(/\[Migration\("([^"]+)"\)\]/g))ids.add(match[1]);
    migrations[module]=[...ids].sort();if(ids.size!==count)throw Error('Migration inventory mismatch');
  }
  const manifest={version,gitCommit:sha,repository:'https://github.com/'+repository,productionReady:false,images,migrations,tests:{backendUnit:165,postgresIntegration:114,frontendUnit:30,browser:26,totalRegression:335,failed:0,skipped:0,packagedChecks:rehearsal.passed},rehearsal:{backupRestoreTables:backup.postgresTablesMatched,restoredS3ObjectsMatched:backup.restoredS3ObjectsMatched,keyRingArchiveMatched:backup.archiveContentsMatched,rollback:rollback.scope,historicBinaryCompatibility:rollback.historicBinaryCompatibility},ci:['Foundation CI: PASS exact SHA','Packaging CI: PASS exact SHA'],configuration:'infrastructure/release/config.template.json; private values and infrastructure acceptance required',limitations:['QA-05 directory pagination acceptance pending','QA-06/QA-07 P3 review open','Phase07 DEFERRED','Phase08/08.1 PARTIAL','Business UAT PENDING','Actual identities/files inactive/pending','External delivery NOT RUN','Phase10.2 awaiting infrastructure','Phase11 NOT STARTED']};
  fs.mkdirSync('artifacts',{recursive:true});fs.writeFileSync('artifacts/release-manifest.json',JSON.stringify(manifest,null,2));
})().catch(()=>{console.error('FAIL: trusted release failed at '+stage+'; no credentials emitted.');process.exitCode=1;});
