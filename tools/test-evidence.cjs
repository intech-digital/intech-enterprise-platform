'use strict';
const fs=require('node:fs'),p=require('node:path');
const mode=process.argv[2],root=p.resolve(__dirname,'..'),output=p.join(root,'artifacts');
function demand(value){if(!value)throw Error('Complete successful unique-test evidence required');}
function json(name){return JSON.parse(fs.readFileSync(p.join(output,name),'utf8'));}
function summary(name,passed,total,failed=0,skipped=0){demand(Number.isInteger(passed)&&passed>0&&passed===total&&failed===0&&skipped===0);return {name,passed,total,failed,skipped};}
try{
 let suites=[];
 if(mode==='backend'){
  const directory=p.join(output,'backend-test-results'),files=fs.readdirSync(directory).filter(x=>x.endsWith('.trx'));
  demand(files.length===2);
  for(const file of files){const xml=fs.readFileSync(p.join(directory,file),'utf8'),match=xml.match(/<Counters\s+([^>]+)\/?\s*>/);demand(match);const counts=Object.fromEntries([...match[1].matchAll(/(\w+)="(\d+)"/g)].map(x=>[x[1],Number(x[2])])),name=xml.includes('Intech.UnitTests.dll')?'backendUnit':xml.includes('Intech.IntegrationTests.dll')?'postgresIntegration':null;
   demand(name&&['failed','error','timeout','aborted','inconclusive','notRunnable','notExecuted','pending'].every(k=>(counts[k]||0)===0));suites.push(summary(name,counts.passed,counts.total,counts.failed,counts.notExecuted));}
  demand(new Set(suites.map(x=>x.name)).size===2&&suites.find(x=>x.name==='backendUnit').passed>=165&&suites.find(x=>x.name==='postgresIntegration').passed>=114);
 }else if(mode==='frontend'){
  const unit=json('frontend-unit.json');demand(unit.success===true);suites.push(summary('frontendUnit',unit.numPassedTests,unit.numTotalTests,unit.numFailedTests,unit.numPendingTests));
  for(const name of ['shell','core','sales']){const report=json(name+'-browser.json'),stats=report.stats;demand(!(report.errors||[]).length);suites.push(summary(name+'Browser',stats.expected,stats.expected+stats.unexpected+stats.skipped+stats.flaky,stats.unexpected+stats.flaky,stats.skipped));}
  demand(suites.find(x=>x.name==='frontendUnit').passed>=32&&suites.filter(x=>x.name.endsWith('Browser')).reduce((n,x)=>n+x.passed,0)>=26);
 }else throw Error('Use backend or frontend');
 fs.writeFileSync(p.join(output,mode+'-evidence.json'),JSON.stringify({status:'PASS',sourceCommit:process.env.GITHUB_SHA||null,suites,totalUnique:suites.reduce((n,x)=>n+x.passed,0)},null,2));console.log('PASS: sanitized '+mode+' evidence from actual successful test reports.');
}catch{console.error('FAIL: test evidence missing, ambiguous or not fully successful.');process.exitCode=1;}
