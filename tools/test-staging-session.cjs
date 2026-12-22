'use strict';
const fs=require('node:fs'),p=require('node:path'),h=require(process.env.INTECH_STAGING_SERVER_REVIEW==='true'?'./staging-server-review.cjs':'./staging-rehearsal.cjs'),{chromium}=require(p.join(h.root,'src/frontend/enterprise-web/node_modules/playwright'));
const reportFile=h.server?'artifacts/phase10-server-session.json':'artifacts/phase10-staging-session.json';
let browser,stage='target',stopped=false;
const resumeApi=['up','-d','--no-deps','--no-recreate','--wait','--wait-timeout','90','intech-api'];
(async()=>{
 const s=h.state(),accounts=JSON.parse(fs.readFileSync(p.join(s.directory,'seed.json'),'utf8')),changed=JSON.parse(fs.readFileSync(p.join(s.directory,'changed.json'),'utf8')),a=accounts.find(x=>x.username==='director-demo');
 browser=await chromium.launch(h.browserOptions());const context=await browser.newContext({baseURL:'https://localhost:18081'}),page=await context.newPage();page.setDefaultTimeout(20000);
 await context.route('**/*',route=>new URL(route.request().url()).hostname==='localhost'?route.continue():route.abort());
 stage='login';await page.goto('/login');await page.getByLabel('Tên đăng nhập').fill(a.username);await page.getByLabel('Mật khẩu').fill(changed.includes(a.username)?a.changedPassword:a.password);await page.getByRole('button',{name:'Đăng nhập',exact:true}).click();await page.waitForURL('**/profile');
 const r=await context.request.get('/api/sales/opportunities?size=1');if(r.status()!==200)throw Error();const id=(await r.json()).items[0].id,path='/sales/opportunities/'+id;
 stage='deep-link';await page.goto(path);await page.locator('main h1').waitFor();
 stage='api-outage';h.compose(['stop','--timeout','30','intech-api']);stopped=true;await page.reload();await page.getByRole('button',{name:'Thử lại phiên'}).waitFor();if(new URL(page.url()).pathname!==path||await page.locator('main h1').count()!==0)throw Error();
 stage='api-resume';h.compose(resumeApi);stopped=false;
 stage='gateway-readiness';
 for(let i=0;i<40;i++){try{if((await context.request.get('/health/ready')).status()===200)break;}catch{}if(i===39)throw Error();await new Promise(r=>setTimeout(r,500));}
 stage='session-recovery';await page.getByRole('button',{name:'Thử lại phiên'}).click();await page.locator('main h1').waitFor();if(new URL(page.url()).pathname!==path)throw Error();
 // Opportunity details are a modal drawer; leave it before operating the header logout control.
 stage='logout';await page.goto('/profile');await page.locator('main h1').waitFor();
 await page.getByRole('button',{name:'Đăng xuất',exact:true}).waitFor();
 const [logout]=await Promise.all([page.waitForResponse(r=>r.url().endsWith('/api/auth/logout')&&r.request().method()==='POST'),page.getByRole('button',{name:'Đăng xuất',exact:true}).click()]);if(logout.status()!==204)throw Error();await page.waitForURL('**/login');
 stage='unauthorized-api';if((await context.request.get('/api/auth/me')).status()!==401)throw Error();stage='unauthorized-route';await page.goto(path);await page.waitForURL('**/login');
 fs.writeFileSync(p.join(h.root,reportFile),JSON.stringify({status:'PASS',routePreserved:true,protectedContentHidden:true,authoritativeRecovery:true,unauthorizedRejected:true,coreKeyPersistence:true,tls:true,actualRemotePush:'NOT RUN'},null,2));console.log('PASS: TLS deep-link outage/recovery, protected content hidden, same route preserved, unauthorized session rejected.');
})().catch(()=>{fs.writeFileSync(p.join(h.root,reportFile),JSON.stringify({status:'FAIL',stage},null,2));console.error('FAIL: Staging session check at '+stage+'; private details suppressed.');process.exitCode=1;}).finally(async()=>{if(stopped)try{h.compose(resumeApi);}catch{}await browser?.close();});
