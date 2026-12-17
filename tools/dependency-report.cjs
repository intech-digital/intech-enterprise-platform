'use strict';
const fs=require('fs'),path=require('path');
const root=path.resolve(__dirname,'..');
const pkg=JSON.parse(fs.readFileSync(path.join(root,'src/frontend/enterprise-web/package.json'),'utf8'));
const lock=JSON.parse(fs.readFileSync(path.join(root,'src/frontend/enterprise-web/package-lock.json'),'utf8'));
let md='# Dependency baseline\n\nExact pins, generated from manifests/lockfile. NuGet transitive versions: each packages.lock.json.\n\n## Frontend direct\n\n| Package | Version | License |\n|---|---|---|\n';
for(const [name,version]of Object.entries({...pkg.dependencies,...pkg.devDependencies}).sort(([a],[b])=>a.localeCompare(b))) md+='| '+name+' | '+version+' | '+(lock.packages['node_modules/'+name]?.license||'REVIEW')+' |\n';
md+='\n## Backend direct\n\n| Package | Version |\n|---|---|\n';
const xml=fs.readFileSync(path.join(root,'Directory.Packages.props'),'utf8');
for(const m of xml.matchAll(/PackageVersion Include="([^"]+)" Version="([^"]+)"/g))md+='| '+m[1]+' | '+m[2]+' |\n';
md+='\nSelection: .NET 10/EF 10 with Npgsql 10; React 19, MUI 7, Vite 7, Vitest 4 and TypeScript 5.9 preserve compatible peer ranges. TypeScript 7 is outside typescript-eslint supported range. ESLint 10 replaces the deprecated 9.x line; jest-dom 6.9.1 avoids the withdrawn breaking 6.10.0 release. Node 24.22.1 satisfies recorded engines. Restore/build/test/audit validate this selected set, not every future patch.\n\nNode transitive license distribution and NuGet package license expressions are recorded in artifacts/license-inventory.json; review uncommon licenses before adding dependencies. MinIO is not installed: attempted versioned official images unavailable; its AGPL licensing and maintenance need review. Production storage provider remains undecided. No project license grant for INTECH code is inferred from dependency licenses.\n';
fs.mkdirSync(path.join(root,'docs/architecture'),{recursive:true});fs.writeFileSync(path.join(root,'docs/architecture/DEPENDENCIES.md'),md);
const licenseCounts={};for(const [p,v]of Object.entries(lock.packages))if(p){const l=v.license||'UNKNOWN';licenseCounts[l]=(licenseCounts[l]||0)+1;}
fs.mkdirSync(path.join(root,'artifacts'),{recursive:true});fs.writeFileSync(path.join(root,'artifacts/npm-license-counts.json'),JSON.stringify(licenseCounts,null,2));
console.log('Dependency documentation generated; license classes: '+Object.keys(licenseCounts).join(', '));
const nuget=[];const seen=new Set();
function walk(directory){for(const e of fs.readdirSync(directory,{withFileTypes:true})){if(['bin','obj','node_modules','.git','.local','artifacts'].includes(e.name))continue;const file=path.join(directory,e.name);if(e.isDirectory())walk(file);else if(e.name==='packages.lock.json'){
const data=JSON.parse(fs.readFileSync(file,'utf8'));for(const framework of Object.values(data.dependencies))for(const [id,p]of Object.entries(framework)){if(!p.resolved||seen.has(id+'/'+p.resolved))continue;seen.add(id+'/'+p.resolved);const nuspec=path.join(require('os').homedir(),'.nuget/packages',id.toLowerCase(),p.resolved,id.toLowerCase()+'.nuspec');const xml=fs.existsSync(nuspec)?fs.readFileSync(nuspec,'utf8'):'';nuget.push({id,version:p.resolved,license:xml.match(/<license[^>]*>([^<]+)<\/license>/)?.[1]||'REVIEW',licenseUrl:xml.match(/<licenseUrl>([^<]+)<\/licenseUrl>/)?.[1]});}
}}}
walk(path.join(root,'src/backend'));walk(path.join(root,'tests/backend'));
fs.writeFileSync(path.join(root,'artifacts/license-inventory.json'),JSON.stringify({npm:licenseCounts,nuget},null,2));
const review=nuget.filter(p=>p.license==='REVIEW');console.log('NuGet license expressions: '+nuget.length+' packages, '+review.length+' require URL/nuspec review.');
