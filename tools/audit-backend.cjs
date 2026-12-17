'use strict';
const fs=require('fs'),cp=require('child_process');
const report=cp.execFileSync('dotnet',['list','Intech.slnx','package','--vulnerable','--include-transitive','--format','json'],{encoding:'utf8',maxBuffer:10*1024*1024});
fs.mkdirSync('artifacts',{recursive:true});fs.writeFileSync('artifacts/nuget-audit.json',report);
require('./check-nuget-audit.cjs');
