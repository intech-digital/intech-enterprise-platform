/* Static-only offline surface. Never cache API/authenticated HTML, notification payloads or reports. */
'use strict';
const CACHE='intech-notification-static-v1';
const STATIC=['/notifications/offline.html','/notifications/icon-192.png','/notifications/icon-512.png','/notifications/manifest.webmanifest'];
const UUID=/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
self.addEventListener('install',event=>{event.waitUntil(caches.open(CACHE).then(cache=>cache.addAll(STATIC)).then(()=>self.skipWaiting()));});
self.addEventListener('activate',event=>{event.waitUntil((async()=>{for(const name of await caches.keys())if(name.startsWith('intech-notification-static-')&&name!==CACHE)await caches.delete(name);await self.clients.claim();})());});
self.addEventListener('fetch',event=>{
  const u=new URL(event.request.url);if(u.origin!==self.location.origin||event.request.method!=='GET')return;
  if(STATIC.includes(u.pathname)&&!u.search){event.respondWith(caches.match(event.request).then(hit=>hit||fetch(event.request)));return;}
  if(event.request.mode==='navigate'&&u.pathname.startsWith('/notifications'))event.respondWith(fetch(event.request).catch(()=>caches.match('/notifications/offline.html')));
});
self.addEventListener('push',event=>{
  event.waitUntil((async()=>{
    let payload;try{payload=event.data?.json();}catch{return;}
    if(!payload||payload.version!==1||typeof payload.id!=='string'||!UUID.test(payload.id))return;
    const test=payload.test===true;
    // A notification intended for a logged-out or different user is not displayed on this shared browser.
    try{const r=await fetch('/api/notifications/'+(test?'devices/tests/':'')+payload.id,{credentials:'same-origin',cache:'no-store'});if(!r.ok)return;}catch{return;}
    if(Notification.permission!=='granted')return;
    try{await self.registration.showNotification(test?'INTECH · Thông báo thử':'INTECH · Thông báo công việc',{body:test?'iPhone hoặc iPad này đã nhận thông báo từ ERP.':'Bạn có công việc cần xem trong ứng dụng.',icon:'/notifications/icon-192.png',badge:'/notifications/icon-192.png',tag:'intech-'+payload.id,data:{id:payload.id,test},renotify:false});}catch{/* Permission or OS notification service may change independently; the durable inbox remains available. */}
  })());
});
self.addEventListener('notificationclick',event=>{
  event.notification.close();const id=event.notification.data?.id;if(typeof id!=='string'||!UUID.test(id))return;
  event.waitUntil((async()=>{const path=event.notification.data?.test===true?'/notifications/settings':'/notifications/'+id;const target=new URL(path,self.location.origin).href;const pages=await self.clients.matchAll({type:'window',includeUncontrolled:true});const page=pages.find(p=>new URL(p.url).origin===self.location.origin&&new URL(p.url).pathname.startsWith('/notifications'));if(page){await page.navigate(target);try{await page.focus();}catch{/* The browser may deny foreground focus after navigation; the authorized detail remains open. */}}else await self.clients.openWindow(target);})());
});
self.addEventListener('message',event=>{
  if(event.data?.type==='INTECH_LOGOUT')event.waitUntil((async()=>{const visible=await self.registration.getNotifications();visible.filter(n=>n.tag.startsWith('intech-')).forEach(n=>n.close());})());
});
