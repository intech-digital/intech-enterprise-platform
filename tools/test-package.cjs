'use strict';
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto'),server=process.env.INTECH_STAGING_SERVER_REVIEW==='true',staging=server||process.env.INTECH_STAGING_REHEARSAL==='true',harness=require(server?'./staging-server-review.cjs':staging?'./staging-rehearsal.cjs':'./release-package.cjs'),{state,compose,root}=harness;
if(server)throw Error('Write-heavy and precision regression checks require an isolated disposable rehearsal. Use read-only runtime checks on shared Staging.');
const origin=staging?'https://localhost:18081':'http://127.0.0.1:5188',reportFile=server?'artifacts/phase10-server-functional.json':staging?'artifacts/phase10-staging-smoke.json':'artifacts/phase101-packaged-smoke.json';
const {chromium}=require(path.join(root,'src/frontend/enterprise-web/node_modules/playwright'));
let checkpoint='start',browser;const passed=[];
function check(label,ok){checkpoint=label;if(!ok)throw Error('Check failed');passed.push(label);}
(async()=>{
  const s=state(),accounts=JSON.parse(fs.readFileSync(path.join(s.directory,'seed.json'))),changedFile=path.join(s.directory,'changed.json');
  const changed=fs.existsSync(changedFile)?JSON.parse(fs.readFileSync(changedFile)):[];
  browser=await chromium.launch(staging?harness.browserOptions():{headless:true});const context=await browser.newContext({baseURL:origin}),page=await context.newPage();
  const request=context.request;
  async function api(url,method='GET',body,version,extra={}){
    checkpoint=method+' '+url.split('?')[0];const headers={...extra};
    if(method!=='GET'){const token=await(await request.get('/api/auth/csrf')).json();headers['X-CSRF-TOKEN']=token.token;if(version!=null)headers['If-Match']='"'+version+'"';}
    return request.fetch(url,{method,data:body,headers,timeout:20000});
  }
  async function json(url,method='GET',body,version){const r=await api(url,method,body,version);check(method+' '+url.split('?')[0]+' status',r.status()===200);return r.json();}
  async function login(username){
    const a=accounts.find(a=>a.username===username);if(!a)throw Error('Synthetic account missing');
    let result=await json('/api/auth/login','POST',{username,password:changed.includes(username)?a.changedPassword:a.password});
    if(result.mustChangePassword){check('mandatory password change',(await api('/api/auth/password','POST',{oldPassword:a.password,password:a.changedPassword})).status()===204);changed.push(username);fs.writeFileSync(changedFile,JSON.stringify(changed),{mode:0o600});await json('/api/auth/login','POST',{username,password:a.changedPassword});}
  }
  let ready;
  for(let n=0;n<60;n++){try{ready=await request.get('/health/ready');if(ready.status()===200)break;}catch{}await new Promise(resolve=>setTimeout(resolve,500));}
  check('readiness postgres redis',ready?.status()===200&&(await ready.json()).status==='Healthy');
  check('API security headers survive cache location',ready.headers()['x-frame-options']==='DENY');
  compose(['exec','-T','-e','INTECH_HEALTH_HOST=localhost','intech-api','dotnet','Intech.Api.dll','--container-health']);
  check('container health supports an explicitly allowed hostname',true);
  check('anonymous business denied',(await request.get('/api/sales/customers')).status()===401);
  check('csrf enforced',(await request.post('/api/auth/login',{data:{username:'synthetic',password:'synthetic'}})).status()===400);
  check('internal administration restricted',(await request.get('/openapi/v1.json')).status()===404);
  await login('director-demo');const lookup=await json('/api/sales/lookups');const list=await json('/api/sales/customers?size=100');check('synthetic customers present',list.total>=24);
  const opps=await json('/api/sales/opportunities?size=100');check('synthetic opportunities present',opps.total>=45);
  const dashboard=await json('/api/sales/dashboard?year=2026&month=12');check('KPI exact fixture won amount',Number(dashboard.explicitWonYear)===5695000000);
  const company=lookup.companies.find(c=>c.code==='ISV').id,owner=lookup.currentUser.id,suffix=crypto.randomBytes(4).toString('hex');
  const customerInput={companyId:company,businessUnitId:null,ownerId:owner,name:'Packaged Synthetic '+suffix,taxCode:'000'+String(crypto.randomInt(1000000,9999999)),phone:'0000000000',address:'Synthetic',industry:'Khác',region:'Hà Nội',source:'website',sourceDetail:'example.invalid',contactName:'Synthetic',contactPosition:'Engineer',contactPhone:'0000000000',email:'package@example.invalid',note:'Rehearsal only'};
  const customer=await json('/api/sales/customers','POST',customerInput);
  const opportunity=await json('/api/sales/opportunities','POST',{customerId:customer.id,companyId:company,businessUnitId:null,ownerId:owner,name:'Packaged Opportunity '+suffix,value:'9007199254740993.01',closeDate:'2026-12-30',service:'Phần mềm',team:'ITK',source:'website',sourceDetail:'example.invalid',contactName:'Synthetic',contactPosition:'Engineer',contactPhone:'0000000000',contactEmail:'package@example.invalid',request:'Synthetic',note:'',nextAction:'Synthetic follow-up',nextDate:'2026-12-20',classification:'potential'});
  check('classification persisted',opportunity.classification==='potential');
  const detail=await api('/api/sales/opportunities/'+opportunity.id);check('decimal exact over nginx',(await detail.text()).includes('9007199254740993.01'));
  const draft=await json('/api/sales/drafts','POST',{companyId:company,businessUnitId:null,fields:{companyId:company,businessUnitId:'',name:'Package draft',classification:'urgent'}});check('draft classification persisted',draft.fields.classification==='urgent');
  const quoteOpp=opps.items.find(o=>o.stage==='bao_gia'&&o.companyId===company)||opps.items.find(o=>o.stage==='bao_gia');
  const qdetail=await json('/api/sales/opportunities/'+quoteOpp.id),quote=qdetail.quotes.find(q=>!q.deleted);if(!quote)throw Error('Synthetic quote missing');
  const fileBase='/api/sales/opportunities/'+quoteOpp.id+'/quotes/'+quote.id+'/files',pdf=Buffer.from('%PDF-1.4\nSynthetic packaged quote\n%%EOF');
  const uploaded=await api(fileBase,'POST',pdf,qdetail.opportunity.version,{'Content-Type':'application/pdf','X-File-Name':'synthetic-packaged.pdf'});check('S3 authorized upload',uploaded.status()===200);const file=await uploaded.json();
  const download=await api(fileBase+'/'+file.id+'/content');check('S3 exact application checksum',crypto.createHash('sha256').update(await download.body()).digest('hex')===crypto.createHash('sha256').update(pdf).digest('hex'));
  const headers=download.headers();check('business no shared cache',headers['cache-control'].includes('no-store'));
  const attachmentBase='/api/sales/opportunities/'+quoteOpp.id+'/attachments';
  const attachmentUpload=await api(attachmentBase+'?stage=bao_gia','POST',pdf,undefined,{'Content-Type':'application/pdf','X-File-Name':'synthetic-stage.pdf'});
  check('S3 opportunity stage attachment upload',attachmentUpload.status()===200);
  const stageAttachment=await attachmentUpload.json();
  const stageDownload=await api(attachmentBase+'/'+stageAttachment.id+'/content');
  check('S3 opportunity stage attachment exact content',stageAttachment.stage==='bao_gia'&&stageDownload.status()===200&&pdf.equals(await stageDownload.body()));
  const current=await json('/api/sales/opportunities/'+quoteOpp.id);check('file archive',(await api(fileBase+'/'+file.id,'DELETE',undefined,current.opportunity.version)).status()===200);check('archived content denied',(await api(fileBase+'/'+file.id+'/content')).status()===409);
  await json('/api/notifications');await json('/api/notifications/status');
  for(const route of ['/sales','/sales/customers','/sales/opportunities','/sales/drafts','/sales/reports','/notifications','/notifications/settings']){
    checkpoint='packaged browser '+route;await page.goto(route);await page.waitForSelector('main');check('browser SPA '+route,(await page.locator('body').innerText()).length>100);
  }
  for(const url of ['/notifications/sw.js','/notifications/manifest.webmanifest']){const response=await request.get(url);check('PWA file '+url,response.status()===200&&!response.headers()['content-type'].includes('text/html'));check('PWA cache '+url,(response.headers()['cache-control']||'').includes('no-store'));}
  await page.goto('/notifications');await page.waitForFunction(()=>navigator.serviceWorker.getRegistration('/notifications/').then(r=>!!r));check('packaged service worker registration',true);
  const asset=(await page.locator('script[src]').first().getAttribute('src'));check('hashed asset immutable',(await request.get(asset)).headers()['cache-control'].includes('immutable'));
  check('static security headers survive asset cache location',(await request.get(asset)).headers()['x-content-type-options']==='nosniff');
  compose(['restart','intech-api','intech-worker','intech-storage']);
  let healthy=0;for(let n=0;n<60;n++){try{healthy=(await request.get('/health/ready')).status()===200?healthy+1:0;if(healthy===3)break;}catch{healthy=0;}await new Promise(r=>setTimeout(r,500));if(n===59)throw Error('Readiness timeout');}
  await json('/api/auth/me');check('cookie data protection survives restart',true);
  await json('/api/sales/customers/'+customer.id);check('postgres data survives restart',true);
  const before=await json('/api/sales/opportunities/'+quoteOpp.id);check('file archive state survives restart',(await json(fileBase)).some(f=>f.id===file.id&&f.state==='Archived'));
  check('opportunity stage attachment survives restart',(await json(attachmentBase+'?stage=bao_gia')).items.some(f=>f.id===stageAttachment.id&&f.state==='Ready'));
  await json('/api/sales/customers/'+customer.id,'PUT',customerInput,customer.version);
  check('optimistic concurrency preserved',(await api('/api/sales/customers/'+customer.id,'PUT',customerInput,customer.version)).status()===412);
  await api('/api/auth/logout','POST');await login('sale-isv-01');const foreign=opps.items.find(o=>o.companyId!==company);check('cross company authorization',[403,404].includes((await api('/api/sales/opportunities/'+foreign.id)).status()));
  const anonymous=await browser.newContext({baseURL:origin});const anonymousFileStatus=(await anonymous.request.get(fileBase+'/'+file.id+'/content')).status();
  check('file anonymous authorization',anonymousFileStatus===401);await anonymous.close();
  fs.writeFileSync(path.join(root,reportFile),JSON.stringify({status:'PASS',checkedAt:new Date().toISOString(),passed:passed.length,failed:0,checks:passed,osNotification:'NOT RUN',externalDelivery:false,secureStaging:staging},null,2));
  console.log('PASS: '+passed.length+' packaged runtime checks through Nginx; no credentials or business payloads emitted.');
})().catch(()=>{fs.writeFileSync(path.join(root,reportFile),JSON.stringify({status:'FAIL',checkpoint,passed:passed.length,checks:passed},null,2));console.error('FAIL: packaged runtime checkpoint '+checkpoint+'; details suppressed.');process.exitCode=1;}).finally(async()=>{await browser?.close();});
