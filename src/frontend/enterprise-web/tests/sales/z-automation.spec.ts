import {test,expect,chromium,type Page} from '@playwright/test';
import fs from 'node:fs';
import path from 'node:path';
import {api,field,login,ownedManifest,restartApi,select} from './helpers';
import type {Customer,Lookups,Opportunity,Page as SalesPage} from '../../src/sales/contracts';
import type {ReportConfig,ReportRun,ReportDelivery} from '../../src/sales/automation/contracts';

async function discardFixtureDraft(page: Page, id: string | null) {
  expect(id).toBeTruthy();
  const draft = await api<{ version: number }>(page, '/api/sales/drafts/' + id);
  expect(draft.status).toBe(200);
  expect((await api(page, '/api/sales/drafts/' + id, 'DELETE', undefined, draft.data.version)).status).toBe(204);
}
async function shot(page:Page,name:string){await page.locator('.MuiPopover-root').waitFor({state:'detached'});await page.evaluate(()=>document.fonts.ready);await page.evaluate(()=>window.scrollTo({top:0,behavior:'instant'}));await page.screenshot({path:path.resolve('../../../artifacts/phase05-screenshots',name+'.png'),animations:'disabled'});}

test('Phase 10.3 resumes after closing before debounce and never saves an untouched drawer', async ({page}) => {
  await login(page, 'sale-isv-01');
  const count = async () => (await api<SalesPage<{ id:string }>>(page, '/api/sales/drafts')).data.total;
  const before = await count();
  await page.goto('/sales/opportunities/new?fresh=1');
  await expect(field(page, 'Tên cơ hội / dự án')).toBeVisible();
  await page.getByRole('button', { name:'Đóng', exact:true }).click();
  await expect(page).toHaveURL(/\/sales\/opportunities$/);
  expect(await count()).toBe(before);
  await page.getByRole('link', { name:'Thêm cơ hội', exact:true }).click();
  await field(page, 'Tên cơ hội / dự án').fill('P103 flush on close');
  await page.getByRole('button', { name:'Đóng', exact:true }).click();
  await expect(page).toHaveURL(/\/sales\/opportunities$/);
  await page.getByRole('link', { name:'Thêm cơ hội', exact:true }).click();
  await expect(field(page, 'Tên cơ hội / dự án')).toHaveValue('P103 flush on close');
  expect(await count()).toBe(before + 1);
  await expect(page.getByRole('button', { name:'Bỏ bản nháp', exact:true })).toHaveCount(0);
  await discardFixtureDraft(page, new URL(page.url()).searchParams.get('draft'));
  expect(await count()).toBe(before);
});

test('Phase 10.3 retries the same creation when PostgreSQL commits but the response is lost', async ({page}) => {
  await login(page, 'sale-isv-01');
  await page.goto('/sales/opportunities/new?fresh=1');
  const original = await api<SalesPage<{ id:string }>>(page, '/api/sales/drafts');
  let committed = '';
  await page.route('**/api/sales/drafts', async route => {
    if (route.request().method() !== 'POST' || committed) return route.continue();
    const response = await route.fetch();
    expect(response.status()).toBe(200);
    committed = (await response.json() as { id:string }).id;
    await route.abort('connectionreset');
  });
  await field(page, 'Tên cơ hội / dự án').fill('P103 ambiguous creation');
  await expect(page.getByRole('status')).toContainText('Đã tự lưu');
  expect(new URL(page.url()).searchParams.get('draft')).toBe(committed);
  const after = await api<SalesPage<{ id:string }>>(page, '/api/sales/drafts');
  expect(after.data.total).toBe(original.data.total + 1);
  await expect(page.getByRole('button', { name:'Bỏ bản nháp', exact:true })).toHaveCount(0);
  await discardFixtureDraft(page, new URL(page.url()).searchParams.get('draft'));
});

test('opportunity attachment picker sends a draft version and the selected stage', async ({ page }) => {
  await login(page, 'sale-isv-01');
  const me = (await api<{ user: { id: string } }>(page, '/api/auth/me')).data;
  const first = (await api<SalesPage<Opportunity>>(page,
    '/api/sales/opportunities?size=1&activeOnly=true&ownerId=' + me.user.id)).data.items[0];
  const files = new Map<string, { id: string; stage: string; name: string; contentType: string; bytes: number; state: string; version: number }>();
  const pdf = Buffer.from('%PDF-1.4\nSynthetic attachment\n%%EOF');
  await page.route('**/api/sales/storage-status', route =>
    route.fulfill({ json: { configured: true, available: true } }));
  await page.route(/\/api\/sales\/(drafts|opportunities)\/[^/]+\/attachments(?:\?.*)?$/, async route => {
    const request = route.request();
    const url = new URL(request.url());
    const previous = files.get(url.pathname);
    if (request.method() === 'GET') {
      return route.fulfill({ json: { items: previous ? [previous] : [], maxBytes: 3145728, allowedTypes: ['application/pdf'] } });
    }
    expect(request.method()).toBe('POST');
    expect(request.postDataBuffer()).toEqual(pdf);
    const stage = url.searchParams.get('stage') ?? '';
    if (url.pathname.includes('/drafts/')) {
      expect(stage).toBe('moi');
      expect(request.headers()['if-match']).toMatch(/^"\d+"$/);
    } else expect(stage).toBe('khao_sat');
    const file = { id: 'test-attachment', stage, name: request.headers()['x-file-name'], contentType: 'application/pdf', bytes: pdf.length, state: 'Ready', version: 1 };
    files.set(url.pathname, file);
    await route.fulfill({ json: file });
  });
  const picker = page.getByLabel('Chọn tệp đính kèm');
  const attach = page.getByRole('button', { name: 'Đính kèm tệp', exact: true });
  await page.goto('/sales/opportunities/new?fresh=1');
  await select(page, 'Công ty', 'ISV');
  await expect(attach).toBeEnabled();
  await picker.setInputFiles({ name: 'draft.pdf', mimeType: 'application/pdf', buffer: pdf });
  await expect(page.getByText('draft.pdf', { exact: true })).toBeVisible();
  const draftId = new URL(page.url()).searchParams.get('draft');
  await discardFixtureDraft(page, draftId);

  await page.goto('/sales/opportunities/' + first.id + '?tab=survey');
  await expect(attach).toBeEnabled();
  await picker.setInputFiles({ name: 'survey.pdf', mimeType: 'application/pdf', buffer: pdf });
  await expect(page.getByText('survey.pdf', { exact: true })).toBeVisible();
  await expect(page.getByRole('link', { name: 'Tải xuống' }))
    .toHaveAttribute('href', '/api/sales/opportunities/' + first.id + '/attachments/test-attachment/content');
});

test('compact opportunity register keeps paging visible and assistant movement works with mouse and keyboard', async ({ page }) => {
  await login(page, 'director-demo');
  await page.goto('/sales/opportunities');
  const register = page.getByRole('table', { name: 'Danh sách cơ hội' });
  const firstRow = register.getByRole('row').nth(1);
  await expect(firstRow).toBeVisible();
  const expectedPage = await api<SalesPage<Opportunity>>(page, '/api/sales/opportunities?size=15&page=2&includeSummary=true');
  expect(expectedPage.status).toBe(200);
  expect(expectedPage.data.pageNumber).toBe(2);
  expect(expectedPage.data.items.length).toBeGreaterThan(0);
  await expect(firstRow).not.toContainText(/@example\.invalid|Chưa phân loại/);
  expect(await page.evaluate(async () => {
    await document.fonts.ready;
    return getComputedStyle(document.body).fontFamily.includes('Inter Variable') &&
      [...document.fonts].some(font => font.family.replace(/["']/g, '') === 'Inter Variable' && font.status === 'loaded');
  })).toBe(true);

  const assistantButton = page.getByRole('button', { name: 'Trợ lý', exact: true });
  await assistantButton.click();
  const assistant = page.getByRole('region', { name: 'Trợ lý INTECH' });
  const grip = assistant.getByRole('button', { name: 'Di chuyển Trợ lý' });
  const header = (await page.getByRole('banner').boundingBox())!;
  await expect.poll(async () => (await assistant.boundingBox())?.y ?? 0).toBeGreaterThan(header.y + header.height);
  const start = (await assistant.boundingBox())!;
  const handle = (await grip.boundingBox())!;
  await page.mouse.move(handle.x + handle.width / 2, handle.y + handle.height / 2);
  await page.mouse.down();
  await page.mouse.move(handle.x + handle.width / 2 - 220, handle.y + handle.height / 2 + 45, { steps: 8 });
  await page.mouse.up();
  await expect.poll(async () => (await assistant.boundingBox())!.x).toBeLessThan(start.x - 180);
  const dragged = (await assistant.boundingBox())!;
  await grip.focus();
  await grip.press('ArrowLeft');
  await expect.poll(async () => (await assistant.boundingBox())!.x).toBeLessThan(dragged.x - 20);
  await grip.press('Home');
  await expect.poll(async () => Math.abs((await assistant.boundingBox())!.x - start.x)).toBeLessThan(2);
  await grip.press('Escape');
  await expect(assistant).toHaveCount(0);
  await expect(assistantButton).toBeFocused();
  await assistantButton.click();

  let release = () => {};
  const gate = new Promise<void>(resolve => { release = resolve; });
  await page.route(/\/api\/sales\/opportunities\?/, async route => {
    const params = new URL(route.request().url()).searchParams;
    if (params.get('page') === '2' && params.get('includeSummary') === 'true') await gate;
    await route.continue();
  });
  try {
    await page.getByRole('button', { name: 'Sau', exact: true }).click();
    await expect(page.getByRole('progressbar', { name: 'Đang tải trang' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Sau', exact: true })).toBeDisabled();
  } finally { release(); }
  const { total, pageSize, items } = expectedPage.data;
  await expect(page.getByText(`${total} hồ sơ · Trang 2/${Math.ceil(total / pageSize)}`, { exact: true })).toBeVisible();
  await expect(firstRow).toContainText(items[0].name);
  await expect(page.getByRole('progressbar', { name: 'Đang tải trang' })).toHaveCount(0);
  await expect(assistant).toBeVisible();
});

test('clicking a sales revenue value opens that salesperson and leaves totals passive', async ({ page }) => {
  await login(page, 'director-demo');
  await page.goto('/sales/results');
  const table = page.getByRole('table', { name: 'Doanh số từng sale' });
  const first = table.getByRole('row').nth(1);
  const seller = await first.getByRole('button').innerText();
  await first.getByRole('cell').nth(1).click();
  await expect(page).toHaveURL(/detailSale=/);
  await expect(page.getByRole('heading', { name: 'Cơ hội của ' + seller })).toBeVisible();
  const selected = page.url();
  await table.getByRole('row').filter({ hasText: 'Tổng cộng' }).getByRole('cell').nth(1).click();
  await expect(page).toHaveURL(selected);
});

test('Sales workspace keeps care input while navigating and shows scoped trends and settings', async ({ page }) => {
  await login(page, 'sale-isv-01');
  await page.goto('/sales/opportunities');
  await expect(page.getByRole('link', { name: 'Bản nháp cơ hội', exact: true })).toHaveCount(0);
  const extra = page.getByRole('button', { name: 'Bộ lọc khác', exact: true });
  await expect(extra).toHaveAttribute('aria-expanded', 'false');
  await extra.click();
  await expect(page.getByRole('combobox', { name: /^Dịch vụ/ })).toBeVisible();

  const me = (await api<{ user: { id: string }; memberships: { companyId: string }[] }>(page, '/api/auth/me')).data;
  const first = (await api<SalesPage<Opportunity>>(page, `/api/sales/opportunities?size=1&activeOnly=true&ownerId=${me.user.id}`)).data.items[0];
  await page.goto(`/sales/opportunities/${first.id}?tab=care`);
  const add = page.getByRole('button', { name: 'Thêm chăm sóc', exact: true });
  const content = field(page, 'Nội dung / kết quả chăm sóc');
  await add.click();
  await content.fill('Synthetic care still being entered');
  await page.getByRole('button', { name: 'Đóng biểu mẫu chăm sóc', exact: true }).click();
  await add.click();
  await expect(content).toHaveValue('Synthetic care still being entered');
  const overview = page.getByRole('tab', { name: 'Tổng quan', exact: true });
  const care = page.getByRole('tab', { name: 'Chăm sóc', exact: true });
  await overview.click();
  await expect(overview).toHaveAttribute('aria-selected', 'true');
  await care.click();
  await expect(care).toHaveAttribute('aria-selected', 'true');
  await add.click();
  await expect(content).toHaveValue('Synthetic care still being entered');
  const saved = await api<{ opportunity: Opportunity; cares: { content: string }[] }>(page, '/api/sales/opportunities/' + first.id);
  expect(saved.data.opportunity.version).toBe(first.version);
  expect(saved.data.cares.some(row => row.content === 'Synthetic care still being entered')).toBe(false);

  const company = me.memberships[0].companyId;
  await page.goto(`/sales/trends?year=2026&month=12&companyId=${company}`);
  const report = await api<{ groups: { customers: number; newCustomers: number }[]; topCustomers: { id: string }[] }>(page,
    `/api/sales/trends/summary?year=2026&month=12&companyId=${company}`);
  expect(report.status).toBe(200);
  const chart = await api<{ count: number }[]>(page, `/api/sales/trends?year=2026&month=12&dimension=industry&companyId=${company}`);
  expect(chart.status).toBe(200);
  expect(report.data.groups.reduce((total, row) => total + row.newCustomers, 0)).toBe(chart.data.reduce((total, row) => total + row.count, 0));
  expect(report.data.topCustomers.length).toBeGreaterThan(0);
  for (const row of report.data.topCustomers) expect((await api(page, '/api/sales/customers/' + row.id)).status).toBe(200);
  await expect(page.getByRole('table', { name: 'Tổng hợp khách hàng theo nhóm' })).toBeVisible();
  await expect(page.getByRole('table', { name: 'Khách hàng có nhiều cơ hội nhất' })).toBeVisible();
  await shot(page, 'desktop-workspace-trends');
  await page.getByRole('button', { name: 'Trợ lý', exact: true }).click();
  const assistant = page.getByRole('region', { name: 'Trợ lý INTECH', exact: true });
  await assistant.getByRole('button', { name: 'Dự án của tôi', exact: true }).click();
  await expect(assistant.getByText(/cơ hội đang theo dõi do bạn phụ trách/)).toBeVisible();
  await page.getByRole('link', { name: /^Cơ hội & chăm sóc/ }).click();
  await expect(page.getByRole('heading', { name: 'Cơ hội & chăm sóc', exact: true })).toBeVisible();
  await expect(assistant).toBeVisible();
  const intakeStage = page.getByRole('button', { name: /^Tiếp nhận \(/ });
  await intakeStage.click();
  await expect(intakeStage).toHaveAttribute('aria-pressed', 'true');
  await expect(assistant).toBeVisible();
  await shot(page, 'desktop-workspace-assistant');
  await assistant.getByRole('button', { name: 'Đóng', exact: true }).click();
  const register = page.getByRole('table', { name: 'Danh sách cơ hội' });
  const activity = page.waitForResponse(response => /\/api\/sales\/opportunities\/[^/]+\/history\?page=1&size=4$/.test(response.url()));
  await register.getByRole('row').nth(1).getByRole('cell').nth(1).click();
  const drawer = page.getByRole('dialog');
  await expect(drawer.getByRole('heading', { name: 'Lịch sử hoạt động' })).toBeVisible();
  expect((await activity).ok()).toBe(true);
  await expect(drawer.getByRole('list', { name: 'Các hoạt động' })).toBeVisible();
  await drawer.getByRole('button', { name: /Xem toàn bộ/ }).click();
  await expect(drawer.getByRole('tab', { name: 'Lịch sử', exact: true })).toHaveAttribute('aria-selected', 'true');
  await expect(drawer.getByRole('list', { name: 'Các hoạt động' })).toBeVisible();
  await page.goto(`/sales/alerts?companyId=${company}`);
  await page.locator('main a[href^="/sales/alerts/"]').first().click();
  await expect(page.getByRole('dialog').getByRole('heading', { name: 'Thông tin cơ hội' })).toBeVisible();
  await page.getByRole('dialog').getByRole('button', { name: 'Đóng', exact: true }).click();
  await expect(page).toHaveURL(`/sales/alerts?companyId=${company}`);
  await page.getByRole('link', { name: 'Cài đặt', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Cài đặt', exact: true })).toBeVisible();
  await expect(page.getByRole('main').getByRole('link', { name: /^Đổi mật khẩu/ })).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Tài khoản & tổ chức', exact: true })).toHaveCount(0);
  await page.getByRole('searchbox', { name: 'Tìm cài đặt' }).fill('doi mat khau');
  await expect(page.getByRole('main').getByRole('link', { name: /^Đổi mật khẩu/ })).toBeVisible();
  await expect(page.getByRole('main').getByRole('link', { name: /^Thông báo cá nhân/ })).toHaveCount(0);
  await shot(page, 'desktop-workspace-settings');
});
async function outcome(value:'Accepted'|'Rejected'|'Retryable'|'Ambiguous'){
  const dir=ownedManifest().directory;const runtime=()=>JSON.parse(fs.readFileSync(path.join(dir,'runtime.json'),'utf8')) as {workerRestartCount:number};const previous=runtime().workerRestartCount;
  fs.writeFileSync(path.join(dir,'report-outcome'),value,{mode:0o600});await expect.poll(()=>runtime().workerRestartCount).toBeGreaterThan(previous);
}
test('P05-01 autosave recovers after refresh and API restart, then promotes once with classification',async({page,browser})=>{
  test.setTimeout(150000);await login(page,'sale-isv-01');await page.goto('/sales/opportunities/new');await field(page,'Tên cơ hội / dự án').fill('P05 Synthetic recovered opportunity');await select(page,'Phân loại dự án','Gấp');
  await expect(page.getByRole('status')).toContainText('Đã tự lưu');const id=new URL(page.url()).searchParams.get('draft');expect(id).toBeTruthy();
  const before=(await api<SalesPage<Opportunity>>(page,'/api/sales/opportunities?size=100')).data.total;await page.reload();await expect(field(page,'Tên cơ hội / dự án')).toHaveValue('P05 Synthetic recovered opportunity');await restartApi(page);await page.reload();await expect(field(page,'Tên cơ hội / dự án')).toHaveValue('P05 Synthetic recovered opportunity');
  const draft=(await api<{fields:Record<string,string>;version:number}>(page,'/api/sales/drafts/'+id)).data;const bad=await api(page,'/api/sales/drafts/'+id+'/promote','POST',{},draft.version);expect(bad.status).toBe(400);expect((await api<SalesPage<Opportunity>>(page,'/api/sales/opportunities?size=100')).data.total).toBe(before);
  const customers=(await api<SalesPage<Customer>>(page,'/api/sales/customers?size=1')).data;expect(customers.items).toHaveLength(1);const customer=customers.items[0];await page.getByLabel('Tìm khách hàng để chọn').fill(customer.name);await select(page,'Khách hàng',customer.name);await field(page,'Giá trị dự kiến').fill('123456789.12');await field(page,'Ngày chốt dự kiến').fill('2026-12-31');await select(page,'Dịch vụ','Phòng sạch');await select(page,'Đội kinh doanh','IFS');await expect(page.getByRole('status')).toContainText('Đã tự lưu');
  await shot(page,'desktop-draft-autosave');await page.getByRole('button',{name:'Đóng',exact:true}).click();await page.getByRole('link',{name:'Thêm cơ hội',exact:true}).click();await expect(field(page,'Giá trị dự kiến')).toHaveValue('123456789.12');
  const response=page.waitForResponse(r=>r.url().endsWith('/api/sales/drafts/'+id+'/promote')&&r.request().method()==='POST');await page.getByRole('button',{name:'Tạo cơ hội',exact:true}).click();const r=await response;expect(r.status()).toBe(200);const opportunity=await r.json() as Opportunity;expect(opportunity.classification).toBe('urgent');const promoted=await api<Opportunity>(page,'/api/sales/drafts/'+id+'/promote','POST',{},1);expect(promoted.status).toBe(200);expect(promoted.data.id).toBe(opportunity.id);
  await page.goto('/sales/opportunities?classification=urgent');await expect(page.getByRole('row').filter({hasText:'P05 Synthetic recovered opportunity'})).toContainText('Gấp');await page.goto('/sales/opportunities/'+opportunity.id);await page.getByRole('button',{name:'Sửa cơ hội',exact:true}).click();await select(page,'Phân loại dự án','Tiềm năng');await page.getByRole('button',{name:'Lưu cơ hội',exact:true}).click();await expect(page.getByText('Tiềm năng',{exact:true}).last()).toBeVisible();await page.getByRole('tab',{name:'Lịch sử',exact:true}).click();await expect(page.getByRole('list',{name:'Các hoạt động'})).toContainText(/Classification|Phân loại/);await shot(page,'desktop-classification-history');
  const another=await browser.newContext();const other=await another.newPage();await login(other,'sale-isv-02');expect((await api(other,'/api/sales/drafts/'+id)).status).toBe(404);await another.close();
});

test('P05-02 concurrent autosave preserves local text and interrupted save can be retried',async({page})=>{
  await login(page,'sale-isv-01');await page.goto('/sales/opportunities/new');await field(page,'Tên cơ hội / dự án').fill('P05 conflict draft');await expect(page.getByRole('status')).toContainText('Đã tự lưu');const url=page.url();const second=await page.context().newPage();await second.goto(url);await expect(field(second,'Tên cơ hội / dự án')).toHaveValue('P05 conflict draft');
  await field(page,'Tên cơ hội / dự án').fill('P05 winning autosave');await expect(page.getByRole('status')).toContainText('Đã tự lưu');await field(second,'Tên cơ hội / dự án').fill('P05 losing local text');await expect(second.getByRole('alert')).toContainText('Nội dung bạn nhập vẫn được giữ');await expect(field(second,'Tên cơ hội / dự án')).toHaveValue('P05 losing local text');await shot(second,'desktop-draft-conflict');await second.close();
  await page.context().setOffline(true);await field(page,'Tên cơ hội / dự án').fill('P05 interrupted local text');await expect(page.getByRole('status')).toContainText('Mất mạng');await page.context().setOffline(false);await expect(page.getByRole('status')).toContainText('Đã tự lưu');await page.reload();await expect(field(page,'Tên cơ hội / dự án')).toHaveValue('P05 interrupted local text');
  await discardFixtureDraft(page, new URL(url).searchParams.get('draft'));
});

test('P05-03 report editor preview manual delivery failed transport retry and alert configuration use persisted APIs',async({page})=>{
  test.setTimeout(180000);await login(page,'manager-isv-demo');const lookups=(await api<Lookups>(page,'/api/sales/lookups')).data;const sale=(await api<Lookups['people']>(page,'/api/sales/reporting/recipient-options?companyId='+lookups.companies.find(c=>c.code==='ISV')!.id)).data.find(p=>p.role==='sale')!;await page.goto('/sales/reports');await page.getByRole('button',{name:'Tạo cấu hình báo cáo',exact:true}).click();await field(page,'Tên cấu hình').fill('P05 synthetic automation report');await select(page,'Công ty báo cáo','ISV');
  await page.getByRole('combobox',{name:/^Người nhận chọn thêm/}).click();await page.getByRole('option',{name:sale.displayName,exact:true}).click();await page.keyboard.press('Escape');await page.getByRole('button',{name:'Thêm khối báo cáo',exact:true}).click();await field(page,'Tên khối 1').fill('Khối tổng hợp giả lập');await page.getByRole('combobox',{name:/^Thành viên khối 1/}).click();await page.getByRole('option',{name:sale.displayName,exact:true}).click();await page.keyboard.press('Escape');await shot(page,'desktop-report-editor');
  const saved=page.waitForResponse(r=>r.url().endsWith('/api/sales/reporting/configurations')&&r.request().method()==='POST');await page.getByRole('button',{name:'Lưu cấu hình báo cáo',exact:true}).click();expect((await saved).status()).toBe(200);await expect(page.getByRole('button',{name:'Sửa cấu hình báo cáo',exact:true})).toBeVisible();await select(page,'Người nhận xem trước',sale.displayName);await expect(page.getByTitle('Nội dung xem trước báo cáo')).toBeVisible();await expect(page.frameLocator('iframe[title="Nội dung xem trước báo cáo"]').getByRole('heading',{name:'INTECH · Báo cáo kinh doanh',exact:true})).toBeVisible();const selectedMonth=await page.getByRole('combobox',{name:/^Tháng báo cáo/}).innerText();
  const nextMonth=selectedMonth.trim()==='Tháng 1'?2:1;
  const updatedPreview=page.waitForResponse(r=>r.url().endsWith('/preview')&&r.request().method()==='POST'&&r.request().postDataJSON().month===nextMonth);
  await select(page,'Tháng báo cáo','Tháng '+nextMonth);
  expect((await updatedPreview).ok()).toBe(true);
  await expect(page.getByTitle('Nội dung xem trước báo cáo')).toBeVisible();
  await shot(page,'desktop-report-preview');
  const configuration=(await api<ReportConfig[]>(page,'/api/sales/reporting/configurations')).data.find(c=>c.definition.name==='P05 synthetic automation report')!;expect((await api<SalesPage<ReportRun>>(page,'/api/sales/reporting/runs?configurationId='+configuration.id)).data.total).toBe(0);
  await outcome('Rejected');await page.getByRole('button',{name:'Tạo lượt gửi báo cáo kiểm thử',exact:true}).click();await page.getByRole('button',{name:'Xác nhận tạo lượt gửi',exact:true}).click();await expect.poll(async()=>{const r=await api<SalesPage<ReportRun>>(page,'/api/sales/reporting/runs?configurationId='+configuration.id);return r.data.items[0]?.state;},{timeout:45000}).toBe('CompletedWithFailures');
  const run=(await api<SalesPage<ReportRun>>(page,'/api/sales/reporting/runs?configurationId='+configuration.id)).data.items[0];await page.getByRole('row').filter({hasText:'Hoàn tất, có lượt lỗi'}).getByRole('button',{name:'Xem người nhận',exact:true}).click();await expect(page.getByRole('table',{name:'Trạng thái gửi báo cáo'})).toContainText('Lỗi cuối');await shot(page,'desktop-report-failed');
  await outcome('Accepted');await page.getByRole('button',{name:'Thử gửi lại',exact:true}).click();await page.getByRole('button',{name:'Xác nhận thử lại',exact:true}).click();await expect(page.getByRole('table',{name:'Trạng thái gửi báo cáo'})).toContainText('Vận chuyển đã chấp nhận',{timeout:45000});const delivery=(await api<ReportDelivery[]>(page,'/api/sales/reporting/runs/'+run.id+'/deliveries')).data[0];expect(delivery.attemptCount).toBe(2);await page.getByRole('button',{name:'Xem lần vận chuyển',exact:true}).click();await expect(page.getByRole('heading',{name:'Các lần vận chuyển',exact:true})).toBeVisible();await shot(page,'desktop-report-history');
  await page.goto('/sales/alerts');await page.getByRole('link',{name:'Cài đặt ngưỡng',exact:true}).click();await field(page,'Sắp đến hạn trước (ngày)').fill('4');await page.getByRole('button',{name:'Lưu ngưỡng cảnh báo',exact:true}).click();await expect(page.getByText('Đã lưu ngưỡng cảnh báo.')).toBeVisible();await page.getByRole('button',{name:'Đối soát cảnh báo',exact:true}).click();await expect(page.getByText('Đã đối soát theo ngưỡng đã lưu.')).toBeVisible();await shot(page,'desktop-alert-engine');
});

test('P05-04 viewer report and alert mutations are denied and drafts never appear across users',async({page})=>{
  await login(page,'viewer-isv-demo');await page.goto('/sales/reports');await expect(page.getByRole('button',{name:'Tạo cấu hình báo cáo',exact:true})).toHaveCount(0);expect((await api(page,'/api/sales/reporting/configurations')).status).toBe(403);await page.goto('/sales/alerts');await expect(page.getByRole('link',{name:'Cài đặt ngưỡng',exact:true})).toHaveCount(0);await page.goto('/sales/settings/alerts');await expect(page.getByRole('alert')).toContainText('quyền');await page.goto('/sales/drafts');await expect(page).toHaveURL(/\/sales\/opportunities$/);await shot(page,'desktop-automation-denied');
});

test('P05-05 a new browser process recovers the server draft and logout clears identity-scoped data',async({page})=>{
  await login(page,'sale-isv-01');await page.goto('/sales/opportunities/new');await field(page,'Tên cơ hội / dự án').fill('P05 browser restart recovery');await expect(page.getByRole('status')).toContainText('Đã tự lưu');const url=page.url();const id=new URL(url).searchParams.get('draft');await page.close();
  const fresh=await chromium.launch();try{const context=await fresh.newContext({baseURL:'http://127.0.0.1:5185'});const recovered=await context.newPage();await login(recovered,'sale-isv-01');await recovered.goto('/sales/opportunities/new');await expect(field(recovered,'Tên cơ hội / dự án')).toHaveValue('P05 browser restart recovery');await recovered.goto('/sales/drafts');await recovered.getByRole('banner').locator('button[aria-haspopup="menu"]').last().click();await recovered.getByRole('menuitem',{name:'Đăng xuất',exact:true}).click();await expect(recovered.getByRole('heading',{name:'Đăng nhập',exact:true})).toBeVisible();await login(recovered,'sale-isv-02');await recovered.goto('/sales/opportunities/new');await expect(field(recovered,'Tên cơ hội / dự án')).toHaveValue('');expect((await api(recovered,'/api/sales/drafts/'+id)).status).toBe(404);await context.close();}finally{await fresh.close();}
});
