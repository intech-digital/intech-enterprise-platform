'use strict';
const fs = require('fs'), cp = require('child_process');
const files = cp.execFileSync('git', ['ls-files','--cached','--others','--exclude-standard','-z'], {encoding:'utf8'}).split('\0').filter(Boolean);
let errors = 0;
const patterns = [ ['private-key', /-----BEGIN [A-Z ]*PRIVATE KEY-----/], ['provider-token', /\b(?:sk-ant-|gh[pousr]_|github_pat_)[A-Za-z0-9_-]{16,}/], ['jwt', /\beyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+/] ];
for (const f of files) {
  if (/(^|\/)(\.local|artifacts|node_modules|bin|obj)(\/|$)/.test(f) || (/\.env/.test(f) && f!=='.env.example') || f.endsWith('appsettings.Local.json')) { console.error('FAIL excluded path: '+f); errors++; continue; }
  if (!fs.existsSync(f) || !fs.statSync(f).isFile()) continue;
  const lines=fs.readFileSync(f,'utf8').split('\n');
  if(f.endsWith('.md')){
    try{new TextDecoder('utf-8',{fatal:true}).decode(fs.readFileSync(f));}catch{console.error('FAIL '+f+' invalid UTF-8');errors++;}
    for(const [i,line]of lines.entries())if(line.includes('\ufffd')||(/[A-Za-z\u00c0-\u1eff]\?[A-Za-z\u00c0-\u1eff?]/.test(line)&&!/[\/][^\s`]*\?[\w-]+=/.test(line))){console.error('FAIL '+f+':'+(i+1)+' suspected lost documentation characters');errors++;}
  }
  for(const [i,line] of lines.entries())for(const [kind,pattern]of patterns)if(pattern.test(line)){console.error('FAIL '+f+':'+(i+1)+' '+kind);errors++;}
}
for(const f of ['.local/compose.env','src/backend/Intech.Api/appsettings.Local.json','artifacts/test.json']) {
  const ignored = cp.spawnSync('git',['check-ignore','--no-index','-q',f]);
  if(ignored.status!==0){console.error('FAIL ignore guard');errors++;}
}
console.log(errors ? 'FAIL: repository safety checks' : 'PASS: source paths, token patterns and ignore guards ('+files.length+' files).');
process.exitCode=errors?1:0;
