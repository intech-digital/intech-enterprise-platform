import {afterEach,expect,test,vi} from 'vitest';
import {fireEvent,render,screen,waitFor} from '@testing-library/react';
import {QueryClient,QueryClientProvider} from '@tanstack/react-query';
import {MemoryRouter} from 'react-router-dom';
import Settings from './Settings';
import Inbox from './Inbox';
import {clearCsrf} from '../core-api';
import {clearNotificationClient,registerBrowserPush} from './pwa';

afterEach(()=>{vi.restoreAllMocks();vi.unstubAllGlobals();clearCsrf();});
function context(ui:React.ReactNode){return render(<QueryClientProvider client={new QueryClient({defaultOptions:{queries:{retry:false}}})}><MemoryRouter>{ui}</MemoryRouter></QueryClientProvider>);}
function mocks(){return vi.fn(async(url:string,init?:RequestInit)=>{
  if(url.endsWith('/me'))return new Response(JSON.stringify({user:{id:'synthetic-sale',displayName:'Synthetic Sale',role:'sale',mustChangePassword:false},memberships:[]}));
  if(url.endsWith('/csrf'))return new Response('{"token":"synthetic-csrf"}');
  if(init?.method==='POST')return new Response(null,{status:204});
  if(url.endsWith('/status'))return new Response('{"status":{"transport":"SyntheticFake","synthetic":true,"workerEnabled":true,"externalPushAuthorized":false},"canManage":false}');
  if(url.endsWith('/preferences'))return new Response('{"version":0,"inboxEnabled":true,"pushEnabled":false,"categories":["over"]}');
  if(url.endsWith('/devices'))return new Response('[]');
  if(url.endsWith('/public-key'))return new Response('{"publicKey":null,"externalPushAuthorized":false}');
  if(url.endsWith('/unread-count'))return new Response('{"count":1}');
  if(url.includes('/api/notifications?'))return new Response('{"page":1,"size":12,"total":1,"items":[{"id":"notification","category":"over","code":"overdue_close","createdAt":"2026-12-16T00:00:00Z","readAt":null,"version":1}]}');
  throw new Error('Unexpected request');
});}
test('denied permission is explained without prompting and real push stays disabled',async()=>{
  const permission=vi.fn();vi.stubGlobal('Notification',{permission:'denied',requestPermission:permission});vi.stubGlobal('PushManager',class{});vi.stubGlobal('isSecureContext',true);
  Object.defineProperty(navigator,'serviceWorker',{value:{register:vi.fn(async()=>({}))},configurable:true});vi.stubGlobal('fetch',mocks());context(<Settings/>);
  await screen.findByText(/Quyền thông báo đang bị từ chối/);expect(permission).not.toHaveBeenCalled();expect(screen.queryByRole('button',{name:'Bật nhận trên thiết bị này'})).not.toBeInTheDocument();expect(await screen.findByRole('button',{name:'Đăng ký thiết bị kiểm thử'})).toBeEnabled();
});
test('inbox marks only the selected item via CSRF and leaves business resolution to the Sales workflow',async()=>{
  const fetch=mocks();vi.stubGlobal('fetch',fetch);context(<Inbox/>);await screen.findByText('Quá ngày chốt dự kiến');fireEvent.click(screen.getByRole('button',{name:'Đánh dấu đã đọc'}));await waitFor(()=>expect(fetch.mock.calls.some(([url])=>url==='/api/notifications/notification/read')).toBe(true));const call=fetch.mock.calls.find(([url])=>url==='/api/notifications/notification/read')!;expect(call[1]?.headers).toMatchObject({'X-CSRF-TOKEN':'synthetic-csrf'});expect(fetch.mock.calls.some(([url,init])=>url.includes('/sales/')&&init?.method==='POST')).toBe(false);
});
test('external subscribe is blocked before touching PushManager when not authorized',async()=>{
  const subscribe=vi.fn();await expect(registerBrowserPush({pushManager:{subscribe}} as unknown as ServiceWorkerRegistration,'unused',false,'Synthetic')).rejects.toThrow('chưa được phê duyệt');expect(subscribe).not.toHaveBeenCalled();
});
test('the Apple pilot sends a test only after an explicit action on the registered iPhone',async()=>{
  vi.stubGlobal('Notification',{permission:'granted'});
  vi.stubGlobal('PushManager',class{});
  vi.stubGlobal('matchMedia',vi.fn(()=>({matches:true})));
  vi.spyOn(navigator,'userAgent','get').mockReturnValue('iPhone');
  const fallback=mocks();
  const fetch=vi.fn((url:string,init?:RequestInit)=>{
    if(url.endsWith('/public-key'))return Promise.resolve(new Response('{"publicKey":"test-key","externalPushAuthorized":true}'));
    if(url.endsWith('/devices'))return Promise.resolve(new Response(JSON.stringify([
      {id:'other-device',name:'Other iPhone',currentBrowser:false,pushEnabled:true,createdAt:'2026-12-16T00:00:00Z'},
      {id:'current-device',name:'My iPhone',currentBrowser:true,currentSession:true,pushEnabled:true,createdAt:'2026-12-16T00:00:00Z'}
    ])));
    return fallback(url,init);
  });
  vi.stubGlobal('fetch',fetch);
  context(<Settings/>);
  const send=await screen.findByRole('button',{name:'Gửi thông báo thử'});
  expect(fetch.mock.calls.some(([url])=>url.endsWith('/test'))).toBe(false);
  fireEvent.click(send);
  await screen.findByText(/Apple đã nhận tin gửi thử/);
  expect(fetch.mock.calls.filter(([url])=>url.endsWith('/test')).map(([url])=>url))
    .toEqual(['/api/notifications/devices/current-device/test']);
});
test('logout clears the browser subscription and asks the service worker to close safe notifications',async()=>{
  const unsubscribe=vi.fn(async()=>true);const postMessage=vi.fn();Object.defineProperty(navigator,'serviceWorker',{value:{getRegistration:vi.fn(async()=>({pushManager:{getSubscription:vi.fn(async()=>({unsubscribe}))},active:{postMessage}}))},configurable:true});await clearNotificationClient();expect(unsubscribe).toHaveBeenCalledOnce();expect(postMessage).toHaveBeenCalledWith({type:'INTECH_LOGOUT'});
});
