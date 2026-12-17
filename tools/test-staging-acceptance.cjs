'use strict';
const fs=require('node:fs'),p=require('node:path'),crypto=require('node:crypto'),h=require(process.env.INTECH_STAGING_SERVER_REVIEW==='true'?'./staging-server-review.cjs':'./staging-rehearsal.cjs'),{chromium}=require(p.join(h.root,'src/frontend/enterprise-web/node_modules/playwright'));
let browser,stage='start';const checks=[];const reportFile=h.server?'artifacts/phase10-server-acceptance.json':'artifacts/phase10-staging-acceptance.json';
const check=(name,value)=>{stage=name;if(!value)throw Error();if(!checks.includes(name))checks.push(name);};
(async()=>{
 const s=h.state(),accounts=JSON.parse(fs.readFileSync(p.join(s.directory,'seed.json'))),changedFile=p.join(s.directory,'changed.json'),changed=fs.existsSync(changedFile)?JSON.parse(fs.readFileSync(changedFile)):[];
 browser=await chromium.launch(h.browserOptions());
 async function session(username){const c=await browser.newContext({baseURL:'https://localhost:18081'}),a=accounts.find(a=>a.username===username);
  async function api(url,method='GET',data,version){stage=method+' '+url.split('?')[0];const headers={};if(method!=='GET'){headers['X-CSRF-TOKEN']=(await(await c.request.get('/api/auth/csrf')).json()).token;if(version!==undefined)headers['If-Match']='"'+version+'"';}return c.request.fetch(url,{method,data,headers,timeout:20000});}
  async function json(url,method='GET',data,version){const r=await api(url,method,data,version);check(method+' '+url.split('?')[0],r.status()===200);return r.json();}
  let r=await api('/api/auth/login','POST',{username,password:changed.includes(username)?a.changedPassword:a.password});
  if(r.status()===429){await new Promise(r=>setTimeout(r,61000));r=await api('/api/auth/login','POST',{username,password:changed.includes(username)?a.changedPassword:a.password});}
  check(username+' login',r.status()===200);const user=await r.json();
  if(user.mustChangePassword){check(username+' forced gate',(await api('/api/sales/lookups')).status()===403);check(username+' change',(await api('/api/auth/password','POST',{oldPassword:a.password,password:a.changedPassword})).status()===204);changed.push(username);fs.writeFileSync(changedFile,JSON.stringify(changed),{mode:0o600});await json('/api/auth/login','POST',{username,password:a.changedPassword});}
  const who=await json('/api/auth/me');check(username+' secure cookie',(await c.cookies()).filter(x=>x.name==='intech.core').every(x=>x.secure&&x.httpOnly));return {c,api,json,who};}
 for(const [username,role,admin]of [['director-demo','director',true],['admin-demo','admin',true],['sale-isv-01','sale',false],['viewer-isv-demo','viewer',false]]){
  const x=await session(username);check(username+' authoritative role',x.who.user.role===role);check(username+' admin API',(await x.api('/api/core/users')).status()===(admin?200:403));await x.json('/api/sales/customers?size=1');
  if(role==='viewer'){
   const lookups=await x.json('/api/sales/lookups'),companyId=lookups.companies.find(c=>c.code==='ISV').id;
   const input={companyId,businessUnitId:null,ownerId:x.who.user.id,name:'Synthetic forbidden viewer write',taxCode:'000'+crypto.randomInt(1000000,9999999),phone:'0000000000',address:'Synthetic',industry:'Khác',region:'Hà Nội',source:'website',sourceDetail:'example.invalid',contactName:'Synthetic',contactPosition:'Engineer',contactPhone:'0000000000',email:'viewer@example.invalid',note:'Must be denied'};
   check('viewer write denied',(await x.api('/api/sales/customers','POST',input)).status()===403);
  }
  await x.api('/api/auth/logout','POST');await x.c.close();}
 const x=await session('manager-isv-demo');check('manager authoritative role',x.who.user.role==='manager');check('manager admin denied',(await x.api('/api/core/users')).status()===403);
 const lookups=await x.json('/api/sales/lookups'),company=lookups.companies.find(c=>c.code==='ISV').id;
 const preferences=await x.json('/api/notifications/preferences');await x.json('/api/notifications/preferences','PUT',{inboxEnabled:true,pushEnabled:true,categories:['over']},preferences.version);
 check('device browser binding',(await x.api('/api/notifications/devices/browser','POST')).status()===204);const ec=crypto.createECDH('prime256v1');ec.generateKeys();
 const device=await x.json('/api/notifications/devices','POST',{endpoint:'https://push.example.invalid/subscriptions/'+crypto.randomUUID().replaceAll('-',''),p256dh:ec.getPublicKey().toString('base64url'),auth:crypto.randomBytes(16).toString('base64url'),name:'Synthetic Staging contract',pushEnabled:true});check('fake device persisted',Boolean(device.id));
 const definition={companyId:company,businessUnitId:null,enabled:true,scanSeconds:30,categories:['over'],roles:['manager'],pushEnabled:true},existing=(await x.json('/api/notifications/policies')).find(p=>p.companyId===company&&p.roles.length===1&&p.roles[0]==='manager'&&p.pushEnabled);
 const policy=existing||await x.json('/api/notifications/policies','POST',definition);
 const initial=await x.json('/api/notifications/policies/'+policy.id+'/initialize','POST',{includeCurrent:true,includePush:true,limit:200,confirmSynthetic:true});check('bounded initial conditions queued',initial.alreadyInitialized===true||initial.created>0&&initial.created<=200);
 let inbox,detail;
 for(let i=0;i<65;i++){inbox=await x.json('/api/notifications?size=100');if(inbox.total>0){for(const item of inbox.items){detail=await x.json('/api/notifications/'+item.id);if(detail.deliveries.some(d=>d.state==='Accepted'))break;}if(detail?.deliveries.some(d=>d.state==='Accepted'))break;}if(i===64)throw Error();await new Promise(r=>setTimeout(r,1000));}
 check('Worker fake delivery accepted',detail.deliveries.some(d=>d.state==='Accepted'));check('read inbox persisted',(await x.api('/api/notifications/'+detail.id+'/read','POST')).status()===204);check('read state authoritative',Boolean((await x.json('/api/notifications/'+detail.id)).readAt));
 const second=await x.json('/api/notifications/policies/'+policy.id+'/initialize','POST',{includeCurrent:true,includePush:true,limit:200,confirmSynthetic:true});check('baseline idempotent',second.alreadyInitialized===true&&second.created===0);
 const report={name:'Synthetic controlled Staging '+crypto.randomBytes(4).toString('hex'),companyId:company,businessUnitId:null,enabled:false,hours:[0],days:[1],timeZone:'Asia/Ho_Chi_Minh',contentTypes:['sales'],recipientRoles:[],recipientIds:[x.who.user.id],ccIds:[],subject:'Synthetic review',intro:'Synthetic only',outro:'',showTeam:false,teamIds:[],blocks:[]};
 const cfg=await x.json('/api/sales/reporting/configurations','POST',report);await x.json('/api/sales/reporting/configurations/'+cfg.id+'/preview','POST',{recipientId:x.who.user.id,year:2026,month:12});
 const requestId=crypto.randomUUID(),run=await x.json('/api/sales/reporting/configurations/'+cfg.id+'/execute','POST',{requestId}),again=await x.json('/api/sales/reporting/configurations/'+cfg.id+'/execute','POST',{requestId});check('manual report idempotent',run.id===again.id);
 let deliveries=[];for(let i=0;i<65;i++){deliveries=await x.json('/api/sales/reporting/runs/'+run.id+'/deliveries');if(deliveries.some(d=>d.state==='Sent'))break;if(i===64)throw Error();await new Promise(r=>setTimeout(r,1000));}check('Worker synthetic email contract',deliveries.some(d=>d.state==='Sent'));
 const fresh=(await x.json('/api/notifications/policies')).find(p=>p.id===policy.id);await x.json('/api/notifications/policies/'+policy.id,'PUT',{...definition,enabled:false},fresh.version);check('synthetic scan disabled after proof',true);await x.api('/api/auth/logout','POST');await x.c.close();
 fs.writeFileSync(p.join(h.root,reportFile),JSON.stringify({status:'PASS',passed:checks.length,checks,rolesVerified:5,workerContracts:'SyntheticFake only',scheduledConfigurationEnabled:false,realEmailOrPush:'NOT RUN',businessUat:'PENDING'},null,2));console.log('PASS: five roles, notifications/read/idempotency, fake push and report Worker contracts.');
})().catch(()=>{fs.writeFileSync(p.join(h.root,reportFile),JSON.stringify({status:'FAIL',stage,passed:checks.length,checks},null,2));console.error('FAIL: Staging acceptance at '+stage+'; private details suppressed.');process.exitCode=1;}).finally(async()=>{await browser?.close();});
