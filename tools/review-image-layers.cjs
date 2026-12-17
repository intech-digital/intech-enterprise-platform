'use strict';
const fs=require('node:fs'),path=require('node:path'),cp=require('node:child_process'),zlib=require('node:zlib'),r=require('./release-package.cjs');
const out=path.join(r.root,'artifacts/phase101-images.tar'),refs=['api','web','worker','maintenance'].map(n=>'intech-local/intech-'+n+':v0.1.0-rc.1');
function entries(bytes){const rows=[];for(let offset=0;offset+512<=bytes.length;){const h=bytes.subarray(offset,offset+512);if(h.every(b=>b===0))break;const name=h.subarray(0,100).toString().split('\0')[0],size=parseInt(h.subarray(124,136).toString().replace(/\0/g,'').trim()||'0',8);if(!Number.isSafeInteger(size)||size<0||offset+512+size>bytes.length)throw Error('Invalid layer archive');rows.push({name,body:bytes.subarray(offset+512,offset+512+size),type:h[156]});offset+=512+Math.ceil(size/512)*512;}return rows;}
try{
  if(cp.spawnSync('docker',['save','-o',out,...refs],{stdio:'ignore',windowsHide:true}).status!==0)throw Error('Image export failed');
  const s=r.state(),config=JSON.parse(fs.readFileSync(path.join(s.directory,'config.json'))),accounts=JSON.parse(fs.readFileSync(path.join(s.directory,'seed.json')));
  const values=[config.ConnectionStrings.Postgres,config.Storage.AccessKey,config.Storage.SecretKey,...accounts.flatMap(a=>[a.password,a.changedPassword])].map(v=>Buffer.from(v));
  let layers=0,files=0;
  for(const entry of entries(fs.readFileSync(out))){
    let bytes=entry.body;
    if(bytes[0]===31&&bytes[1]===139)bytes=zlib.gunzipSync(bytes);
    else if(!entry.name.endsWith('/layer.tar')&&bytes.subarray(257,262).toString()!=='ustar')continue;
    layers++;
    for(const file of entries(bytes)){
      files++;
      if(file.name.startsWith('app/')&&/(^|\/)(\.local|\.private|TestResults|node_modules)(\/|$)|appsettings\.(Local|Packaging|Staging|Production)\.json|\.dump$/.test(file.name))throw Error('Private application layer path');
      if(values.some(v=>file.body.includes(v)))throw Error('Private synthetic runtime value in image layer');
    }
  }
  if(layers<4)throw Error('Incomplete image layer inspection');
  const images=refs.map(ref=>{const metadata=JSON.parse(cp.execFileSync('docker',['image','inspect',ref,'--format','{{json .}}'],{encoding:'utf8',maxBuffer:16*1024*1024}));if(!metadata.Config.User||metadata.Config.User==='0:0')throw Error('Root app runtime');return {ref,id:metadata.Id,bytes:metadata.Size,user:metadata.Config.User,architecture:metadata.Architecture,os:metadata.Os};});
  fs.writeFileSync(path.join(r.root,'artifacts/phase101-layer-review.json'),JSON.stringify({status:'PASS',layers,files,privateValuesFound:0,images},null,2));
  console.log('PASS: '+layers+' exported layers inspected; '+files+' entries, no runtime private values, four non-root images.');
}catch{console.error('FAIL: image/layer inspection failed safely; no private values emitted.');process.exitCode=1;}
finally{if(fs.existsSync(out))fs.unlinkSync(out);}
