import {test,expect} from '@playwright/test';
import fs from 'node:fs';
import path from 'node:path';
import {login} from './helpers';

test('P09 fresh profile checks native Notification APIs without remote push or display stubs',async({browser})=>{
  const context=await browser.newContext();try{
    const page=await context.newPage();await login(page,'manager-isv-demo');await page.goto('/notifications/settings');await page.waitForFunction(async () => !!(await navigator.serviceWorker.getRegistration('/notifications/'))?.active);
    const initial=await page.evaluate(()=>({permission:Notification.permission,secure:window.isSecureContext,userAgent:navigator.userAgent}));
    await context.grantPermissions(['notifications'],{origin:'http://127.0.0.1:5185'});
    const native=await page.evaluate(async()=>{const registration=await navigator.serviceWorker.ready;const permission=Notification.permission;let outcome='BLOCKED permission denied',listed=0;if(permission==='granted'){try{await registration.showNotification('INTECH · Kiểm tra Local synthetic',{body:'Kiểm tra API trình duyệt, không gửi push.',tag:'intech-qa-native'});const shown=await registration.getNotifications({tag:'intech-qa-native'});listed=shown.length;for(const item of shown)item.close();outcome='Native showNotification/getNotifications executed';}catch{outcome='BLOCKED native display API rejected';}}return{permission,outcome,listed};});
    const caches=await page.evaluate(async()=>{const urls:string[]=[];for(const name of await window.caches.keys())for(const request of await(await window.caches.open(name)).keys())urls.push(new URL(request.url).pathname);return urls;});expect(caches.some(u=>u.startsWith('/api/'))).toBe(false);
    fs.writeFileSync(path.resolve('../../../artifacts/phase09-native-notification.json'),JSON.stringify({freshProfile:true,initial,permissionGrantedThroughBrowserAutomation:true,native,showNotificationStubbed:false,serviceWorkerHandlerSimulation:'Separate existing P06 tests',OSVisibleDisplay:'NOT VERIFIED',externalWebPush:'NOT RUN',physicalDevice:'NOT RUN'},null,2));
  }finally{await context.close();}
});
