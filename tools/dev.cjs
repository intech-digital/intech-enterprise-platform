'use strict';
const cp=require('child_process'),path=require('path');
const root=path.resolve(__dirname,'..');
const api=cp.spawn('dotnet',['run','--no-build','--no-launch-profile','--project','src/backend/Intech.Api'],{cwd:root,env:{...process.env,DOTNET_ENVIRONMENT:'Development',ASPNETCORE_ENVIRONMENT:'Development',ASPNETCORE_URLS:'http://127.0.0.1:5180'},stdio:'inherit',windowsHide:true});
const web=cp.spawn(process.execPath,['node_modules/vite/bin/vite.js','--host','127.0.0.1','--port','5181','--strictPort'],{cwd:path.join(root,'src/frontend/enterprise-web'),stdio:'inherit',windowsHide:true});
let stopping=false;
function stop(){if(stopping)return;stopping=true;api.kill();web.kill();}
process.on('SIGINT',stop);process.on('SIGTERM',stop);
api.on('exit',code=>{if(!stopping){process.exitCode=code||1;stop();}});
web.on('exit',code=>{if(!stopping){process.exitCode=code||1;stop();}});
