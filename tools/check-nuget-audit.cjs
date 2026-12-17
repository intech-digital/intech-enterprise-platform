'use strict';
const fs=require('fs');
const bytes=fs.readFileSync('artifacts/nuget-audit.json');
const report=JSON.parse(bytes.toString(bytes[0]===255 && bytes[1]===254?'utf16le':'utf8').replace(/^\uFEFF/,''));
if(!Array.isArray(report.projects))throw Error('NuGet audit report missing projects.');
let count=0;
for(const p of report.projects)for(const f of p.frameworks||[])for(const pkg of [...(f.topLevelPackages||[]),...(f.transitivePackages||[])])count+=(pkg.vulnerabilities||[]).length;
if((report.logs||[]).some(l=>l.level==='error'))throw Error('NuGet audit source error.');
console.log(count?'FAIL: NuGet vulnerabilities: '+count:'PASS: NuGet audit reports no vulnerable packages.');process.exitCode=count?1:0;
