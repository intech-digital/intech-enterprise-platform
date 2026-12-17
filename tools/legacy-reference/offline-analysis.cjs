'use strict';
// Explicit offline formula oracle: source records arrive only through a private pipe and never reach disk/network.
const fs=require('node:fs');
const deny=()=>{throw Error('offline_network_denied');};global.fetch=deny;
for(const name of ['node:http','node:https','node:net','node:tls','node:dns']){const module=require(name);for(const key of ['request','get','connect','createConnection','lookup','resolve'])if(key in module)module[key]=deny;}
const Legacy=require('./mailtpl.cjs');let input='';
process.stdin.setEncoding('utf8');process.stdin.on('data',part=>{input+=part;if(Buffer.byteLength(input)>20*1024*1024)process.exit(2);});
process.stdin.on('end',()=>{try{const p=JSON.parse(input),RealDate=Date;global.Date=class extends RealDate{constructor(...v){super(...(v.length?v:[p.referenceUtc]));}static now(){return RealDate.parse(p.referenceUtc);}};
  const result=p.jobs.map(job=>({key:job.key,sales:Legacy.salesStats(job.deals,p.targets,p.names,job.date),team:Legacy.teamStats(job.deals,p.targets,p.names,p.config,job.date),issues:job.deals.map(d=>({id:d._migrationRef,categories:Legacy.issues(d,p.config,job.date).map(i=>i[0])}))}));
  process.stdout.write(JSON.stringify({formulaSourceSha256:require('node:crypto').createHash('sha256').update(fs.readFileSync(require.resolve('./mailtpl.cjs'))).digest('hex'),result}));
}catch{process.stderr.write('offline_analysis_failed');process.exitCode=2;}});
