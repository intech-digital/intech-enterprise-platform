'use strict';
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto'),cp=require('node:child_process');
const root=path.resolve(__dirname,'..'),legacy='C:/Intech_2026/Module_Kinh Doanh/Quan-ly-kinh-doanh',baseline=JSON.parse(fs.readFileSync(path.join(root,'.local/phase101-preservation.json'),'utf8'));
const hash=p=>crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex');let missing=0,changed=0,migrations=0,fixtures=0;
for(const [file,digest]of Object.entries(baseline.hashes)){
  const target=path.join(root,file);if(!fs.existsSync(target)){missing++;continue;}const equal=hash(target)===digest;if(!equal)changed++;
  if((file.includes('/Migrations/')||file.includes('/ApplicationMigrations/'))){migrations++;if(!equal)throw Error('Previous applied migration or model snapshot changed');}
  if(file.startsWith('tests/fixtures/')){fixtures++;if(!equal)throw Error('Baseline fixture changed');}
}
if(missing)throw Error('Preserved file missing');for(const [file,digest]of Object.entries(baseline.legacy))if(hash(path.join(legacy,file))!==digest)throw Error('Legacy changed');
const status=cp.execFileSync('git',['status','--porcelain','--untracked-files=all'],{cwd:legacy,encoding:'utf8',windowsHide:true});if(status!==baseline.legacyStatus)throw Error('Legacy status changed');
for(const [file,digest]of Object.entries(baseline.privateConfigurationHashes))if(hash(path.join(root,file))!==digest)throw Error('Existing private configuration changed');
const report={verifiedAt:new Date().toISOString(),originalFilesPresent:Object.keys(baseline.hashes).length,authorizedExistingFilesChanged:changed,oldMigrationAndSnapshotFilesIdentical:migrations,fixturesByteIdentical:fixtures,legacyHashesIdentical:Object.keys(baseline.legacy).length,legacyGitStatusUnchanged:true,privateConfigurationsUnchanged:true};
fs.writeFileSync(path.join(root,'artifacts/phase101-preservation.json'),JSON.stringify(report,null,2));console.log('PASS: '+JSON.stringify(report));
