import { afterEach, expect, test, vi } from 'vitest';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { createMemoryRouter, MemoryRouter, RouterProvider } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { clearCsrf, CoreError } from '../core-api';
import { CommandForm, Fields } from './shared';
import { decodeSalesJson, money, businessDate, validMoney } from './money';
import { salesError, useSalesQuery } from './api';
import { TransitionControls } from './opportunities/WorkflowSections';
import { QuoteSection, CareSection } from './opportunities/QuotesCare';
import { useDashboard } from './reporting/Dashboard';
import type { Capabilities, Opportunity, OpportunityDetail } from './contracts';
afterEach(() => { vi.unstubAllGlobals(); clearCsrf(); });
const caps: Capabilities = { canCreate: true, canEdit: true, canArchive: true, canRestore: false, canReassign: false, canCorrectResult: true, canManageTargets: false, canTransfer: false, canEvaluate: true, canSurvey: false, transitions: [] };
function harness(ui: React.ReactNode, cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })) { return <QueryClientProvider client={cache}><MemoryRouter>{ui}</MemoryRouter></QueryClientProvider>; }
function draftHarness(ui: React.ReactNode, cache = new QueryClient()) {
  return <QueryClientProvider client={cache}><RouterProvider router={createMemoryRouter([{ path: '/', element: ui }])}/></QueryClientProvider>;
}
test('money preserves the JSON source before Number rounds it and formats exact VND', () => {
  const result = decodeSalesJson('{"value":9007199254740993.01,"version":3,"months":[9007199254740993.01,0.1],"count":2}') as { value: string; version: number; months: string[] };
  expect(result.value).toBe('9007199254740993.01'); expect(result.months).toEqual(['9007199254740993.01','0.1']); expect(result.version).toBe(3); expect(money(result.value)).toBe('9.007.199.254.740.993,01\u00a0₫'); expect(money('0')).toBe('0\u00a0₫');
});
test('money rejects precision overflow and business dates handle Vietnam midnight', () => {
  expect(validMoney('0.001')).toBe(false); expect(validMoney('1000000000000000000')).toBe(false); expect(validMoney('1e3')).toBe(false); expect(money('invalid')).toBe('—'); expect(businessDate('2026-12-31T17:00:00Z')).toBe('01/01/2027'); expect(businessDate('2026-12-31')).toBe('31/12/2026');
});
test('forms keep native required and exact decimal validation without numeric inputs', () => {
  render(harness(<Fields values={{ amount: '' }} onChange={() => {}} specs={[{ name: 'amount', label: 'Giá trị', type: 'money', required: true }]}/>));
  const input = screen.getByLabelText(/Giá trị/); expect(input).toHaveAttribute('type','text'); expect(input).toHaveAttribute('required'); expect((input as HTMLInputElement).checkValidity()).toBe(false);
  fireEvent.change(input, { target: { value: '0.001' } }); expect((input as HTMLInputElement).checkValidity()).toBe(false);
});
test('conflict keeps entered text and frozen If-Match even after background props change', async () => {
  const versions: string[] = []; vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => { if (url.endsWith('/csrf')) return new Response('{"token":"synthetic-csrf"}'); versions.push((init?.headers as Record<string,string>)['If-Match']); return new Response('{"title":"Version conflict"}', { status: 412 }); }));
  const cache = new QueryClient(); const form = (version: number) => harness(<CommandForm initial={{ name: 'Original' }} specs={[{ name: 'name', label: 'Tên', required: true }]} path="/customers/fixture" version={version}/>, cache);
  const view = render(form(3)); fireEvent.change(screen.getByRole('textbox', { name: /^Tên/ }), { target: { value: 'Edited locally' } }); view.rerender(form(9)); fireEvent.click(screen.getByRole('button', { name: 'Lưu thay đổi' }));
  expect(await screen.findByRole('alert')).toHaveTextContent('Nội dung bạn nhập vẫn được giữ'); expect(screen.getByRole('textbox', { name: /^Tên/ })).toHaveValue('Edited locally'); expect(versions).toEqual(['"3"']);
});
test.each([401,403,404,409,412,503])('Sales error %s gives recovery guidance without raw provider details', status => { const error = new CoreError(status); expect(salesError(error)).not.toBe(''); expect(salesError(error)).not.toContain('private-provider'); });
test('pipeline renders only server actions and cannot enable a failed prerequisite', () => {
  render(harness(<TransitionControls opportunity={{ id: 'synthetic-opportunity', stage: 'moi', version: 1 } as Opportunity} capabilities={{ ...caps, transitions: [{ stage: 'khao_sat', allowed: false, reason: 'Cần đánh giá theo dự án', requiresReason: false }] }}/>));
  expect(screen.getByRole('button', { name: 'Chuyển sang: Khảo sát' })).toBeDisabled(); expect(screen.getByText('Cần đánh giá theo dự án')).toBeVisible(); expect(screen.queryByRole('button', { name: /Trúng/ })).not.toBeInTheDocument();
});
test('quotation submission sends the exact decimal string and parent version with CSRF', async () => {
  let received: Record<string, unknown> | undefined;
  let promotion: Record<string, unknown> | undefined;
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (url.endsWith('/csrf')) return new Response('{"token":"synthetic-csrf"}');
    if (url.includes('/quote-drafts/latest')) return new Response(null, { status: 204 });
    expect((init?.headers as Record<string,string>)['X-CSRF-TOKEN']).toBe('synthetic-csrf');
    const body = JSON.parse(String(init?.body)) as Record<string, unknown>;
    if (url.endsWith('/promote')) {
      expect((init?.headers as Record<string,string>)['If-Match']).toBe('"4"');
      promotion = body;
      return new Response('{"id":"synthetic"}');
    }
    received = body.fields as Record<string, unknown>;
    return new Response('{"id":"quote","version":4,"updatedAt":"2026-12-20T00:00:00Z"}');
  }));
  const detail = { opportunity: { id: 'synthetic', version: 3, quoteNo: '', quoteValue: '0', quoteDate: null }, quotes: [], cares: [], intake: {} } as unknown as OpportunityDetail;
  render(draftHarness(<QuoteSection detail={detail} capabilities={caps}/>));
  fireEvent.click(screen.getByRole('button', { name: 'Thêm lần báo giá' }));
  fireEvent.change(await screen.findByLabelText(/Giá trị báo giá/), { target: { value: '9007199254740993.01' } });
  fireEvent.click(screen.getByRole('button', { name: 'Lưu báo giá' }));
  await waitFor(() => expect(promotion).toEqual({ parentVersion: 3 }));
  expect(received).toMatchObject({ amount: '9007199254740993.01' });
});
test('Sales query cache keys isolate accounts after a session changes', async () => {
  const cache = new QueryClient({ defaultOptions: { queries: { retry: false } } }); cache.setQueryData(['session'], { user: { id: 'user-b', mustChangePassword: false }, memberships: [] }); cache.setQueryData(['sales','user-a','customers'], { name: 'Private A' });
  vi.stubGlobal('fetch', vi.fn(async (url: string) => new Response(url.includes('/auth/me') ? '{"user":{"id":"user-b","mustChangePassword":false},"memberships":[]}' : '{"name":"Visible B"}')));
  function Probe() { const query = useSalesQuery<{ name: string }>(['customers'], '/customers'); return <p>{query.data?.name || 'Loading'}</p>; }
  render(harness(<Probe/>, cache)); expect(await screen.findByText('Visible B')).toBeVisible(); expect(screen.queryByText('Private A')).not.toBeInTheDocument();
});

test('care submission preserves responsible ID, pending state, next date and parent version', async () => {
  let body: Record<string,unknown> | undefined; let promotion: Record<string,unknown> | undefined;
  vi.stubGlobal('fetch',vi.fn(async(url:string,init?:RequestInit)=>{
    if(url.endsWith('/csrf'))return new Response('{"token":"synthetic-csrf"}');
    if(url.includes('/care-drafts/latest')) return new Response(null, {status:204});
    if(init?.method==='POST'){
      const input=JSON.parse(String(init.body)) as Record<string,unknown>;
      if(url.endsWith('/promote')){promotion=input;return new Response('{"id":"synthetic"}');}
      body=input.fields as Record<string,unknown>;
      return new Response('{"id":"care","version":2,"updatedAt":"2026-12-20T00:00:00Z"}');
    }
    if(url.endsWith('/catalogs'))return new Response('{"activities":["Gọi điện"]}');
    if(url.endsWith('/lookups'))return new Response('{"companies":[],"units":[],"currentUser":{"id":"owner"},"people":[{"id":"owner","displayName":"Synthetic Sale","role":"sale","companyId":"co","businessUnitId":null}]}');
    return new Response('{"user":{"id":"owner","mustChangePassword":false},"memberships":[]}');
  }));
  const cache=new QueryClient({defaultOptions:{queries:{retry:false}}});
  render(draftHarness(<CareSection detail={{opportunity:{id:'synthetic',version:7,ownerId:'owner',companyId:'co',businessUnitId:null,nextAction:'',nextDate:null},cares:[]} as unknown as OpportunityDetail} capabilities={caps}/>,cache));
  await waitFor(()=>expect(cache.getQueryData(['sales','owner','catalogs'])).toBeDefined());
  await waitFor(()=>expect(cache.getQueryData(['sales','owner','lookups'])).toBeDefined());
  fireEvent.click(screen.getByRole('button',{name:'Thêm chăm sóc'}));
  fireEvent.change(await screen.findByLabelText(/Nội dung \/ kết quả chăm sóc/),{target:{value:'Synthetic pending action'}});
  fireEvent.change(screen.getByLabelText(/^Việc tiếp theo/),{target:{value:'Synthetic follow-up'}});
  fireEvent.change(screen.getByLabelText(/^Hạn việc tiếp theo/),{target:{value:'2026-12-20'}});
  fireEvent.click(screen.getByRole('button',{name:'Lưu chăm sóc'}));
  await waitFor(()=>expect(promotion).toEqual({parentVersion:7}));
  expect(body).toMatchObject({responsibleId:'owner',completed:'false',nextAction:'Synthetic follow-up',nextDate:'2026-12-20'});
});

test('dashboard sends URL period, company, BU and owner filters to the authoritative API', async () => {
  const requested:string[]=[];vi.stubGlobal('fetch',vi.fn(async(url:string)=>{requested.push(url);return new Response(url.includes('/auth/me')?'{"user":{"id":"synthetic-user","mustChangePassword":false},"memberships":[]}':'{"customerCount":3}');}));
  function Probe(){const q=useDashboard();return <p>{q.data?.customerCount}</p>;}
  render(<QueryClientProvider client={new QueryClient({defaultOptions:{queries:{retry:false}}})}><MemoryRouter initialEntries={['/sales?year=2026&month=7&companyId=co&businessUnitId=bu&ownerId=owner']}><Probe/></MemoryRouter></QueryClientProvider>);
  expect(await screen.findByText('3')).toBeVisible();expect(requested.some(url=>url.includes('/dashboard?year=2026&month=7&companyId=co&businessUnitId=bu&ownerId=owner'))).toBe(true);
});
