'use strict';
// Called only by the protected, manually dispatched release workflow after both CI workflows succeed.
const fs=require('node:fs'),cp=require('node:child_process'),path=require('node:path');
const repository='intech-digital/intech-enterprise-platform',version=process.env.RELEASE_VERSION,sha=process.env.GITHUB_SHA;
async function api(route,optional=false){const r=await fetch('https://api.github.com'+route,{headers:{Authorization:'Bearer '+process.env.GH_TOKEN,Accept:'application/vnd.github+json','X-GitHub-Api-Version':'2022-11-28'}});if(optional&&r.status===404)return null;if(!r.ok)throw Error('GitHub verification failed');return r.json();}
function run(args){const r=cp.spawnSync('docker',args,{encoding:'utf8',windowsHide:true,maxBuffer:32*1024*1024});if(r.status!==0)throw Error('Registry operation failed');return r.stdout;}
(async()=>{
  if(process.env.GITHUB_ACTIONS!=='true'||process.env.GITHUB_REF!=='refs/heads/main'||process.env.GITHUB_REPOSITORY!==repository||version!=='v0.1.0-rc.1'||!/^[a-f0-9]{40}$/.test(sha||''))throw Error('Untrusted release context');
  const repo=await api('/repos/'+repository);if(repo.private!==true||repo.full_name!==repository)throw Error('Repository visibility mismatch');
  const runs=await api('/repos/'+repository+'/actions/runs?head_sha='+sha+'&per_page=100');
  for(const name of ['Foundation CI','Packaging CI'])if(!runs.workflow_runs.some(r=>r.name===name&&r.head_sha===sha&&r.event==='push'&&r.head_branch==='main'&&r.status==='completed'&&r.conclusion==='success'))throw Error('Required exact-source CI is not successful');
  if(process.argv[2]==='verify'){console.log('PASS: Private company repository and both exact-source trusted CI workflows verified.');return;}
  if(process.argv[2]!=='publish')throw Error('Unknown release operation');
  const images=[];
  for(const name of ['api','web','worker','maintenance']){
    const packageName='intech-'+name,ref='ghcr.io/intech-digital/'+packageName,source=ref+':'+sha;
    const existing=await api('/orgs/intech-digital/packages/container/'+packageName,true);
    if(existing&&existing.visibility!=='private')throw Error('Package is not Private');
    if(existing){const versions=await api('/orgs/intech-digital/packages/container/'+packageName+'/versions?per_page=100');if(versions.some(v=>v.metadata?.container?.tags.some(t=>t===sha||t===version)))throw Error('Immutable release tags already exist; inspect before retry');}
    const metadata=JSON.parse(run(['image','inspect',source,'--format','{{json .Config.Labels}}']));if(metadata['org.opencontainers.image.revision']!==sha||metadata['org.opencontainers.image.source']!=='https://github.com/'+repository)throw Error('Image provenance mismatch');
    run(['push',source]);
    const published=await api('/orgs/intech-digital/packages/container/'+packageName);if(published.visibility!=='private'||published.repository?.full_name!==repository)throw Error('Published package access mismatch');
    run(['tag',source,ref+':'+version]);run(['push',ref+':'+version]);
    const inspected=JSON.parse(run(['buildx','imagetools','inspect',source,'--format','{{json .Manifest}}']));if(!/^sha256:[a-f0-9]{64}$/.test(inspected.digest))throw Error('Missing registry digest');
    run(['pull',ref+'@'+inspected.digest]);
    images.push({name:packageName,source,releaseCandidate:ref+':'+version,digest:inspected.digest,immutable:ref+'@'+inspected.digest,visibility:'private',pull:'PASS',sbom:packageName+'-sbom.cdx.json',scan:packageName+'-vulnerabilities.json'});
    console.log('PASS: '+packageName+' published Private and pulled by digest.');
  }
  const migrations={};
  for(const [module,directory,count]of [['core','src/backend/Intech.BuildingBlocks/Migrations',6],['sales','src/backend/Intech.Sales/Migrations',6],['notifications','src/backend/Intech.Notifications/Migrations',1]]){
    const ids=new Set();for(const file of fs.readdirSync(directory).filter(f=>f.endsWith('.cs')))
      for(const match of fs.readFileSync(path.join(directory,file),'utf8').matchAll(/\[Migration\("([^"]+)"\)\]/g))ids.add(match[1]);
    migrations[module]=[...ids].sort();if(ids.size!==count)throw Error('Migration inventory mismatch');
  }
  const manifest={version,gitCommit:sha,repository:'https://github.com/'+repository,productionReady:false,images,migrations,ci:['Foundation CI: PASS exact SHA','Packaging CI: PASS exact SHA'],configuration:'infrastructure/release/config.template.json; private values and infrastructure acceptance required',limitations:['QA-05 directory pagination acceptance pending','QA-06/QA-07 P3 review open','Phase07 DEFERRED','Phase08/08.1 PARTIAL','Business UAT PENDING','Actual identities/files inactive/pending','External delivery NOT RUN','Phase10.2 awaiting infrastructure','Phase11 NOT STARTED']};
  fs.mkdirSync('artifacts',{recursive:true});fs.writeFileSync('artifacts/release-manifest.json',JSON.stringify(manifest,null,2));
})().catch(()=>{console.error('FAIL: trusted release verification or publication failed; no credentials emitted.');process.exitCode=1;});
