'use strict';
const cp=require('node:child_process'),fs=require('node:fs'),path=require('node:path');
const root=path.resolve(__dirname,'..'),out=path.join(root,'artifacts');fs.mkdirSync(out,{recursive:true});
const scanner='aquasec/trivy:0.77.0@sha256:6c905f47039ccead7e05e9c452b9a880e02d5a410d7eb6b70fa71fd9f7f54a36';
const refs=process.argv.slice(2).length?process.argv.slice(2):[...['api','web','worker','maintenance'].map(n=>'intech-local/intech-'+n+':v0.1.0-rc.1'),'intech-local/intech-storage:rustfs1.0.7-patched','intech-local/intech-postgres:17.12-patched','intech-local/intech-redis:7.4.12-patched'];
const report=[];
for(const [index,ref]of refs.entries()){
  if(!/^(intech-local\/intech-[a-z-]+:[a-z0-9.-]+|ghcr\.io\/intech-digital\/intech-[a-z-]+:[a-z0-9.-]+)$/.test(ref))throw Error('Unverified scan target');
  const name=ref.split('/').pop().split(':')[0],common=['run','--rm','--mount','type=bind,source=/var/run/docker.sock,target=/var/run/docker.sock,readonly','--mount','type=bind,source='+out+',target=/out','--mount','type=volume,source=intech-phase101-trivy-cache,target=/root/.cache/',scanner,'image','--quiet'];
  for(const [format,suffix]of [['json','vulnerabilities.json'],['cyclonedx','sbom.cdx.json']]){
    const result=cp.spawnSync('docker',[...common,'--scanners','vuln','--format',format,'--output','/out/'+name+'-'+suffix,ref],{cwd:root,stdio:'inherit',windowsHide:true});
    if(result.status!==0)throw Error('Image scan failed');
  }
  const scan=JSON.parse(fs.readFileSync(path.join(out,name+'-vulnerabilities.json'))),v=(scan.Results||[]).flatMap(r=>r.Vulnerabilities||[]),counts={};for(const item of v)counts[item.Severity]=(counts[item.Severity]||0)+1;
  report.push({ref,counts,sbom:name+'-sbom.cdx.json',report:name+'-vulnerabilities.json'});console.log(JSON.stringify(report[index]));
}
const summaryFile=path.join(out,'phase101-container-scan-summary.json');
const previous=fs.existsSync(summaryFile)?JSON.parse(fs.readFileSync(summaryFile)).images:[];
fs.writeFileSync(summaryFile,JSON.stringify({scanner,checkedAt:new Date().toISOString(),images:[...previous.filter(p=>!report.some(r=>r.ref===p.ref)),...report]},null,2));
if(report.some(r=>(r.counts.HIGH||0)+(r.counts.CRITICAL||0)>0))process.exitCode=1;
