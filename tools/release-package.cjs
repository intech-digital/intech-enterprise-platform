'use strict';
const fs=require('node:fs'),path=require('node:path'),cp=require('node:child_process'),crypto=require('node:crypto');
const root=path.resolve(__dirname,'..'),pointer=path.join(root,'.local/release-pointer.json');
function init(){
  if(fs.existsSync(pointer))return state();
  const instance=crypto.randomBytes(16).toString('hex'),directory=path.join(root,'.local/release',instance);
  fs.mkdirSync(directory,{recursive:true,mode:0o700});
  if(process.platform==='win32'){
    const literal=directory.replace(/'/g,"''");
    const script="$d='"+literal+"'; $sid=[System.Security.Principal.WindowsIdentity]::GetCurrent().User; $acl=New-Object System.Security.AccessControl.DirectorySecurity; $acl.SetAccessRuleProtection($true,$false); $rule=New-Object System.Security.AccessControl.FileSystemAccessRule($sid,'FullControl','ContainerInherit,ObjectInherit','None','Allow'); $acl.AddAccessRule($rule); [System.IO.Directory]::SetAccessControl($d,$acl)";
    if(cp.spawnSync('powershell.exe',['-NoProfile','-Command',script],{stdio:'ignore',windowsHide:true}).status!==0)throw Error('Private ACL failed');
  }
  const secret=()=>crypto.randomBytes(24).toString('hex'),pg=secret(),access=secret(),storage=secret();
  const write=(name,data)=>fs.writeFileSync(path.join(directory,name),data,{flag:'wx',mode:0o600});
  const members=JSON.parse(fs.readFileSync(path.join(root,'tests/fixtures/sales.synthetic.json'))).docs['cfg/staff'].members;
  write('seed.json',JSON.stringify(members.map(u=>({username:u.username,password:secret(),changedPassword:secret()}))));
  write('postgres-password',pg);write('storage-access',access);write('storage-secret',storage);
  write('config.json',JSON.stringify({Packaging:{Instance:instance,Synthetic:true},ConnectionStrings:{Postgres:'Host=intech-postgres;Database=intech_package_'+instance+';Username=intech;Password='+pg},Redis:{Enabled:true,Host:'intech-redis',Port:6379},Storage:{Enabled:true,RuntimeVerified:true,Endpoint:'http://intech-storage:9000',Bucket:'intech-package-'+instance,AccessKey:access,SecretKey:storage},DataProtection:{Path:'/var/intech/keys/core'},Reporting:{Transport:'SyntheticFake',WorkerEnabled:true},Notifications:{Transport:'SyntheticFake',WorkerEnabled:true,KeyRingPath:'/var/intech/keys/notifications'},AllowedHosts:'localhost;127.0.0.1'}));
  if(process.platform==='linux'){
    // Compose file secrets retain host ownership. Keep operator group read access inside its 0700 directory.
    for(const [name,uid]of [['config.json',1654],['seed.json',1654],['postgres-password',70],['storage-access',10001],['storage-secret',10001]]){
      const target=path.join(directory,name),gid=process.getgid();
      if(process.getuid()===0){fs.chownSync(target,uid,gid);fs.chmodSync(target,0o440);}
      else for(const args of [['chown',uid+':'+gid,target],['chmod','0440',target]])
        if(cp.spawnSync('sudo',['-n',...args],{stdio:'ignore'}).status!==0)throw Error('Private synthetic secret UID mapping requires operator provisioning');
    }
  }
  fs.writeFileSync(pointer,JSON.stringify({synthetic:true,instance,directory,project:'intech-package-'+instance}),{flag:'wx',mode:0o600});
  console.log('PASS: new private synthetic packaging instance created; no credentials emitted.');return state();
}
function state(){
  const s=JSON.parse(fs.readFileSync(pointer,'utf8'));
  if(!s.synthetic||!/^[a-f0-9]{32}$/.test(s.instance)||s.project!=='intech-package-'+s.instance||path.resolve(s.directory)!==path.join(root,'.local/release',s.instance))throw Error('Unverified release target');return s;
}
function compose(args,options={}){
  const s=state(),env={...process.env,INSTANCE:s.instance,SECRET_DIR:s.directory.replace(/\\/g,'/')};
  const result=cp.spawnSync('docker',['compose','--project-name',s.project,'-f',path.join(root,'infrastructure/release/compose.yaml'),...args],{cwd:root,env,windowsHide:true,stdio:'inherit',...options});
  if(result.status!==0)throw Error('Compose operation failed');return result;
}
if(require.main===module)(async()=>{
  const command=process.argv[2];
  if(command==='init')init();
  else if(command==='validate')compose(['config','--quiet']);
  else if(command==='build')compose(['--profile','maintenance','build',...process.argv.slice(3)]);
  else if(command==='dependencies')compose(['up','-d','--wait','--wait-timeout','120','intech-postgres','intech-redis','intech-storage']);
  else if(['migrate','seed','status','storage-smoke','storage-fingerprint'].includes(command))compose(['run','--rm','--no-deps','maintenance',command]);
  else if(command==='start')compose(['up','-d','--wait','--wait-timeout','180']);
  else if(command==='stop')compose(['stop','--timeout','30']);
  else if(command==='ps')compose(['ps']);
  else if(command==='restart'){
    const service=process.argv[3];if(!['intech-api','intech-worker','intech-web','intech-storage','intech-nginx'].includes(service))throw Error('Unverified service');compose(['restart',service]);
  }else throw Error('Usage: init|validate|build|dependencies|migrate|seed|status|storage-smoke|start|stop|ps|restart <service>');
})().catch(()=>{console.error('FAIL: packaging command failed safely; inspect only owned synthetic resources.');process.exitCode=1;});
module.exports={root,state,compose};
