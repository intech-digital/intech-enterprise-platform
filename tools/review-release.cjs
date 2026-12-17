'use strict';
const cp=require('node:child_process'),fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto');
const root=path.resolve(__dirname,'..'),mode=process.argv[2];
function forbidden(p){return /(^|\/)(\.local|\.private|\.data|\.vercel|artifacts|node_modules|bin|obj|test-results|TestResults)(\/|$)/i.test(p)||/(^|\/)\.env(?!\.example$)/.test(p)||/appsettings\.(Local|Packaging|Staging|Production)\.json$|\.(dump|backup|pfx|p12|har|trace)$/.test(p);}
function reviewIndex(){
  const files=cp.execFileSync('git',['diff','--cached','--name-only','-z'],{encoding:'utf8'}).split('\0').filter(Boolean);
  if(!files.length)throw Error('Empty staged review');
  if(files.some(forbidden))throw Error('Protected index path');
  for(const name of files.filter(f=>f.startsWith('tests/fixtures/'))){
    if(!['business.synthetic.json','sales-kpi.golden.json','sales.synthetic.json','scrypt.synthetic.json'].includes(path.basename(name)))throw Error('Unreviewed fixture');
    const staged=JSON.parse(cp.execFileSync('git',['show',':'+name],{encoding:'utf8'}));
    const original=JSON.parse(fs.readFileSync(path.join(root,'.local/phase101-preserved',name),'utf8'));
    if(JSON.stringify(staged)!==JSON.stringify(original))throw Error('Preserved fixture changed');
  }
  const diff=cp.execFileSync('git',['diff','--cached','--binary'],{maxBuffer:64*1024*1024});
  const binary=process.env.GITLEAKS_BIN||path.join(root,'.local/tools/gitleaks/bin/gitleaks.exe');
  const scan=cp.spawnSync(binary,['stdin','--redact=100','--no-banner','--report-format','json','--report-path',path.join(root,'artifacts/phase101-staged-gitleaks.json')],{input:diff,stdio:['pipe','pipe','pipe']});
  if(scan.status!==0)throw Error('Staged secret scan failed');
  fs.writeFileSync(path.join(root,'artifacts/phase101-staged-review.json'),JSON.stringify({status:'PASS',files:files.length,diffSha256:crypto.createHash('sha256').update(diff).digest('hex'),protectedPaths:0},null,2));
  console.log('PASS: actual staged paths, preserved fixtures and staged Gitleaks; '+files.length+' files.');
}
function reviewContext(){
  const directory=path.join(root,'artifacts/phase101-build-context-final/context'),files=[];
  function walk(d){for(const e of fs.readdirSync(d,{withFileTypes:true})){const p=path.join(d,e.name);if(e.isDirectory())walk(p);else files.push(path.relative(directory,p).replace(/\\/g,'/'));}}walk(directory);
  if(files.some(forbidden)||files.some(f=>f.startsWith('tests/')&&f!=='tests/fixtures/sales.synthetic.json'))throw Error('Unsafe build context');
  fs.writeFileSync(path.join(root,'artifacts/phase101-context-review.json'),JSON.stringify({status:'PASS',files:files.length,bytes:files.reduce((n,f)=>n+fs.statSync(path.join(directory,f)).size,0),paths:files.sort()},null,2));
  console.log('PASS: actual exported Docker context; '+files.length+' allowlisted build files, no private paths.');
}
try{if(mode==='index')reviewIndex();else if(mode==='context')reviewContext();else throw Error('Use index|context');}catch{console.error('FAIL: release review refused; inspect protected artifacts locally.');process.exitCode=1;}
