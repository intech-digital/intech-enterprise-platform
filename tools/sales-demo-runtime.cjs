'use strict';
const fs=require('node:fs'),path=require('node:path'),cp=require('node:child_process'),crypto=require('node:crypto');
const root=path.resolve(__dirname,'..');
const procurementStorage = require('./procurement-demo-storage.cjs');
const procurementAccounts = require('../tests/fixtures/procurement-demo-accounts.json');
const demoPorts=Object.freeze([5182,5183]);
const image='postgres:17.9-alpine@sha256:c7526c0f6c3f30260a563d7bcf8ad778effac59a44f8ffa86678c35418338609';
const docker=args=>cp.execFileSync('docker',args,{encoding:'utf8',windowsHide:true,stdio:['ignore','pipe','pipe']});
const shellEnv=()=>{const env={};for(const k of ['PATH','Path','SystemRoot','SYSTEMROOT','WINDIR','TEMP','TMP','DOTNET_ROOT'])if(process.env[k])env[k]=process.env[k];return env;};
class DemoDockerError extends Error {}

function requireLinuxDocker() {
  const result = cp.spawnSync('docker', ['version', '--format', '{{.Server.Os}}'], {
    encoding: 'utf8',
    stdio: ['ignore', 'pipe', 'ignore'],
    timeout: 10000,
    windowsHide: true,
  });
  if (result.error?.code === 'ENOENT') {
    throw new DemoDockerError('Không tìm thấy lệnh docker trong PATH.');
  }
  if (result.status !== 0) {
    throw new DemoDockerError('Docker Engine chưa sẵn sàng. Khởi động Docker rồi kiểm tra bằng docker version.');
  }
  if (result.stdout.trim() !== 'linux') {
    throw new DemoDockerError('Demo yêu cầu Docker Engine chạy Linux containers.');
  }
}

function requireLocalDocker() {
  const endpoint = !process.env.DOCKER_CONTEXT && process.env.DOCKER_HOST ||
    docker(['context', 'inspect', '--format', '{{.Endpoints.docker.Host}}']);
  if (!/^(unix:\/\/\/|npipe:\/\/\/\/\.\/pipe\/)/i.test(endpoint)) throw new DemoDockerError('Demo yêu cầu Docker Engine trên máy local.');
}

function privateDirectory(directory){
  const relative=path.relative(path.join(root,'.local'),directory);
  if(relative!=='demo'&&!/^sales-e2e-[a-f0-9]{32}$/.test(relative))throw Error('Unverified private directory');
  fs.mkdirSync(directory,{recursive:true,mode:0o700});
  if(process.platform!=='win32')fs.chmodSync(directory,0o700);
  if(process.platform==='win32'){
    const literal=directory.replace(/'/g,"''");
    const script="$d='"+literal+"'; $sid=[Security.Principal.WindowsIdentity]::GetCurrent().User; $acl=[Security.AccessControl.DirectorySecurity]::new(); $acl.SetAccessRuleProtection($true,$false); foreach($s in @($sid.Value,'S-1-5-18','S-1-5-32-544')) {$r=[Security.AccessControl.FileSystemAccessRule]::new([Security.Principal.SecurityIdentifier]::new($s),'FullControl','ContainerInherit,ObjectInherit','None','Allow'); $acl.SetAccessRule($r)}; [IO.Directory]::SetAccessControl($d,$acl)";
    const result=cp.spawnSync('powershell.exe',['-NoProfile','-Command',script],{stdio:'ignore',windowsHide:true});if(result.status!==0)throw Error('Private directory ACL could not be secured');
  }
}
function manifest(file,test,secure=true){
  if(secure)privateDirectory(path.dirname(file));
  if(fs.existsSync(file)){const m=JSON.parse(fs.readFileSync(file,'utf8'));verify(m,test);return m;}
  const suffix=crypto.randomBytes(16).toString('hex'),database='intech_'+(test?'test':'demo')+'_'+suffix,name='intech-sales-'+(test?'e2e':'demo')+'-'+suffix;
  const fixturePath=path.join(root,'tests/fixtures/sales.synthetic.json');const fixture=JSON.parse(fs.readFileSync(fixturePath,'utf8'));const accounts=fixture.docs['cfg/staff'].members.map(u=>({username:u.username,password:crypto.randomBytes(24).toString('base64url'),changedPassword:crypto.randomBytes(24).toString('base64url')}));
  const m={synthetic:true,database,container:name,volume:test?null:'intech-sales-demo-pg-'+suffix,dbPort:null,apiPort:test?5184:demoPorts[0],webPort:test?5185:demoPorts[1],fixturePath,accounts,connectionString:'',dbSecret:crypto.randomBytes(24).toString('hex')};
  fs.mkdirSync(path.dirname(file),{recursive:true});fs.writeFileSync(file,JSON.stringify(m,null,2),{flag:'wx',mode:0o600});return m;
}
function verify(m,test){if(!m.synthetic||!new RegExp('^intech_'+(test?'test':'demo')+'_[a-f0-9]{32}$').test(m.database)||m.container!=='intech-sales-'+(test?'e2e':'demo')+'-'+m.database.split('_').pop()||m.volume!==(test?null:demoVolume(m))||m.apiPort!==(test?5184:demoPorts[0])||m.webPort!==(test?5185:demoPorts[1]))throw Error('Unverified Demo manifest');}
function inspect(m){try{return JSON.parse(docker(['inspect','--format','{{json .}}',m.container]));}catch{return null;}}
function ownership(m,i){if(!i||i.Name!=='/'+m.container||i.Config.Labels['com.intech.synthetic.database']!==m.database||i.Config.Labels['com.intech.synthetic.profile']!==(m.volume?'demo':'test'))throw Error('Unverified container ownership');}
const demoVolume = m => 'intech-sales-demo-pg-' + m.database.slice('intech_demo_'.length);
const postgresData = '/var/lib/postgresql/data';

function verifyDemoVolume(m) {
  const volume = JSON.parse(docker(['volume', 'inspect', '--format', '{{json .}}', m.volume]));
  if (volume.Name !== demoVolume(m) || volume.Labels?.['com.intech.synthetic.database'] !== m.database)
    throw new DemoDockerError('Không xác minh được volume PostgreSQL của Demo.');
}

function postgresOptions(m, envFile, test) {
  const options = ['--name', m.container, '--label', 'com.intech.synthetic.database=' + m.database,
    '--label', 'com.intech.synthetic.profile=' + (test ? 'test' : 'demo'), '--env-file', envFile, '-p', '127.0.0.1::5432'];
  if (test) options.push('--rm');
  else options.push('--mount', 'type=volume,source=' + m.volume + ',target=' + postgresData);
  return [...options, image];
}

function startExistingPostgres(m, container, envFile, test) {
  try {
    docker(['start', m.container]);
    return;
  } catch (error) {
    const binding = container.HostConfig.PortBindings?.['5432/tcp'];
    const bindsFixedPort = binding?.length === 1 && binding[0].HostIp === '127.0.0.1' && /^[1-9][0-9]*$/.test(binding[0].HostPort);
    const portUnavailable = /ports? (?:are )?not available|port is already allocated|address already in use|forbidden by its access permissions/i.test(error.stderr ?? '');
    if (test || !bindsFixedPort || !portUnavailable)
      throw new DemoDockerError('Docker không khởi động được container PostgreSQL hiện có của Demo.');
  }

  // Keep the previous container stopped and retain the verified database volume and its configuration.
  if (container.Config.Image !== image || !container.Mounts.some(mount =>
    mount.Type === 'volume' && mount.Name === m.volume && mount.Destination === postgresData && mount.RW)
    || !fs.existsSync(envFile)) throw new DemoDockerError('Không xác minh được cấu hình PostgreSQL để đổi cổng Demo.');
  verifyDemoVolume(m);
  if (docker(['ps', '--filter', 'volume=' + m.volume, '--format', '{{.ID}}']).trim())
    throw new DemoDockerError('Volume PostgreSQL của Demo đang được container khác sử dụng.');

  const parked = m.container + '-old-port-' + container.Id.slice(0, 12);
  let replacement;
  try {
    docker(['rename', container.Id, parked]);
    replacement = docker(['create', ...postgresOptions(m, envFile, false)]).trim();
    docker(['start', replacement]);
  } catch {
    try {
      if (replacement) docker(['rm', replacement]);
      if (!inspect(m)) docker(['rename', container.Id, m.container]);
    } catch {
      throw new DemoDockerError('Đổi cổng PostgreSQL Demo thất bại. Volume vẫn được giữ lại, nhưng Docker không khôi phục được tên container cũ.');
    }
    throw new DemoDockerError('Docker không cấp được cổng loopback mới cho PostgreSQL Demo. Volume hiện có vẫn được giữ lại.');
  }
  console.log('Cổng PostgreSQL Demo cũ không khả dụng. Docker đã cấp cổng loopback mới cho volume hiện có.');
}

function markProcurementDemo(m, container) {
  if (!container.Mounts.some(mount => mount.Type === 'volume' &&
    mount.Name === m.volume && mount.Destination === postgresData)) throw Error('Unverified Demo PostgreSQL mount');
  const args = ['exec', m.container, 'psql', '-XAt', '-v', 'ON_ERROR_STOP=1', '-U', 'intech_demo', '-d', m.database];
  const receipt = 'intech:procurement:demo:' + m.database;
  const current = docker([...args, '-c', "SELECT pg_catalog.shobj_description(oid, 'pg_database') FROM pg_catalog.pg_database WHERE datname = pg_catalog.current_database()"]).trim();
  if (current === receipt) return;
  if (current) throw Error('Demo PostgreSQL already has a different ownership receipt');
  // The database identifier was validated by verify() before reaching the owned container.
  docker([...args, '-c', `COMMENT ON DATABASE "${m.database}" IS '${receipt}'`]);
}
async function prepare(file,test=false){
  if (!test) requireLocalDocker();
  requireLinuxDocker();
  const m=manifest(file,test);verify(m,test);let existing=inspect(m);
  const envFile=path.join(path.dirname(file),'postgres.env');
  if(existing){ownership(m,existing);if(!existing.State.Running)startExistingPostgres(m,existing,envFile,test);}
  else{
    if(!fs.existsSync(envFile))fs.writeFileSync(envFile,'POSTGRES_USER=intech_demo\nPOSTGRES_DB='+m.database+'\nPOSTGRES_PASSWORD='+m.dbSecret+'\n',{flag:'wx',mode:0o600});
    if(!test){docker(['volume','create','--label','com.intech.synthetic.database='+m.database,m.volume]);verifyDemoVolume(m);}
    try { docker(['run', '-d', ...postgresOptions(m, envFile, test)]); }
    catch { throw new DemoDockerError('Docker không tạo được container PostgreSQL trên cổng loopback tự cấp.'); }
  }
  for(let attempt=0;attempt<90;attempt++){const ready=cp.spawnSync('docker',['exec',m.container,'pg_isready','-h','127.0.0.1','-U','intech_demo','-d',m.database],{stdio:'ignore',windowsHide:true});if(ready.status===0)break;if(attempt===89)throw Error('Demo database not ready');await new Promise(r=>setTimeout(r,500));}
  existing=inspect(m);ownership(m,existing);
  const binding = existing.NetworkSettings.Ports?.['5432/tcp'];
  const port = Number(binding?.[0]?.HostPort);
  if (binding?.length !== 1 || binding[0].HostIp !== '127.0.0.1' || !Number.isInteger(port) || port < 1024 || port > 65535)
    throw new DemoDockerError('Không xác minh được cổng loopback của PostgreSQL Demo.');
  if (!test) markProcurementDemo(m, existing);
  m.dbPort=port;m.connectionString='Host=127.0.0.1;Port='+port+';Database='+m.database+';Username=intech_demo;Password='+m.dbSecret;
  if (!test && !m.procurementAccounts) {
    m.procurementAccounts = procurementAccounts.map(username => ({
      username, password: crypto.randomBytes(24).toString('base64url'),
    }));
  }
  fs.writeFileSync(file,JSON.stringify(m,null,2),{mode:0o600});
  const pushKeys=path.join(path.dirname(file),'push-keys.json');if(!fs.existsSync(pushKeys)){const ec=crypto.createECDH('prime256v1');ec.generateKeys();fs.writeFileSync(pushKeys,JSON.stringify({publicKey:ec.getPublicKey().toString('base64url'),privateKey:ec.getPrivateKey().toString('base64url')}),{flag:'wx',mode:0o600});}
  const storage = test ? {} : await procurementStorage.prepare(m.database, path.dirname(file));
  const command=cp.spawnSync('dotnet',[path.join(root,'src/backend/Intech.DataMigration/bin/Debug/net10.0/Intech.DataMigration.dll'),test?'--prepare-demo':'--prepare-procurement-demo',file],{cwd:root,env:{...shellEnv(), ...storage},encoding:'utf8',windowsHide:true});
  if(command.status!==0)throw Error('Synthetic Demo CLI refused; no credentials displayed.');
  console.log('PASS: isolated '+(test?'Test':'Demo')+' prepared; source fixture and existing account credentials preserved.');
  if (!test) console.log(command.stdout.trim());
  return { ...m, storage };
}
// The key stays outside the package folder, as the backup service requires.
function backupEnvironment(m, directory) {
  const packages = path.join(directory, 'backups');
  const key = path.join(directory, 'backup.key');
  fs.mkdirSync(packages, { recursive: true, mode: 0o700 });
  if (!fs.existsSync(key)) {
    if (fs.readdirSync(packages).length) throw new DemoDockerError('Thiếu khóa của các bản sao lưu Demo hiện có. Khôi phục tệp backup.key trước khi khởi động.');
    fs.writeFileSync(key, crypto.randomBytes(32).toString('base64') + '\n', { flag: 'wx', mode: 0o600 });
  }
  return { Backup__Enabled: 'true', Backup__Directory: packages, Backup__KeyFile: key, Backup__Container: m.container };
}
async function serve(file,test=false){
  const m=await prepare(file,test);const env=shellEnv();Object.assign(env,{DOTNET_ENVIRONMENT:test?'Test':'Demo',ASPNETCORE_ENVIRONMENT:test?'Test':'Demo',ASPNETCORE_URLS:'http://127.0.0.1:'+m.apiPort,ConnectionStrings__Postgres:m.connectionString,Redis__Enabled:'false',Storage__Enabled:'false',Storage__RuntimeVerified:'false',Reporting__Transport:'SyntheticFake',Reporting__WorkerEnabled:'true',Notifications__Transport:'SyntheticFake',Notifications__WorkerEnabled:'true',Notifications__VapidKeyFile:path.join(path.dirname(file),'push-keys.json'),Notifications__KeyRingPath:path.join(path.dirname(file),'notification-keyring')});
  if (!test) Object.assign(env, m.storage, backupEnvironment(m, path.dirname(file)), { Procurement__AccessEnabled: 'true', Procurement__NotificationsEnabled: 'true' });
  const runtimeFile=path.join(path.dirname(file),'runtime.json');const restartFile=path.join(path.dirname(file),'restart-request');let stopping=false,restarting=false,restartCount=0,workerRestartCount=0;
  const spawnApi=()=>cp.spawn('dotnet',[path.join(root,'src/backend/Intech.Api/bin/Debug/net10.0/Intech.Api.dll')],{cwd:root,env,stdio:'inherit',windowsHide:true});let api=spawnApi();
  const spawnWorker=()=>cp.spawn('dotnet',[path.join(root,'src/backend/Intech.Worker/bin/Debug/net10.0/Intech.Worker.dll')],{cwd:root,env,stdio:'inherit',windowsHide:true});let worker=spawnWorker();let changingTransport=false;const outcomeFile=path.join(path.dirname(file),'report-outcome');
  const web=cp.spawn(process.execPath,[path.join(root,'src/frontend/enterprise-web/node_modules/vite/bin/vite.js'),'--host','127.0.0.1','--port',String(m.webPort),'--strictPort'],{cwd:path.join(root,'src/frontend/enterprise-web'),env:{...shellEnv(),INTECH_API_PORT:String(m.apiPort),INTECH_WEB_PORT:String(m.webPort)},stdio:'inherit',windowsHide:true});
  const record=()=>{
    const temporary=runtimeFile+'.'+crypto.randomBytes(8).toString('hex')+'.tmp';
    fs.writeFileSync(temporary,JSON.stringify({controller:process.pid,api:api.pid,web:web.pid,worker:worker.pid,manifest:file,script:path.resolve(process.argv[1]),restartCount,workerRestartCount}),{flag:'wx',mode:0o600});
    // Polling readers must see either the complete old receipt or the complete new receipt during restart.
    const pause = process.platform === 'win32' ? new Int32Array(new SharedArrayBuffer(4)) : null;
    try {
      for (let attempt = 0; ; attempt++) {
        try { fs.renameSync(temporary, runtimeFile); break; }
        catch (error) {
          if (!pause || attempt >= 10 || !['EPERM', 'EACCES', 'EBUSY'].includes(error.code)) throw error;
          Atomics.wait(pause, 0, 0, (attempt + 1) * 10);
        }
      }
    } finally {
      if (fs.existsSync(temporary)) fs.unlinkSync(temporary);
    }
  };record();
  const stop=()=>{if(stopping)return;stopping=true;fs.unwatchFile(restartFile);fs.unwatchFile(outcomeFile);api.kill();web.kill();worker.kill();try{const i=inspect(m);if(i){ownership(m,i);docker(['stop',m.container]);}if(!test)procurementStorage.stop(m.database);}catch{}if(fs.existsSync(runtimeFile)&&JSON.parse(fs.readFileSync(runtimeFile)).controller===process.pid)fs.unlinkSync(runtimeFile);};
  const apiExit=code=>{if(!stopping&&!restarting){process.exitCode=code||1;stop();}};api.on('exit',apiExit);
  if(test){fs.writeFileSync(outcomeFile,'Accepted',{flag:'wx',mode:0o600});fs.watchFile(outcomeFile,{interval:300},()=>{if(stopping||changingTransport)return;const outcome=fs.readFileSync(outcomeFile,'utf8').trim();if(!['Accepted','Retryable','Rejected','Ambiguous'].includes(outcome))return;changingTransport=true;env.Reporting__FakeOutcome=outcome;worker.once('exit',()=>{if(stopping)return;worker=spawnWorker();worker.on('exit',workerExit);workerRestartCount++;record();changingTransport=false;});worker.kill();});fs.writeFileSync(restartFile,'initial',{flag:'wx',mode:0o600});fs.watchFile(restartFile,{interval:300},(current,previous)=>{if(stopping||restarting||current.mtimeMs===previous.mtimeMs)return;restarting=true;api.once('exit',()=>{if(stopping)return;api=spawnApi();api.on('exit',apiExit);restartCount++;record();restarting=false;});api.kill();});}
  const workerExit=code=>{if(!stopping&&!changingTransport){process.exitCode=code||1;stop();}};worker.on('exit',workerExit);process.on('SIGINT',stop);process.on('SIGTERM',stop);process.on('exit',stop);web.on('exit',code=>{if(!stopping){process.exitCode=code||1;stop();}});
  console.log('Local '+(test?'Test':'Demo')+' Web http://127.0.0.1:'+m.webPort+' · API http://127.0.0.1:'+m.apiPort+'; credentials remain in private manifest.');
}
function stop(file,test=false){
  if (!test) requireLocalDocker();
  const m=manifest(file,test,false);verify(m,test);const runtime=path.join(path.dirname(file),'runtime.json');
  if(fs.existsSync(runtime)){
    const r=JSON.parse(fs.readFileSync(runtime));
    const expected=path.join(root,'tools',test?'sales-browser-host.cjs':'demo.cjs');
    if(r.manifest!==file||path.resolve(r.script)!==expected||!Number.isInteger(r.controller)||!Number.isInteger(r.api)||!Number.isInteger(r.web)||!Number.isInteger(r.worker))throw Error('Unverified runtime');
    if(process.platform==='win32'){
      const guards=[[r.worker,path.join(root,'src/backend/Intech.Worker/bin/Debug/net10.0/Intech.Worker.dll')],[r.api,path.join(root,'src/backend/Intech.Api/bin/Debug/net10.0/Intech.Api.dll')],[r.web,path.join(root,'src/frontend/enterprise-web/node_modules/vite/bin/vite.js')]];
      for(const [pid,script]of guards){const literal=script.replace(/'/g,"''");const code="$p=Get-CimInstance Win32_Process -Filter 'ProcessId = "+pid+"'; if ($p -and $p.CommandLine.Contains('"+literal+"')) { Stop-Process -Id "+pid+" }";cp.spawnSync('powershell.exe',['-NoProfile','-Command',code],{stdio:'ignore',windowsHide:true});}
    } else {for(const pid of [r.api,r.web,r.worker])try{process.kill(pid,'SIGTERM');}catch{}}
  }
  const i=inspect(m);if(i){ownership(m,i);docker(['stop',m.container]);}
  if(!test)procurementStorage.stop(m.database);
  console.log('Stopped owned '+(test?'Test':'Demo')+' resources; no database or volume reset.');
}
module.exports={root,demoPorts,prepare,serve,stop,DemoDockerError};
