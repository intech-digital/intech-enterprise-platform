'use strict';
// Called only by the protected, manually dispatched release workflow after both CI workflows succeed.
const fs=require('node:fs'),cp=require('node:child_process'),path=require('node:path'),crypto=require('node:crypto');
const {verifyPackage,decideTags}=require('./release-package-policy.cjs');
const {verifyBranchRun}=require('./branch-ci-proof.cjs');
let stage='trust';
const repository='intech-digital/intech-enterprise-platform',version=process.env.RELEASE_VERSION,sha=process.env.RELEASE_SOURCE_SHA||process.env.GITHUB_SHA,sourceRoot=process.env.RELEASE_SOURCE_ROOT||'.';
const branchDelivery=process.env.RELEASE_CHANNEL==='staging';
const sourceBranch=branchDelivery?'develop':'main';
const useVerifiedBundle=version==='v0.1.0-rc.6'||branchDelivery;
async function api(route,optional=false){const r=await fetch('https://api.github.com'+route,{headers:{Authorization:'Bearer '+process.env.GH_TOKEN,Accept:'application/vnd.github+json','X-GitHub-Api-Version':'2022-11-28'}});if(optional&&r.status===404)return null;if(!r.ok){console.error('GitHub verification HTTP '+r.status+' at '+stage);throw Error('GitHub verification failed');}return r.json();}
function run(args){const r=cp.spawnSync('docker',args,{encoding:'utf8',windowsHide:true,maxBuffer:32*1024*1024});if(r.status!==0){
  // Docker receives only image references here, never credential arguments. Keep diagnostics bounded and redacted.
  const diagnostics=(r.stderr||'').split('\n').filter(line=>/denied|unauthorized|forbidden|quota|billing|error|failed|timeout|invalid|unknown/i.test(line)).slice(-4).join('\n').replace(/(?:gh[pousr]_|github_pat_)[A-Za-z0-9_]+/g,'[REDACTED]');
  console.error('Registry '+args[0]+' exit '+r.status+' '+diagnostics.slice(0,1200));throw Error('Registry operation failed');}return r.stdout;}
(async()=>{
  const validVersion=branchDelivery
    ? process.env.GITHUB_EVENT_NAME==='push'&&sha===process.env.GITHUB_SHA&&version==='ci-'+sha
    : ['v0.1.0-rc.1','v0.1.0-rc.2','v0.1.0-rc.3','v0.1.0-rc.4','v0.1.0-rc.5','v0.1.0-rc.6'].includes(version);
  if(process.env.GITHUB_ACTIONS!=='true'||process.env.GITHUB_REF!=='refs/heads/'+sourceBranch||process.env.GITHUB_REPOSITORY!==repository||!validVersion||!/^[a-f0-9]{40}$/.test(sha||''))throw Error('Untrusted release context');
  const repo=await api('/repos/'+repository);if(repo.private!==true||repo.full_name!==repository)throw Error('Repository visibility mismatch');
  if(sha!==process.env.GITHUB_SHA){const comparison=await api('/repos/'+repository+'/compare/'+sha+'...'+process.env.GITHUB_SHA);if(comparison.status!=='ahead'&&comparison.status!=='identical')throw Error('Release source is not an approved main ancestor');}
  const runs=await api('/repos/'+repository+'/actions/runs?head_sha='+sha+'&per_page=100');
  let branchCi=null;
  if(branchDelivery)branchCi=await verifyBranchRun(api,repository,sourceBranch,sha,process.env.GITHUB_RUN_ID);
  else for(const name of ['Foundation CI','Packaging CI'])if(!runs.workflow_runs.some(r=>r.name===name&&r.head_sha===sha&&r.event==='push'&&r.head_branch===sourceBranch&&r.status==='completed'&&r.conclusion==='success'))throw Error('Required exact-source CI is not successful');
  if(sha!==process.env.GITHUB_SHA){const automation=await api('/repos/'+repository+'/actions/runs?head_sha='+process.env.GITHUB_SHA+'&per_page=100');for(const name of ['Foundation CI','Packaging CI'])if(!automation.workflow_runs.some(r=>r.name===name&&r.head_sha===process.env.GITHUB_SHA&&r.event==='push'&&r.head_branch==='main'&&r.conclusion==='success'))throw Error('Release automation CI has not passed');}
  if(process.argv[2]==='verify'){
    const packaging=runs.workflow_runs.find(r=>r.name==='Packaging CI'&&r.head_sha===sha&&r.event==='push'&&r.head_branch===sourceBranch&&r.conclusion==='success');
    const foundation=runs.workflow_runs.find(r=>r.name==='Foundation CI'&&r.head_sha===sha&&r.event==='push'&&r.head_branch===sourceBranch&&r.conclusion==='success');
    fs.mkdirSync('artifacts',{recursive:true});fs.writeFileSync('artifacts/verified-ci-run.json',JSON.stringify({gitCommit:sha,packagingRunId:branchCi?.packaging??packaging.id,foundationRunId:branchCi?.foundation??foundation.id}));
    console.log('PASS: Private company repository and both exact-source trusted CI workflows verified.');return;
  }
  if(process.argv[2]!=='publish')throw Error('Unknown release operation');
  const evidence=path.join('artifacts','verified-ci');
  const evidenceFile=name=>{const files=fs.readdirSync(evidence,{recursive:true}).filter(f=>path.basename(f)===name);if(files.length!==1)throw Error('CI evidence missing or ambiguous');return path.join(evidence,files[0]);};
  const find=name=>JSON.parse(fs.readFileSync(evidenceFile(name)));
  const hasOpportunityAttachments=fs.readdirSync(path.join(sourceRoot,'src/backend/Intech.Sales/Migrations')).some(name=>name.endsWith('_OpportunityAttachments.Designer.cs'));
  const expectedTables=hasOpportunityAttachments ? 41 : 40;
  const rehearsal=find('phase101-packaged-smoke.json'),backup=find('phase101-packaged-backup-restore.json'),layers=find('phase101-layer-review.json'),rollback=find('phase101-rollback.json');
  if(rehearsal.status!=='PASS'||rehearsal.passed<55||rehearsal.failed!==0||backup.status!=='PASS'||backup.postgresTablesMatched!==expectedTables||!backup.archiveContentsMatched||backup.restoredS3ObjectsMatched<1||layers.status!=='PASS'||rollback.status!=='PASS')throw Error('Trusted CI evidence did not satisfy the release gate');
  let actualTests={backendUnit:165,postgresIntegration:114,frontendUnit:30,browser:26,totalRegression:335,failed:0,skipped:0,packagedChecks:rehearsal.passed};let stagingEvidence=null;
  if(version!=='v0.1.0-rc.1'){
    const backend=find('backend-evidence.json'),frontend=find('frontend-evidence.json');
    for(const report of [backend,frontend])if(report.status!=='PASS'||report.sourceCommit!==sha||report.suites.some(s=>s.failed!==0||s.skipped!==0||s.passed!==s.total))throw Error('Actual source regression evidence failed');
    const suites=[...backend.suites,...frontend.suites],count=name=>suites.find(s=>s.name===name)?.passed;
    actualTests={backendUnit:count('backendUnit'),postgresIntegration:count('postgresIntegration'),frontendUnit:count('frontendUnit'),browser:suites.filter(s=>s.name.endsWith('Browser')).reduce((n,s)=>n+s.passed,0),totalRegression:backend.totalUnique+frontend.totalUnique,failed:0,skipped:0,packagedChecks:rehearsal.passed};
    if(actualTests.totalRegression<337||actualTests.backendUnit<165||actualTests.postgresIntegration<114||actualTests.frontendUnit<32||actualTests.browser<26)throw Error('Regression inventory below preserved baseline');
    stagingEvidence=find('phase10-staging-smoke.json');const session=find('phase10-staging-session.json'),recovery=find('phase10-staging-recovery.json'),acceptance=find('phase10-staging-acceptance.json');
    if(stagingEvidence.status!=='PASS'||stagingEvidence.secureStaging!==true||session.status!=='PASS'||!session.routePreserved||!session.authoritativeRecovery||!session.unauthorizedRejected)throw Error('Secure Staging/session evidence missing');
    if(recovery.status!=='PASS'||recovery.restore.tablesMatched!==expectedTables||recovery.restore.restoredKeyDecryptsOriginalProof!==true)throw Error('Certificate-protected restore key recovery evidence missing');
    if(acceptance.status!=='PASS'||acceptance.rolesVerified!==5)throw Error('Staging role/Worker evidence missing');
    actualTests.stagingTlsChecks=stagingEvidence.passed;
  }
  const migrations={};
  for(const [module,directory]of [['core','src/backend/Intech.BuildingBlocks/Migrations'],['sales','src/backend/Intech.Sales/Migrations'],['notifications','src/backend/Intech.Notifications/Migrations']]){
    const ids=[];for(const file of fs.readdirSync(path.join(sourceRoot,directory)).filter(f=>f.endsWith('.cs')))
      for(const match of fs.readFileSync(path.join(sourceRoot,directory,file),'utf8').matchAll(/\[Migration\("([^"]+)"\)\]/g))ids.push(match[1]);
    if(ids.length===0||new Set(ids).size!==ids.length)throw Error('Invalid source migration inventory');
    migrations[module]=ids.sort();
  }
  let productionRuntimeEligible=false,productionRehearsal=false;
  if(version==='v0.1.0-rc.5'||branchDelivery){
    const rehearsal=find('production-rehearsal.json');
    if(rehearsal.status!=='PASS'||rehearsal.environment!=='Production'||rehearsal.disposable!==true||rehearsal.services!==7||rehearsal.businessRows!==0||rehearsal.anonymousStorageDenied!==true||rehearsal.temporaryObjectRemoved!==true||rehearsal.loopbackPort!==18080)throw Error('Production rehearsal evidence missing');
    if(branchDelivery && Object.entries(migrations).some(([module,ids])=>
      JSON.stringify(rehearsal.migrations?.[module])!==JSON.stringify(ids)))throw Error('Production rehearsal migration inventory mismatch');
    productionRehearsal=true;
    productionRuntimeEligible=!branchDelivery;
  }
  const images=[];
  for(const name of ['api','web','worker','maintenance']){
    const packageName='intech-'+name,ref='ghcr.io/intech-digital/'+packageName,source=ref+':'+sha;
    stage=packageName+'_existing';
    const existing=await api('/orgs/intech-digital/packages/container/'+packageName,true);
    if(existing)verifyPackage(existing,packageName);
    const versions=existing?await api('/orgs/intech-digital/packages/container/'+packageName+'/versions?per_page=100'):[];
    const digestFor=tag=>{const found=versions.filter(v=>v.metadata?.container?.tags.includes(tag));if(found.length>1)throw Error('Ambiguous immutable tag');return found[0]?.name??null;};
    const priorSha=digestFor(sha),priorRc=digestFor(version),decision=decideTags(priorSha,priorRc);
    const metadata=JSON.parse(run(['image','inspect',source,'--format','{{json .Config.Labels}}']));if(metadata['org.opencontainers.image.revision']!==sha||metadata['org.opencontainers.image.source']!=='https://github.com/'+repository)throw Error('Image provenance mismatch');
    let bundledId=null;
    if(useVerifiedBundle){
      stage=packageName+'_bundle_evidence';
      bundledId=run(['image','inspect',source,'--format','{{.Id}}']).trim();
      const layer=layers.images.find(image=>image.ref==='intech-local/'+packageName+':v0.1.0-rc.1');
      const scanName=packageName+'-vulnerabilities.json',sbomName=packageName+'-sbom.cdx.json';
      const scan=find(scanName);
      if(!/^sha256:[a-f0-9]{64}$/.test(bundledId)||layer?.id!==bundledId||scan.Metadata?.ImageID!==bundledId||metadata['org.opencontainers.image.version']!==version||
        (scan.Results||[]).some(result=>(result.Vulnerabilities||[]).some(v=>['HIGH','CRITICAL'].includes(v.Severity))))throw Error('Image does not match trusted scan and layer evidence');
      for(const name of [scanName,sbomName])fs.copyFileSync(evidenceFile(name),path.join('artifacts',name));
    }
    stage=packageName+'_sha_push';if(decision.pushSha)run(['push',source]);
    stage=packageName+'_access';const published=await api('/orgs/intech-digital/packages/container/'+packageName);const access=verifyPackage(published,packageName);
    const inspected=JSON.parse(run(['buildx','imagetools','inspect',source,'--format','{{json .Manifest}}']));if(!/^sha256:[a-f0-9]{64}$/.test(inspected.digest))throw Error('Missing registry digest');
    if(priorSha!==null&&priorSha!==inspected.digest)throw Error('Existing source tag changed');
    run(['pull',ref+'@'+inspected.digest]);
    const pulled=JSON.parse(run(['image','inspect',ref+'@'+inspected.digest,'--format','{{json .Config.Labels}}']));if(pulled['org.opencontainers.image.revision']!==sha||pulled['org.opencontainers.image.source']!=='https://github.com/'+repository)throw Error('Pulled immutable image provenance mismatch');
    if(bundledId&&run(['image','inspect',ref+'@'+inspected.digest,'--format','{{.Id}}']).trim()!==bundledId)throw Error('Registry image differs from tested image');
    if(!decision.pushSha){
      run(['tag',ref+'@'+inspected.digest,source]);
      stage=packageName+'_reused_image_scan';const scanned=cp.spawnSync(process.execPath,['tools/scan-images.cjs',source],{stdio:'inherit'});if(scanned.status!==0)throw Error('Existing immutable image scan failed');
    }
    if(decision.pushRc)run(['buildx','imagetools','create','--prefer-index=false','--tag',ref+':'+version,ref+'@'+inspected.digest]);
    const candidate=JSON.parse(run(['buildx','imagetools','inspect',ref+':'+version,'--format','{{json .Manifest}}']));if(candidate.digest!==inspected.digest)throw Error('Candidate tag digest mismatch');
    images.push({name:packageName,source,releaseCandidate:ref+':'+version,digest:inspected.digest,immutable:ref+'@'+inspected.digest,visibility:'private',pull:'PASS',access:{...access,sourceLabel:'https://github.com/'+repository,credential:'repository-scoped GITHUB_TOKEN'},sbom:packageName+'-sbom.cdx.json',scan:packageName+'-vulnerabilities.json'});
    console.log('PASS: '+packageName+' published Private and pulled by digest.');
    fs.writeFileSync('artifacts/release-progress.json',JSON.stringify({sourceCommit:sha,automationCommit:process.env.GITHUB_SHA,version,images},null,2));
  }
  const manifest={version,gitCommit:sha,releaseAutomationCommit:process.env.GITHUB_SHA,repository:'https://github.com/'+repository,productionReady:false,images,migrations,tests:actualTests,rehearsal:{backupRestoreTables:backup.postgresTablesMatched,restoredS3ObjectsMatched:backup.restoredS3ObjectsMatched,keyRingArchiveMatched:backup.archiveContentsMatched,rollback:rollback.scope,historicBinaryCompatibility:rollback.historicBinaryCompatibility,stagingTls:stagingEvidence!==null,sessionRecovery:stagingEvidence!==null},ci:['Foundation CI: PASS exact SHA','Packaging CI: PASS exact SHA'],configuration:'infrastructure/staging and infrastructure/release; approved private configuration and actual server acceptance required',limitations:['QA-05 directory pagination acceptance pending','QA-06/QA-07 P3 review open','Phase07 DEFERRED','Phase08/08.1 PARTIAL','Business UAT PENDING','Actual identities/files inactive/pending','External delivery NOT RUN','Server acceptance recorded separately from release CI','Phase11 NOT STARTED']};
  if(branchDelivery)manifest.rehearsal.productionIsolated=productionRehearsal;
  if(productionRuntimeEligible){
    const images={};
    for(const name of ['postgres','redis','storage']){
      const tag='intech-local/intech-'+name+':production-rc5-dependency';
      const id=run(['image','inspect',tag,'--format','{{.Id}}']).trim();
      if(!/^sha256:[a-f0-9]{64}$/.test(id))throw Error('Dependency image ID missing');
      images[name.toUpperCase()+'_IMAGE']={tag,id,scan:'intech-'+name+'-vulnerabilities.json',sbom:'intech-'+name+'-sbom.cdx.json'};
    }
    const archive='production-dependencies.tar.gz',hash=crypto.createHash('sha256');
    for await(const chunk of fs.createReadStream(path.join('artifacts',archive)))hash.update(chunk);
    manifest.productionRuntimeEligible=true;
    manifest.productionDependencies={archive,sha256:hash.digest('hex'),images};
  }
  fs.mkdirSync('artifacts',{recursive:true});fs.writeFileSync('artifacts/release-manifest.json',JSON.stringify(manifest,null,2));
})().catch(()=>{console.error('FAIL: trusted release failed at '+stage+'; no credentials emitted.');process.exitCode=1;});
