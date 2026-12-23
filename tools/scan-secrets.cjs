'use strict';
const fs=require('fs'),cp=require('child_process'),path=require('path'),os=require('os');
const root=path.resolve(__dirname,'..');
const binary=process.env.GITLEAKS_BIN || path.join(root,'.local/tools/gitleaks/bin/gitleaks.exe');
if(!fs.existsSync(binary))throw Error('Pinned Local Gitleaks binary missing; see Local development documentation.');
const files=cp.execFileSync('git',['ls-files','--cached','--others','--exclude-standard','-z'],{cwd:root,encoding:'utf8'}).split('\0').filter(Boolean);
const temp=fs.mkdtempSync(path.join(os.tmpdir(),'intech-secret-scan-'));
try {
  for(const file of files){const src=path.join(root,file);if(!fs.statSync(src,{throwIfNoEntry:false})?.isFile())continue;const dest=path.join(temp,file);fs.mkdirSync(path.dirname(dest),{recursive:true});fs.copyFileSync(src,dest);}
  const result=cp.spawnSync(binary,['dir',temp,'--redact=100','--no-banner','--report-format','json','--report-path',path.join(root,'artifacts/gitleaks-source.json')],{encoding:'utf8',windowsHide:true});
  console.log(result.status===0?'PASS: Gitleaks 8.30.1 scanned publishable source, including untracked files.':'FAIL: Gitleaks scan; inspect redacted artifact privately.');
  process.exitCode=result.status===0?0:1;
} finally {
  const resolved=fs.realpathSync(temp),parent=fs.realpathSync(os.tmpdir());
  if(path.dirname(resolved)!==parent || !path.basename(resolved).startsWith('intech-secret-scan-'))throw Error('Unsafe temp cleanup refused');
  fs.rmSync(resolved,{recursive:true});
}
