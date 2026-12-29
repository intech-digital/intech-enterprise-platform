import {test,expect,type Page} from '@playwright/test';
import path from 'node:path';
import fs from 'node:fs';
import {api,login,select,ownedManifest} from './helpers';
import type {Policy,Page as InboxPage,InboxRow,Detail,Device} from '../../src/notifications/api';
import type {Page as SalesPage,Opportunity,OpportunityDetail} from '../../src/sales/contracts';

async function shot(page:Page,name:string){await page.locator('.MuiPopover-root').waitFor({state:'detached'});await page.evaluate(()=>document.fonts.ready);await page.screenshot({path:path.resolve('../../../artifacts/phase06-screenshots',name+'.png'),fullPage:true});}
async function get<T>(page:Page,path:string){const r=await api<T>(page,'/api/notifications'+path);expect(r.status).toBe(200);return r.data;}
async function policy(page:Page){await page.goto('/notifications/settings');await page.getByRole('button',{name:'Tạo chính sách thông báo',exact:true}).click();await select(page,'Công ty thông báo','ISV');await page.getByLabel('Kiểm tra mỗi (giây)').fill('30');await page.getByLabel('Bật theo dõi tự động').check();await page.getByLabel('Cho phép gửi thông báo tới thiết bị đã đăng ký').check();await page.getByRole('button',{name:'Lưu chính sách thông báo',exact:true}).click();await expect(page.getByRole('button',{name:'Sửa chính sách thông báo',exact:true})).toBeVisible();await page.getByRole('button',{name:'Ghi nhận cảnh báo hiện có',exact:true}).click();await page.getByRole('button',{name:'Xác nhận ghi nhận',exact:true}).click();await expect(page.getByText(/Sẵn sàng gửi cảnh báo/)).toBeVisible();return(await get<Policy[]>(page,'/policies'))[0];}

test('P06-01 automatic Worker creates deduplicated authorized inbox, read state, recurrence and safe simulated SW push',async({page,browser})=>{
  test.setTimeout(180000);await login(page,'manager-isv-demo');const p=await policy(page);await shot(page,'desktop-notification-policy');
  const saleContext=await browser.newContext({baseURL:'http://127.0.0.1:5185',permissions:['notifications']});const sale=await saleContext.newPage();await login(sale,'sale-isv-01');await sale.goto('/notifications/settings');await sale.getByRole('button',{name:'Đăng ký thiết bị kiểm thử',exact:true}).click();await expect(sale.getByRole('status')).toContainText('Đã lưu thiết bị kiểm thử');await sale.getByRole('button',{name:'Sửa lựa chọn nhận',exact:true}).click();await sale.getByLabel('Nhận thông báo trên thiết bị đã đăng ký').check();await sale.getByRole('button',{name:'Lưu lựa chọn nhận',exact:true}).click();await expect(sale.getByText(/Trên thiết bị · Bật/)).toBeVisible();await shot(sale,'desktop-notification-settings');
  const who=(await api<{currentUser:{id:string}}>(sale,'/api/sales/lookups')).data.currentUser.id;const rows=(await api<SalesPage<Opportunity>>(sale,'/api/sales/opportunities?stage=moi&size=100')).data;const detail=(await api<OpportunityDetail>(sale,'/api/sales/opportunities/'+rows.items.find(o=>o.ownerId===who)!.id)).data.opportunity;
  const keys=['classification','customerId','companyId','businessUnitId','ownerId','name','value','closeDate','service','team','source','sourceDetail','contactName','contactPosition','contactPhone','contactEmail','request','note','nextAction','nextDate'];const input=Object.fromEntries(keys.map(k=>[k,(detail as unknown as Record<string,unknown>)[k]]));const today=new Date();const before=new Date(today.getTime()-86400000).toISOString().slice(0,10);const future=new Date(today.getTime()+86400000*10).toISOString().slice(0,10);
  // First resolve the selected persisted condition through the same Sales update API.
  expect((await api(sale,'/api/sales/opportunities/'+detail.id,'PUT',{...input,closeDate:future,nextDate:future,nextAction:'Synthetic Phase06 plan'},detail.version)).status).toBe(200);expect((await api(page,'/api/notifications/policies/'+p.id+'/scan','POST')).status).toBe(200);
  const fresh=(await api<OpportunityDetail>(sale,'/api/sales/opportunities/'+detail.id)).data.opportunity;expect((await api(sale,'/api/sales/opportunities/'+detail.id,'PUT',{...input,closeDate:before,nextDate:future,nextAction:'Synthetic Phase06 plan'},fresh.version)).status).toBe(200);
  // No scan endpoint here: the actual Worker must automatically detect the next due scan.
  await expect.poll(async()=>{const r=await get<InboxPage<InboxRow>>(sale,'');return r.total;},{timeout:60000}).toBeGreaterThan(0);const inbox=(await get<InboxPage<InboxRow>>(sale,'')).items.find(i=>i.code==='overdue_close')!;expect(inbox).toBeTruthy();
  await sale.goto('/notifications');await expect(sale.getByRole('link',{name:'Mở thông báo',exact:true}).first()).toBeVisible();await shot(sale,'desktop-notification-inbox');await sale.goto('/notifications/'+inbox.id);await expect(sale.getByText('Còn điều kiện cảnh báo',{exact:true})).toBeVisible();await expect.poll(async()=>{const d=await get<Detail>(sale,'/'+inbox.id);return d.deliveries[0]?.state;},{timeout:30000}).toBe('Accepted');await shot(sale,'desktop-notification-detail');
  expect((await api(page,'/api/notifications/'+inbox.id)).status).toBe(404);await sale.getByRole('button',{name:'Đánh dấu đã đọc',exact:true}).click();await expect(sale.getByText('Đã đọc',{exact:true})).toBeVisible();await expect(sale.getByText('Còn điều kiện cảnh báo',{exact:true})).toBeVisible();await sale.getByRole('link',{name:'Mở cơ hội liên quan',exact:true}).click();await expect(sale).toHaveURL(new RegExp('/sales/opportunities/'+detail.id));
  const current=(await api<OpportunityDetail>(sale,'/api/sales/opportunities/'+detail.id)).data.opportunity;expect((await api(sale,'/api/sales/opportunities/'+detail.id,'PUT',{...input,closeDate:future,nextDate:future,nextAction:'Synthetic Phase06 resolved'},current.version)).status).toBe(200);await api(page,'/api/notifications/policies/'+p.id+'/scan','POST');await sale.goto('/notifications/'+inbox.id);await expect(sale.getByText('Đã hết điều kiện',{exact:true})).toBeVisible();await shot(sale,'desktop-notification-resolved');const count=(await get<InboxPage<InboxRow>>(sale,'')).total;await api(page,'/api/notifications/policies/'+p.id+'/scan','POST');expect((await get<InboxPage<InboxRow>>(sale,'')).total).toBe(count);
  const resolved=(await api<OpportunityDetail>(sale,'/api/sales/opportunities/'+detail.id)).data.opportunity;await api(sale,'/api/sales/opportunities/'+detail.id,'PUT',{...input,closeDate:before,nextDate:future,nextAction:'Synthetic Phase06 recurring'},resolved.version);await api(page,'/api/notifications/policies/'+p.id+'/scan','POST');await expect.poll(async()=>(await get<InboxPage<InboxRow>>(sale,'')).total).toBe(count+1);const recurrent=(await get<InboxPage<InboxRow>>(sale,'')).items[0];expect((await get<Detail>(sale,'/'+recurrent.id)).occurrence).toBeGreaterThan(1);
  await sale.goto('/notifications/');await select(sale,'Trạng thái đọc','Chưa đọc');await shot(sale,'desktop-notification-unread');
  await expect.poll(()=>sale.evaluate(async()=>!!(await navigator.serviceWorker.getRegistration('/notifications/'))?.active)).toBe(true);
  const sw=saleContext.serviceWorkers()[0]||await saleContext.waitForEvent('serviceworker');
  // This headless environment can deny native Notifications despite permission grants.
  // Execute the real SW handler with controlled display APIs; do not claim OS or remote push delivery.
  const proof=await sw.evaluate(async(id)=>{
    const registration=(globalThis as unknown as {registration:ServiceWorkerRegistration}).registration;
    const nativePermission=Notification.permission;const descriptor=Object.getOwnPropertyDescriptor(Notification,'permission');const original=registration.showNotification.bind(registration);
    const shown:{title:string;body:string;id:string;tag:string}[]=[];
    Object.defineProperty(Notification,'permission',{get:()=> 'granted',configurable:true});
    registration.showNotification=async(title,options)=>{shown.push({title,body:options?.body||'',id:options?.data?.id,tag:options?.tag||''});};
    try{const pending:Promise<unknown>[]=[];const event=new Event('push');Object.defineProperty(event,'data',{value:{json:()=>({version:1,id})}});Object.defineProperty(event,'waitUntil',{value:(work:Promise<unknown>)=>pending.push(work)});dispatchEvent(event);await Promise.all(pending);}
    finally{registration.showNotification=original;if(descriptor)Object.defineProperty(Notification,'permission',descriptor);}
    return{nativePermission,shown,httpStatus:(await fetch('/api/notifications/'+id,{credentials:'same-origin',cache:'no-store'})).status};
  },recurrent.id);expect(proof.httpStatus).toBe(200);expect(proof.shown).toEqual([{title:'INTECH \u00b7 Th\u00f4ng b\u00e1o c\u00f4ng vi\u1ec7c',body:'B\u1ea1n c\u00f3 c\u00f4ng vi\u1ec7c c\u1ea7n xem trong \u1ee9ng d\u1ee5ng.',id:recurrent.id,tag:'intech-'+recurrent.id}]);
  fs.writeFileSync(path.resolve('../../../artifacts/phase06-pwa-evidence.json'),JSON.stringify({controlledHandlerSimulation:true,realServiceWorker:true,authenticatedDetailStatus:proof.httpStatus,nativePermission:proof.nativePermission,nativeNotificationDisplay:'NOT VERIFIED',externalPush:'NOT RUN',physicalDevice:'NOT RUN'},null,2));
  const cachePaths=await sale.evaluate(async()=>{const entries=[];for(const key of await caches.keys())for(const request of await(await caches.open(key)).keys())entries.push(new URL(request.url).pathname);return entries;});expect(cachePaths.every(p=>['/notifications/offline.html','/notifications/icon-192.png','/notifications/icon-512.png','/notifications/manifest.webmanifest'].includes(p))).toBe(true);expect(cachePaths).toHaveLength(4);
  await sw.evaluate(async(id)=>{const pending:Promise<unknown>[]=[];const click=new Event('notificationclick');Object.defineProperty(click,'notification',{value:{data:{id},close:()=>{}}});Object.defineProperty(click,'waitUntil',{value:(work:Promise<unknown>)=>pending.push(work)});dispatchEvent(click);await Promise.all(pending);},recurrent.id);await expect(sale).toHaveURL('http://127.0.0.1:5185/notifications/'+recurrent.id);
  // Process restart preserves both issue/inbox state and subscription ciphertext/key ring.
  const dir=ownedManifest().directory;const runtime=()=>JSON.parse(fs.readFileSync(path.join(dir,'runtime.json'),'utf8')) as{workerRestartCount:number};const old=runtime().workerRestartCount;fs.writeFileSync(path.join(dir,'report-outcome'),'Accepted');await expect.poll(()=>runtime().workerRestartCount).toBeGreaterThan(old);expect((await get<InboxPage<InboxRow>>(sale,'')).total).toBe(count+1);
  await sale.getByRole('banner').locator('button[aria-haspopup="menu"]').last().click();await sale.getByRole('menuitem',{name:'Đăng xuất',exact:true}).click();await login(sale,'sale-isv-02');await sale.goto('/notifications/'+recurrent.id);await expect(sale.getByRole('alert')).toContainText('Không tìm thấy');await shot(sale,'desktop-notification-denied');expect((await get<Device[]>(sale,'/devices')).length).toBe(0);await saleContext.close();
});

test('P06-02 manifest service worker and offline surface work without caching business responses',async({browser})=>{
  const context=await browser.newContext({baseURL:'http://127.0.0.1:5185'});
  const page=await context.newPage();
  try {
    await login(page,'manager-isv-demo');
    await page.goto('/notifications/settings');
    await expect(page.getByRole('heading',{name:'Cài đặt thông báo',exact:true})).toBeVisible();
    await page.waitForFunction(async () =>
      !!navigator.serviceWorker.controller && !!(await caches.match('/notifications/offline.html')));
    const manifest=await(await page.request.get('/notifications/manifest.webmanifest')).json();
    expect(manifest.start_url).toBe('/notifications/');
    expect(manifest.icons).toHaveLength(2);
    const cached=await page.evaluate(async () => {
      const body=await (await caches.match('/notifications/offline.html'))?.text();
      const paths=(await Promise.all((await caches.keys()).map(async name=>(await caches.open(name)).keys())))
        .flat().map(entry=>new URL(entry.url).pathname).sort();
      return {body,paths};
    });
    expect(cached.body).toContain('Chưa có kết nối');
    expect(cached.paths).toEqual([
      '/notifications/icon-192.png','/notifications/icon-512.png','/notifications/manifest.webmanifest','/notifications/offline.html',
    ]);
    await context.setOffline(true);
    await page.goto('/notifications/offline.html');
    await expect(page.getByRole('heading',{name:'Chưa có kết nối',exact:true})).toBeVisible();
    await shot(page,'desktop-notification-offline');
    await context.setOffline(false);
    await page.addInitScript(()=>{Reflect.deleteProperty(window,'PushManager');});
    await page.goto('/notifications/settings');
    await expect(page.getByText('Trình duyệt này không hỗ trợ thông báo trên thiết bị.',{exact:true})).toBeVisible();
    await shot(page,'desktop-notification-unsupported');
  } finally {await context.close();}
});
