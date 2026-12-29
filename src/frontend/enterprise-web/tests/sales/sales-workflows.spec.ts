import { editAndArchiveQuote, completePendingCare } from './rounds';
import { test, expect, type Response } from '@playwright/test';
import fs from 'node:fs';
import path from 'node:path';
import { money, moneyCents } from '../../src/sales/money';
import type { Customer, Opportunity, OpportunityDetail, Page as SalesPage, Dashboard, Lookups } from '../../src/sales/contracts';
import type { TargetRow } from '../../src/sales/reporting/TargetMatrix';
import { login, select, api, shot, saveRecords, records, field, transition, restartApi, ownedManifest } from './helpers';

test('01 authenticated dashboard reconciles the persisted synthetic fixture and legacy golden', async ({ page }) => {
  await login(page,'director-demo'); await page.goto('/sales?year=2026&month=12'); await expect(page.getByRole('heading',{name:'Tổng quan kinh doanh',exact:true})).toBeVisible();
  const dashboard=await api<Dashboard>(page,'/api/sales/dashboard?year=2026&month=12'); expect(dashboard.status).toBe(200); expect(dashboard.data.customerCount).toBe(24); expect(dashboard.data.explicitWonYear).toBe('5695000000.00');
  const lookup=(await api<Lookups>(page,'/api/sales/lookups')).data; const all=(await api<SalesPage<Opportunity>>(page,'/api/sales/opportunities?size=100')).data; expect(all.total).toBe(45);
  const co2=lookup.companies.find(c=>c.code==='INSTI')!.id; const cross=all.items.find(d=>d.companyId===co2)!; saveRecords({crossOpportunity:cross.id,crossCustomer:cross.customerId});
  await page.getByRole('button',{name:/^Chỉ tiêu và kết quả từng nhân viên/}).click();
  const golden=JSON.parse(fs.readFileSync(path.resolve('../../../tests/fixtures/sales-kpi.golden.json'),'utf8')) as {periods:{asOf:string;team:{name:string;mAct:number;yAct:number;mTg:number;yTg:number}[]}[]};
  for(const row of golden.periods.find(p=>p.asOf==='2026-12-16')!.team){const tableRow=page.getByRole('table',{name:'Doanh số nhân viên'}).getByRole('row').filter({hasText:row.name}); await expect(tableRow).toContainText(money(String(row.mAct))); await expect(tableRow).toContainText(money(String(row.yAct))); await expect(tableRow).toContainText(money(String(row.yTg)));}
  await page.keyboard.press('Escape'); await expect(page.getByRole('dialog')).toHaveCount(0); await shot(page,'desktop-dashboard');
  await page.getByRole('group', { name: 'Công ty kinh doanh' }).getByRole('button', { name: 'INSTI', exact: true }).click();
  await expect(page.getByText('Năm 2026 · 6 khách hàng trong phạm vi', { exact: true })).toBeVisible();
  expect(new URL(page.url()).searchParams.get('companyId')).toBe(co2);
  await page.goto('/sales/trends?year=2026&month=12'); await expect(page.getByRole('heading',{name:'Xu hướng khách hàng',exact:true})).toBeVisible(); await shot(page,'desktop-trends');
});

test('Phase 10.3 keeps company scope across the register, activity, revenue, trends and timeline', async ({ page }) => {
  await login(page, 'director-demo');
  await page.goto('/sales/opportunities');
  const company = page.getByRole('group', { name: 'Công ty kinh doanh' });
  await company.getByRole('button', { name: 'INSTI', exact: true }).click();
  const companyId = new URL(page.url()).searchParams.get('companyId');
  expect(companyId).toBeTruthy();
  const summary = await api<SalesPage<Opportunity> & { stages: { key:string; count:number }[] }>(page, '/api/sales/opportunities?includeSummary=true&companyId='+companyId);
  expect(summary.status).toBe(200);
  expect(summary.data.stages.reduce((sum, row) => sum + row.count, 0)).toBe(summary.data.total);
  expect(summary.data.items.every(row => row.companyId === companyId)).toBe(true);
  const menu = page.getByRole('navigation', { name:'Điều hướng chính' });
  // Wait for the location-dependent sidebar to render the committed scope.
  const activityLink = menu.getByRole('link', { name:'Tình trạng sale', exact:true });
  await expect(company.getByRole('button', { name:'INSTI', exact:true })).toHaveAttribute('aria-pressed', 'true');
  await expect(activityLink).toHaveAttribute('href', '/sales/salespeople?companyId='+companyId);
  await activityLink.click();
  await expect(page.getByRole('table', { name:'Tình trạng làm việc của sale' })).toBeVisible();
  expect(new URL(page.url()).searchParams.get('companyId')).toBe(companyId);
  await menu.getByRole('link', { name:'Doanh số từng sale', exact:true }).click();
  const revenue = page.getByRole('table', { name:'Doanh số từng sale' });
  await expect(revenue).toContainText('Tổng cộng');
  await revenue.getByRole('button').first().click();
  const detail = page.getByRole('table', { name:'Chi tiết doanh số' });
  await expect(detail).toBeVisible();
  await expect(detail.getByRole('link').first()).toBeVisible();
  const current = new URL(page.url());
  const detailOwner = current.searchParams.get('detailSale');
  expect(detailOwner).toBeTruthy();
  expect(current.searchParams.get('companyId')).toBe(companyId);
  const wonDetails = await api<SalesPage<Opportunity>>(page, '/api/sales/sales-revenue/details?period=year&result=won&companyId='+companyId+'&ownerId='+detailOwner);
  expect(wonDetails.status).toBe(200);
  expect(wonDetails.data.items.length).toBeGreaterThan(0);
  expect(wonDetails.data.items.every(row => row.stage === 'trung')).toBe(true);
  await menu.getByRole('link', { name:'Xu hướng khách hàng', exact:true }).click();
  await expect(page.getByRole('region', { name:'Biểu đồ khách hàng mới theo tháng' })).toBeVisible();
  await menu.getByRole('link', { name:'Lịch sử khách hàng', exact:true }).click();
  await expect(page.getByRole('heading', { name:'Timeline chăm sóc', exact:true })).toBeVisible();
  await expect(page.getByRole('button', { name:/^Thông tin KH \([1-9]/ })).toBeVisible();
  await page.getByRole('button', { name:/^Thông tin KH \(/ }).click();
  await expect(page.getByText('Thông tin KH', { exact:true }).first()).toBeVisible();
  expect(new URL(page.url()).searchParams.get('companyId')).toBe(companyId);
});

test('02 customer and complete opportunity workflow persists through refresh and API restart', async ({ page }) => {
  test.setTimeout(180000); await login(page,'sale-isv-01'); const name='UI Synthetic Customer 01';
  const creator = (await api<Lookups>(page, '/api/sales/lookups')).data.currentUser.displayName;
  async function customerForm(){await field(page,'Tên khách hàng').fill(name);await field(page,'Mã số thuế').fill('0000999001');await field(page,'Điện thoại').fill('0000000000');await select(page,'Lĩnh vực','Dược phẩm');await select(page,'Khu vực','Hà Nội');await select(page,'Nguồn khách hàng','Website');await page.getByLabel('Chi tiết nguồn / website').fill('example.invalid');await field(page,'Địa chỉ').fill('Synthetic address');await field(page,'Đầu mối liên hệ').fill('UI Synthetic Contact');await field(page,'Chức vụ').fill('Engineer');await field(page,'Điện thoại liên hệ').fill('0000000000');await field(page,'Email').fill('ui@example.invalid');}
  await page.goto('/sales/customers/new');
  await expect(page.getByRole('combobox', { name: /^Người phụ trách/ })).toContainText(creator);
  await field(page,'Tên khách hàng').fill(name);
  await page.getByRole('dialog').getByRole('button',{name:'Đóng',exact:true}).click();
  await expect(page).toHaveURL(/\/sales\/customers$/);
  await expect(page.getByRole('table',{name:'Danh sách khách hàng'})).not.toContainText(name);
  await page.getByRole('link',{name:'Thêm khách hàng',exact:true}).click();
  await expect(field(page,'Tên khách hàng')).toHaveValue(name);
  await expect(page).toHaveURL(/draft=[\da-f-]+/);
  await page.reload();
  await expect(field(page,'Tên khách hàng')).toHaveValue(name);
  await customerForm();
  const customerPromotion = (r: Response) =>
    /\/api\/sales\/customer-drafts\/[\da-f-]+\/promote$/.test(r.url()) && r.request().method() === 'POST';
  const created = page.waitForResponse(customerPromotion);
  await page.getByRole('button',{name:'Tạo khách hàng',exact:true}).click();
  const customerResponse = await created;
  expect(customerResponse.status()).toBe(200);
  const c = await customerResponse.json() as { id: string };
  await expect(page.getByRole('dialog')).toHaveCount(0);
  saveRecords({customer:c.id});
  await page.goto('/sales/customers/'+c.id);await page.getByRole('button',{name:'Sửa khách hàng',exact:true}).click();await field(page,'Điện thoại').fill('0000000001');await page.getByRole('button',{name:'Lưu khách hàng',exact:true}).click();await expect(page.getByRole('button',{name:'Sửa khách hàng',exact:true})).toBeVisible();await page.reload();await expect(page.getByRole('dialog').getByText('0000000001',{exact:true})).toBeVisible();await shot(page,'desktop-customer-detail');
  await page.goto('/sales/customers/new');await customerForm();const duplicate=page.waitForResponse(customerPromotion);await page.getByRole('button',{name:'Tạo khách hàng',exact:true}).click();expect((await duplicate).status()).toBe(409);await expect(page.getByRole('alert').first()).toContainText('trùng');await expect(field(page,'Tên khách hàng')).toHaveValue(name);
  await page.goto('/sales/opportunities/new');await expect(page.getByRole('combobox',{name:/^Người phụ trách/})).toContainText(creator);await page.getByLabel('Tìm khách hàng để chọn').fill(name);await select(page,'Khách hàng',name);await expect(field(page,'Đầu mối liên hệ')).toHaveValue('UI Synthetic Contact');await page.getByLabel('Tên cơ hội / dự án').fill('UI Synthetic Opportunity 01');await page.getByLabel('Giá trị dự kiến').fill('9007199254740993.01');await page.getByLabel('Ngày chốt dự kiến').fill('2026-12-30');await select(page,'Dịch vụ','Phòng sạch');await select(page,'Đội kinh doanh','IFS');await field(page,'Việc tiếp theo').fill('UI first follow-up');await field(page,'Hạn việc tiếp theo').fill('2026-12-20');const newOpportunity=page.waitForResponse(r=>/\/api\/sales\/drafts\/[\da-f-]+\/promote$/.test(r.url())&&r.request().method()==='POST');await page.getByRole('button',{name:'Tạo cơ hội',exact:true}).click();const createdD=await newOpportunity;expect(createdD.status()).toBe(200);const raw=await createdD.text();expect(raw).toContain('9007199254740993.01');const id=(JSON.parse(raw)as Opportunity).id;saveRecords({opportunity:id});
  await page.goto('/sales/opportunities/'+id);await expect(page.getByRole('button',{name:'Chuyển sang: Khảo sát',exact:true})).toBeDisabled();const illegal=await api(page,'/api/sales/opportunities/'+id+'/transitions','POST',{stage:'trung',reason:''},1);expect(illegal.status).toBe(409);
  await page.getByRole('tab',{name:'Tiếp nhận',exact:true}).click();await expect(page.getByRole('definition').filter({hasText:money('9007199254740993.01')})).toBeVisible();await page.getByRole('button',{name:'Cập nhật đánh giá tiếp nhận',exact:true}).click();await page.getByRole('button',{name:'Lưu thay đổi',exact:true}).click();await expect(page.getByRole('button',{name:'Cập nhật đánh giá tiếp nhận',exact:true})).toBeVisible();await transition(page,'Chuyển sang: Khảo sát');
  await page.getByRole('tab',{name:'Khảo sát',exact:true}).click();await page.getByRole('button',{name:'Cập nhật khảo sát',exact:true}).click();await page.getByLabel('Ngày khảo sát').fill('2026-12-16');await page.getByLabel('Người quyết định').fill('UI Synthetic Buyer');await page.getByRole('button',{name:'Lưu thay đổi',exact:true}).click();await expect(page.getByRole('button',{name:'Chuyển sang: Báo giá',exact:true})).toBeEnabled();await transition(page,'Chuyển sang: Báo giá');
  await page.getByRole('tab',{name:'Báo giá',exact:true}).click();
  await page.getByRole('button',{name:'Thêm lần báo giá',exact:true}).click();
  await field(page,'Số báo giá').fill('UI-Q1');
  await page.getByRole('button',{name:'Đóng biểu mẫu báo giá',exact:true}).click();
  await expect(page.getByRole('heading',{name:'Lần báo giá mới',exact:true})).not.toBeVisible();
  await page.reload();
  for(const [number,amount,date]of [['UI-Q1','100000000.01','2026-12-16'],['UI-Q2','90000000.02','2026-12-15']]){
    await page.getByRole('button',{name:'Thêm lần báo giá',exact:true}).click();
    await expect(field(page,'Số báo giá')).toHaveValue(number === 'UI-Q1' ? 'UI-Q1' : '');
    await field(page,'Số báo giá').fill(number);await field(page,'Giá trị báo giá').fill(amount);await field(page,'Ngày báo giá').fill(date);
    await page.getByRole('button',{name:'Lưu báo giá',exact:true}).click();await expect(page.getByRole('heading',{name:'Lần báo giá mới',exact:true})).not.toBeVisible();
  }
  await expect(page.getByText(/Kho tệp chưa sẵn sàng/).first()).toBeVisible();await expect(page.getByRole('button',{name:'Tải tệp lên',exact:true})).toHaveCount(0);const quotes=(await api<OpportunityDetail>(page,'/api/sales/opportunities/'+id)).data;expect(quotes.quotes.length).toBe(2);expect(quotes.opportunity.quoteValue).toBe('90000000.02');await shot(page,'desktop-quotes');await editAndArchiveQuote(page,id);
  await page.getByRole('tab',{name:'Tổng quan',exact:true}).click();await transition(page,'Chuyển sang: Chăm sóc');await page.getByRole('tab',{name:'Chăm sóc',exact:true}).click();await page.getByRole('button',{name:'Thêm chăm sóc',exact:true}).click();await field(page,'Ngày chăm sóc').fill('2026-12-16');await page.getByLabel('Nội dung / kết quả chăm sóc').fill('UI synthetic care result');
  await page.getByRole('tab',{name:'Tổng quan',exact:true}).click();
  await expect(page.getByRole('heading',{name:'Hoạt động chăm sóc mới',exact:true})).not.toBeVisible();
  await page.getByRole('tab',{name:'Chăm sóc',exact:true}).click();
  await page.getByRole('button',{name:'Thêm chăm sóc',exact:true}).click();
  await expect(page.getByLabel('Nội dung / kết quả chăm sóc')).toHaveValue('UI synthetic care result');
  await field(page,'Việc tiếp theo').fill('UI persisted follow-up');await field(page,'Hạn việc tiếp theo').fill('2026-12-20');await select(page,'Trạng thái hoạt động','Đã hoàn thành');await page.getByRole('button',{name:'Lưu chăm sóc',exact:true}).click();await expect(page.getByRole('heading',{name:'Hoạt động chăm sóc mới',exact:true})).not.toBeVisible();expect((await api<OpportunityDetail>(page,'/api/sales/opportunities/'+id)).data.opportunity.nextAction).toBe('UI persisted follow-up');await shot(page,'desktop-care');await completePendingCare(page,id);
  await page.getByRole('tab',{name:'Tổng quan',exact:true}).click();await transition(page,'Chuyển sang: Thương thảo');await page.getByRole('tab',{name:'Thương thảo',exact:true}).click();await page.getByRole('button',{name:'Cập nhật thương thảo',exact:true}).click();await field(page,'Giá khách yêu cầu').fill('80000000.03');await field(page,'Giá chào / thỏa thuận').fill('85000000.04');await page.getByLabel('Thanh toán đề xuất').fill('Synthetic terms');await page.getByLabel('Bảo hành đề xuất').fill('Synthetic warranty');await page.getByRole('button',{name:'Lưu thay đổi',exact:true}).click();await expect(page.getByRole('button',{name:'Cập nhật thương thảo',exact:true})).toBeVisible();
  await page.getByRole('tab',{name:'Kết quả',exact:true}).click();await page.getByRole('button',{name:'Cập nhật kết quả kinh doanh',exact:true}).click();await field(page,'Số hợp đồng').fill('UI-SYN-001');await field(page,'Giá trị hợp đồng').fill('83000000.05');await field(page,'Ngày trúng').fill('2026-12-16');await page.getByRole('button',{name:'Lưu thay đổi',exact:true}).click();await expect(page.getByRole('button',{name:'Chuyển sang: Trúng',exact:true})).toBeEnabled();await transition(page,'Chuyển sang: Trúng');await shot(page,'desktop-results');
  await page.getByRole('tab',{name:'Lịch sử',exact:true}).click();await expect(page.getByRole('list',{name:'Các hoạt động'})).toBeVisible();await shot(page,'desktop-opportunity-history');await page.reload();expect((await api<OpportunityDetail>(page,'/api/sales/opportunities/'+id)).data.opportunity.stage).toBe('trung');await restartApi(page);await page.reload();await expect(page.getByRole('heading',{name:'UI Synthetic Opportunity 01',exact:true})).toBeVisible();expect((await api<OpportunityDetail>(page,'/api/sales/opportunities/'+id)).data.opportunity.stage).toBe('trung');
});

test('03 manager records a lost result, corrects it and reopens with a recorded reason', async ({page})=>{
  await login(page,'manager-isv-demo');const list=(await api<SalesPage<Opportunity>>(page,'/api/sales/opportunities?stage=thuong_thao&size=100')).data;expect(list.items.length).toBeGreaterThan(0);const id=list.items[0].id;
  await page.goto('/sales/opportunities/'+id+'?tab=results');await page.getByRole('button',{name:'Cập nhật kết quả kinh doanh',exact:true}).click();await select(page,'Lý do mất','Giá cao');await page.getByLabel('Đối thủ / thông tin mất').fill('Synthetic competitor');await page.getByRole('button',{name:'Lưu thay đổi',exact:true}).click();await transition(page,'Chuyển sang: Mất');
  expect((await api<OpportunityDetail>(page,'/api/sales/opportunities/'+id)).data.opportunity.stage).toBe('mat');await page.getByRole('button',{name:'Cập nhật kết quả kinh doanh',exact:true}).click();await page.getByLabel('Đối thủ / thông tin mất').fill('Synthetic corrected competitor');await field(page,'Lý do đính chính').fill('Synthetic reviewed correction');await page.getByRole('button',{name:'Lưu thay đổi',exact:true}).click();await expect(page.getByText('Synthetic corrected competitor',{exact:true})).toBeVisible();
  await transition(page,'Mở lại: Chờ xác nhận','Synthetic approved reopening');expect((await api<OpportunityDetail>(page,'/api/sales/opportunities/'+id)).data.opportunity.stage).toBe('ket_thuc');await page.getByRole('tab',{name:'Lịch sử',exact:true}).click();await expect(page.getByText('Synthetic approved reopening',{exact:false})).toBeVisible();await shot(page,'desktop-manager-history');
});

test('04 scope and direct URLs deny viewer writes, other-owner edits and cross-company reads', async ({page,browser})=>{
  const ids=records();await login(page,'viewer-isv-demo');await page.goto('/sales/customers/'+ids.customer);await expect(page.getByRole('button',{name:'Sửa khách hàng',exact:true})).toHaveCount(0);expect((await api(page,'/api/sales/customers/'+ids.customer+'/archive','POST',{archived:true,reason:'Synthetic denied viewer write'},(await api<Customer>(page,'/api/sales/customers/'+ids.customer)).data.version)).status).toBe(403);await page.goto('/sales/customers/new');await expect(page.getByRole('alert')).toContainText('chỉ có quyền xem');
  await page.goto('/sales/opportunities/'+ids.crossOpportunity);await expect(page.getByRole('alert').first()).toContainText('Không tìm thấy');expect((await api(page,'/api/sales/customers/'+ids.crossCustomer)).status).toBe(404);
  const context=await browser.newContext();const sale=await context.newPage();await login(sale,'sale-isv-02');await sale.goto('/sales/opportunities/'+ids.opportunity);await expect(sale.getByRole('heading',{name:'UI Synthetic Opportunity 01',exact:true})).toBeVisible();await expect(sale.getByRole('button',{name:'Sửa cơ hội',exact:true})).toHaveCount(0);const caps=await api<{canEdit:boolean}>(sale,'/api/sales/capabilities?opportunityId='+ids.opportunity);expect(caps.data.canEdit).toBe(false);expect((await api(sale,'/api/sales/opportunities/'+ids.crossOpportunity)).status).toBe(404);await context.close();
  const managerContext=await browser.newContext();const manager=await managerContext.newPage();await login(manager,'manager-isv-demo');const scoped=(await api<SalesPage<Opportunity>>(manager,'/api/sales/opportunities?size=100')).data;const lookup=(await api<Lookups>(manager,'/api/sales/lookups')).data;expect(scoped.items.every(d=>lookup.companies.some(c=>c.id===d.companyId))).toBe(true);expect((await api(manager,'/api/sales/opportunities/'+ids.crossOpportunity)).status).toBe(404);await managerContext.close();await shot(page,'desktop-access-denied');
});

test('05 concurrent customer edits reject stale If-Match and preserve the losing form',async({page})=>{
  await login(page,'sale-isv-01');const id=records().customer;const second=await page.context().newPage();for(const p of[page,second]){await p.goto('/sales/customers/'+id);await p.getByRole('button',{name:'Sửa khách hàng',exact:true}).click();}
  await field(page,'Điện thoại').fill('0000000002');await field(second,'Điện thoại').fill('0000000003');await page.getByRole('button',{name:'Lưu khách hàng',exact:true}).click();await expect(page.getByRole('button',{name:'Sửa khách hàng',exact:true})).toBeVisible();const stale=second.waitForResponse(r=>r.url().endsWith('/api/sales/customers/'+id)&&r.request().method()==='PUT');await second.getByRole('button',{name:'Lưu khách hàng',exact:true}).click();expect((await stale).status()).toBe(412);await expect(second.getByRole('alert').first()).toContainText('Nội dung bạn nhập vẫn được giữ');await expect(field(second,'Điện thoại')).toHaveValue('0000000003');expect((await api<Customer>(page,'/api/sales/customers/'+id)).data.phone).toBe('0000000002');await shot(second,'desktop-concurrency-conflict');await second.close();
});

test('06 target matrix saves exact monthly targets in one batch and rejects stale or unauthorized writes', async ({ page, browser }) => {
  await login(page, 'manager-isv-demo');
  const endpoint = '/api/sales/targets/matrix?year=2026';
  const initial = await api<SalesPage<TargetRow>>(page, endpoint);
  expect(initial.status).toBe(200);
  const [first, second] = initial.data.items.filter(row => row.canEdit).sort((left, right) =>
    left.companyId.localeCompare(right.companyId) ||
    (left.businessUnitId ?? '').localeCompare(right.businessUnitId ?? '') ||
    left.ownerId.localeCompare(right.ownerId));
  expect(second).toBeDefined();
  expect(first.actualMonths).toHaveLength(12);
  expect(initial.data.items.some(row => row.actualMonths.some(value => moneyCents(value) > 0n))).toBe(true);
  await page.goto('/sales/targets?year=2026');
  const matrix = page.getByRole('table', { name: 'Chỉ tiêu doanh số từng sale' });
  await page.getByRole('button', { name: 'Sửa chỉ tiêu năm', exact: true }).click();
  const firstRow = matrix.getByRole('row').filter({ hasText: first.name });
  const secondRow = matrix.getByRole('row').filter({ hasText: second.name });
  for (let month = 1; month <= 12; month++) {
    await firstRow.getByRole('textbox', { name: new RegExp('^Tháng ' + month + ' ') }).fill('100,00000001');
  }
  const annual = secondRow.getByRole('textbox', { name: /^Cả năm / });
  await annual.fill('1200');
  await annual.press('Tab');
  await expect(secondRow.getByRole('textbox', { name: /^Tháng 12 / })).toHaveValue('100');
  const saved = page.waitForResponse(response => response.url().endsWith('/api/sales/targets/batch') && response.request().method() === 'PUT');
  await page.getByRole('button', { name: 'Lưu chỉ tiêu 2026', exact: true }).click();
  expect((await saved).status()).toBe(204);
  await expect(page.getByText('Đã lưu chỉ tiêu của 2 dòng.', { exact: true })).toBeVisible();
  const stored = (await api<SalesPage<TargetRow>>(page, endpoint)).data.items;
  const persistedFirst = stored.find(row => row.ownerId === first.ownerId && row.businessUnitId === first.businessUnitId)!;
  const persistedSecond = stored.find(row => row.ownerId === second.ownerId && row.businessUnitId === second.businessUnitId)!;
  expect(persistedFirst.months).toEqual(Array(12).fill('100000000.01'));
  expect(persistedSecond.months).toEqual(Array(12).fill('100000000.00'));
  const update = (row: TargetRow) => ({
    target: { ownerId: row.ownerId, companyId: row.companyId, businessUnitId: row.businessUnitId, year: 2026, months: Array(12).fill('1.00') },
    versions: row.versions,
  });
  expect((await api(page, '/api/sales/targets/batch', 'PUT', [update(persistedFirst), update(second)])).status).toBe(412);
  const afterConflict = (await api<SalesPage<TargetRow>>(page, endpoint)).data.items;
  expect(afterConflict).toEqual(stored);
  await shot(page, 'desktop-targets');
  const context = await browser.newContext();
  const sale = await context.newPage();
  await login(sale, 'sale-isv-01');
  await sale.goto('/sales/targets?year=2026');
  await expect(sale.getByRole('table', { name: 'Chỉ tiêu doanh số từng sale' })).toBeVisible();
  await expect(sale.getByRole('button', { name: 'Sửa chỉ tiêu năm' })).toHaveCount(0);
  expect((await api(sale, '/api/sales/targets/batch', 'PUT', [update(persistedFirst)])).status).toBe(403);
  await context.close();
});

test('customer register shows scoped open values and searches by contact phone', async ({ page }) => {
  await login(page, 'director-demo');
  await page.goto('/sales/customers');
  type RegisterRow = { id: string; name: string; companyId: string; summary: { contactPhone: string; openValue: string; overdue: boolean } };
  const register = await api<SalesPage<RegisterRow>>(page, '/api/sales/customers?includeSummary=true&sort=value&size=15');
  expect(register.status).toBe(200);
  const items = register.data.items;
  expect(items.length).toBeGreaterThan(3);
  expect(items.every((row, index) => !index || moneyCents(row.summary.openValue) <= moneyCents(items[index - 1].summary.openValue))).toBe(true);
  const table = page.getByRole('table', { name: 'Danh sách khách hàng' });
  await expect(table.getByRole('columnheader', { name: 'Đã trúng' })).toBeVisible();
  await expect(table.getByRole('row').nth(1)).toContainText(items[0].name);
  expect(items.some(row => row.summary.overdue)).toBe(true);
  await shot(page, 'desktop-customer-register');
  const selected = items.find(row => row.summary.contactPhone)!;
  const companies = (await api<Lookups>(page, '/api/sales/lookups')).data.companies;
  const company = companies.find(item => item.id === selected.companyId)!;
  const companyButton = page.getByRole('group', { name: 'Công ty kinh doanh' }).getByRole('button', { name: company.code, exact: true });
  await companyButton.click();
  const phone = page.getByRole('searchbox', { name: 'Tìm khách hàng' });
  await phone.fill(selected.summary.contactPhone);

  await expect(table.getByRole('row')).toHaveCount(2);
  await expect(table.getByRole('row').nth(1)).toContainText(selected.name);
  await expect(companyButton).toHaveAttribute('aria-pressed', 'true');
  expect(new URL(page.url()).searchParams.get('companyId')).toBe(company.id);
});

test('customer history keeps every name, summary and date inside its own row', async ({ page }) => {
  await login(page, 'director-demo');
  for (const viewport of [{ width: 1440, height: 960 }, { width: 393, height: 852 }]) {
    await page.setViewportSize(viewport);
    await page.goto('/sales/history');
    const list = page.getByRole('list', { name: 'Danh sách khách hàng có lịch sử' });
    await expect(list.getByRole('listitem')).toHaveCount(15);
    await page.evaluate(() => document.fonts.ready);
    const geometry = await list.evaluate(element => {
      const rows = [...element.querySelectorAll('li button')];
      return {
        scrolls: element.scrollHeight > element.clientHeight,
        fitsPage: document.documentElement.scrollWidth <= window.innerWidth,
        separate: rows.every((button, index) => {
          const bounds = button.getBoundingClientRect();
          const children = [...button.children].map(child => child.getBoundingClientRect());
          const next = rows[index + 1]?.getBoundingClientRect();
          return children.length >= 2 && children.every((child, i) =>
            child.top >= bounds.top && child.bottom <= bounds.bottom && (!i || child.top >= children[i - 1].bottom)) &&
            (!next || next.top >= bounds.bottom);
        }),
      };
    });
    expect(geometry).toEqual({ scrolls: true, fitsPage: true, separate: true });
    const second = list.getByRole('button').nth(1);
    await second.click();
    await expect(second).toHaveAttribute('aria-pressed', 'true');
    await expect(page.getByRole('heading', { name: 'Timeline chăm sóc' })).toBeVisible();
    await shot(page, viewport.width === 393 ? 'mobile-customer-history' : 'desktop-customer-history');
  }
});

test('07 admin exports scoped history and previews synthetic customer import without overwrite',async({page})=>{
  await login(page,'admin-demo');await page.goto('/sales/transfer');const downloaded=page.waitForEvent('download');await page.getByRole('button',{name:'Xuất nhóm dữ liệu JSON',exact:true}).click();const download=await downloaded;const output=path.join(ownedManifest().directory,'snapshot.json');await download.saveAs(output);const data=JSON.parse(fs.readFileSync(output,'utf8')) as {schemaVersion:number;opportunities:unknown[];intakes:unknown[];history:unknown[]};expect(data.schemaVersion).toBe(2);expect(data.opportunities.length).toBeGreaterThan(0);expect(data.intakes.length).toBeGreaterThan(0);expect(data.history.length).toBeGreaterThan(0);expect(fs.readFileSync(output,'utf8')).not.toMatch(/passwordHash|objectKey/i);
  const c=(await api<Customer>(page,'/api/sales/customers/'+records().customer)).data;const keys=['companyId','businessUnitId','ownerId','name','taxCode','phone','address','industry','region','source','sourceDetail','contactName','contactPosition','contactPhone','email','note'] as const;const row=Object.fromEntries(keys.map(k=>[k,c[k]]));row.name='UI imported synthetic customer';row.taxCode='0000999002';const fixture=JSON.stringify({synthetic:true,schemaVersion:1,customers:[row]});await page.getByLabel('Tệp khách hàng mẫu').setInputFiles({name:'synthetic.json',mimeType:'application/json',buffer:Buffer.from(fixture)});await page.getByRole('button',{name:'Kiểm tra trước khi nhập',exact:true}).click();await expect(page.getByText('1 khách hàng đã qua kiểm tra sơ bộ.',{exact:true})).toBeVisible();await expect(page.getByRole('button',{name:'Nhập khách hàng đã kiểm tra',exact:true})).toBeDisabled();await page.getByLabel('Tôi xác nhận đây là dữ liệu giả lập và đồng ý thêm các khách hàng đã kiểm tra').check();await page.getByRole('button',{name:'Nhập khách hàng đã kiểm tra',exact:true}).click();await expect(page.getByRole('alert').last()).toContainText('Đã nhập 1');expect((await api(page,'/api/sales/transfer/import','POST',JSON.parse(fixture))).status).toBe(409);await shot(page,'desktop-transfer');
});

test('08 summary consent persists and AI plus actual file runtime remain fail-closed',async({page})=>{
  await login(page,'sale-isv-01');await page.goto('/sales/assistant');await page.getByRole('button',{name:'Việc cần xử lý',exact:true}).click();await expect(page.getByText(/cơ hội của bạn cần xử lý/)).toBeVisible();await page.getByRole('button',{name:'Soạn bản gửi BGĐ',exact:true}).click();await select(page,'Công ty nhận bản tóm tắt','ISV');await field(page,'Bản tóm tắt đã duyệt').fill('UI synthetic reviewed care summary');await expect(page.getByRole('button',{name:'Gửi bản tóm tắt đã duyệt',exact:true})).toBeDisabled();await page.getByLabel('Tôi đã xem nội dung và đồng ý chia sẻ bản tóm tắt với cấp quản trị trong phạm vi').check();await page.getByRole('button',{name:'Gửi bản tóm tắt đã duyệt',exact:true}).click();await expect(page.getByRole('alert').last()).toContainText('đã được lưu');await page.reload();await expect(page.getByRole('cell',{name:'UI synthetic reviewed care summary',exact:true})).toBeVisible();expect((await api(page,'/api/sales/assistant/chat','POST',{messages:[{role:'user',content:'Synthetic'}],consent:true})).status).toBe(503);
  const d=(await api<OpportunityDetail>(page,'/api/sales/opportunities/'+records().opportunity)).data;const quote=d.quotes[0];const status=(await api<{available:boolean}>(page,'/api/sales/storage-status')).data;expect(status.available).toBe(false);const fileStatus=await page.evaluate(async({id,qid,version})=>{const token=await(await fetch('/api/auth/csrf')).json() as {token:string};return(await fetch(`/api/sales/opportunities/${id}/quotes/${qid}/files`,{method:'POST',headers:{'X-CSRF-TOKEN':token.token,'If-Match':`"${version}"`,'X-File-Name':'synthetic.pdf','Content-Type':'application/pdf'},body:'%PDF-synthetic'})).status;},{id:d.opportunity.id,qid:quote.id,version:d.opportunity.version});expect(fileStatus).toBe(503);await shot(page,'desktop-assistant');
});

