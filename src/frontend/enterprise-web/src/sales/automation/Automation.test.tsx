import {afterEach,expect,test,vi} from 'vitest';
import {fireEvent,render,screen,waitFor} from '@testing-library/react';
import {QueryClient,QueryClientProvider} from '@tanstack/react-query';
import {MemoryRouter} from 'react-router-dom';
import ReportEditor from './ReportEditor';
import {deliveryLabels,type ReportConfig} from './contracts';
import {classificationLabel,classificationOptions} from '../classification';
import {clearCsrf} from '../../core-api';

afterEach(()=>{vi.unstubAllGlobals();clearCsrf();});
test('classification is nullable and independent of theo/bo evaluation',()=>{expect(classificationLabel(null)).toBe('Chưa phân loại');expect(classificationOptions.map(o=>o.label)).toEqual(['Gấp','Tiềm năng','Chưa gấp']);expect(classificationOptions.map(o=>o.value)).not.toContain('theo');});
test('transport labels distinguish acceptance from ambiguous and retry states',()=>{expect(deliveryLabels.Sent).toBe('Vận chuyển đã chấp nhận');expect(deliveryLabels.Ambiguous).toContain('Chưa rõ');expect(deliveryLabels.RetryScheduled).toContain('thử lại');});
test('report editor sends typed schedule and IDs with CSRF and frozen version',async()=>{
  let body:unknown;let version='';vi.stubGlobal('fetch',vi.fn(async(url:string,init?:RequestInit)=>{if(url.endsWith('/csrf'))return new Response('{"token":"synthetic-csrf"}');if(url.includes('/recipient-options'))return new Response('[{"id":"sale","displayName":"Synthetic Sale","role":"sale"}]');if(init?.method==='PUT'){body=JSON.parse(String(init.body));version=(init.headers as Record<string,string>)['If-Match'];expect((init.headers as Record<string,string>)['X-CSRF-TOKEN']).toBe('synthetic-csrf');return new Response('{"id":"report"}');}if(url.endsWith('/lookups'))return new Response('{"companies":[{"id":"co","code":"ISV"}],"units":[],"people":[{"id":"sale","displayName":"Synthetic Sale","role":"sale","companyId":"co","businessUnitId":null}],"currentUser":{"id":"admin","role":"admin","displayName":"Synthetic Admin"}}');return new Response('{"user":{"id":"admin","mustChangePassword":false},"memberships":[]}');}));
  const existing:ReportConfig={id:'report',version:7,createdAt:'',activatedAt:'',definition:{name:'Synthetic schedule',companyId:'co',businessUnitId:null,enabled:false,hours:[8,13],days:[1,3],timeZone:'Asia/Ho_Chi_Minh',contentTypes:['over','sales'],recipientRoles:[],recipientIds:['sale'],ccIds:[],subject:'Báo cáo {ngay}',intro:'Mở đầu',outro:'Kết',showTeam:true,teamIds:[],blocks:[]}};
  const cache = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  cache.setQueryData(['session'], { user: { id: 'admin', mustChangePassword: false }, memberships: [] });
  render(<QueryClientProvider client={cache}><MemoryRouter><ReportEditor existing={existing} onSaved={()=>{}} onCancel={()=>{}}/></MemoryRouter></QueryClientProvider>);await screen.findByDisplayValue('Synthetic schedule');await waitFor(()=>expect(screen.getByRole('combobox',{name:/^Người nhận chọn thêm/})).toHaveTextContent('Synthetic Sale'));fireEvent.click(screen.getByRole('button',{name:'Lưu cấu hình báo cáo'}));await waitFor(()=>expect(body).toBeDefined());expect(body).toMatchObject({hours:[8,13],days:[1,3],recipientIds:['sale'],timeZone:'Asia/Ho_Chi_Minh'});expect(version).toBe('"7"');
});
