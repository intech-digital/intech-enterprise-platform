import {useEffect,useState} from 'react';
import {notificationApi} from './api';

export interface InstallPrompt extends Event{prompt:()=>Promise<void>;userChoice:Promise<{outcome:string}>}
export function usePwa(){
  const [registration,setRegistration]=useState<ServiceWorkerRegistration|null>(null);const [error,setError]=useState('');const [prompt,setPrompt]=useState<InstallPrompt|null>(null);const [online,setOnline]=useState(navigator.onLine);
  const supported='serviceWorker'in navigator&&'PushManager'in window&&'Notification'in window;
  const appleMobile=/\b(iPhone|iPad|iPod)\b/.test(navigator.userAgent)
    || (navigator.platform==='MacIntel'&&navigator.maxTouchPoints>1);
  const standalone=window.matchMedia?.('(display-mode: standalone)').matches
    || (navigator as Navigator & {standalone?:boolean}).standalone===true;
  const [permission,setPermission]=useState<NotificationPermission|'unsupported'>(()=>'Notification'in window?Notification.permission:'unsupported');
  useEffect(()=>{
    let active=true;if('serviceWorker'in navigator&&window.isSecureContext)void navigator.serviceWorker.register('/notifications/sw.js',{scope:'/notifications/'}).then(()=>{
      void navigator.serviceWorker.ready.then(registration=>{if(active)setRegistration(registration);});
    }).catch(()=>{if(active)setError('Chưa chuẩn bị được thông báo trên thiết bị. Bạn vẫn có thể mở hộp thông báo trong ERP.');});
    const install=(e:Event)=>{e.preventDefault();setPrompt(e as InstallPrompt);};const connected=()=>setOnline(true);const disconnected=()=>setOnline(false);window.addEventListener('beforeinstallprompt',install);window.addEventListener('online',connected);window.addEventListener('offline',disconnected);
    return()=>{active=false;window.removeEventListener('beforeinstallprompt',install);window.removeEventListener('online',connected);window.removeEventListener('offline',disconnected);};
  },[]);
  return{registration,error,prompt,online,supported,appleMobile,standalone,permission,requestPermission:async()=>{if(supported&&Notification.permission==='default')setPermission(await Notification.requestPermission());},install:async()=>{if(prompt){await prompt.prompt();await prompt.userChoice;setPrompt(null);}}};
}
function encode(bytes:Uint8Array){return btoa(Array.from(bytes,b=>String.fromCharCode(b)).join('')).replace(/\+/g,'-').replace(/\//g,'_').replace(/=+$/,'');}
export async function syntheticSubscription(name:string){
  const pair=await crypto.subtle.generateKey({name:'ECDH',namedCurve:'P-256'},true,['deriveBits']);const pub=new Uint8Array(await crypto.subtle.exportKey('raw',pair.publicKey));
  return{endpoint:'https://push.example.invalid/subscriptions/'+crypto.randomUUID().replaceAll('-',''),p256dh:encode(pub),auth:encode(crypto.getRandomValues(new Uint8Array(16))),name,pushEnabled:true};
}
export async function registerBrowserPush(registration:ServiceWorkerRegistration,publicKey:string,authorized:boolean,name:string,version?:number){
  if(!authorized)throw new Error('Thiết bị này chưa được phê duyệt đăng ký thông báo.');
  if(Notification.permission!=='granted')throw new Error('Cần cho phép thông báo bằng thao tác của bạn.');
  const data=publicKey.replace(/-/g,'+').replace(/_/g,'/');const key=Uint8Array.from(atob(data.padEnd(Math.ceil(data.length/4)*4,'=')),c=>c.charCodeAt(0));
  const subscription=await registration.pushManager.subscribe({userVisibleOnly:true,applicationServerKey:key});const json=subscription.toJSON();
  await notificationApi('/devices/browser','POST');return notificationApi('/devices','POST',{endpoint:json.endpoint,p256dh:json.keys?.p256dh,auth:json.keys?.auth,name,pushEnabled:true},version);
}
export async function clearNotificationClient(){
  if(!('serviceWorker'in navigator))return;
  try{const r=await navigator.serviceWorker.getRegistration('/notifications/');if(r){const sub=await r.pushManager.getSubscription();if(sub)await sub.unsubscribe();r.active?.postMessage({type:'INTECH_LOGOUT'});}}catch{/* Server session revocation remains authoritative. */}
}
