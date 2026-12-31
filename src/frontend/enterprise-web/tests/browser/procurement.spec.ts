import { expect, test, type Page } from '@playwright/test';
import { readFileSync } from 'node:fs';

interface Fixture {
  projectId: string; projectCode: string; outsideProjectId: string; author: string; controller: string; site: string; director: string;
  documentProposal: string; documentRevision: string;
  quoteProposals: Record<string, string>; quoteReader: string;
  signingRound: string; otherRound: string; rejectRound: string; inboxProjectCode: string; inboxReviewer: string;
  entryProjectId: string; entryWriter: string; entryNormWorkbook: string; entryProposalWorkbook: string;
  normProjectId: string; normWriter: string; normSigner: string; normListWorkbook: string;
  outside: string; organizationAdmin: string; password: string;
}
const fixture = JSON.parse(process.env.INTECH_PROC_TEST_STATE ?? '{}') as Fixture;
const scope = '?project=' + fixture.projectId;
const base = '/api/procurement';

async function login(page: Page, user: string) {
  await page.goto('/login');
  await page.getByLabel('Tên đăng nhập').fill(user);
  await page.getByLabel('Mật khẩu').fill(fixture.password);
  await page.getByRole('button', { name: 'Đăng nhập', exact: true }).click();
  await expect(page).toHaveURL(/\/$/);
}

async function pick(page: Page, label: string, name: string | RegExp) {
  const labelled = new RegExp('^' + label.replace(/[.*+?^${}()|[\]\\]/g, '\\$&') + '(?: |$)');
  await page.getByRole('combobox', { name: labelled }).click();
  await page.getByRole('option', { name }).first().click();
}

test('quotation workspace keeps ERP navigation and protects unsaved changes', async ({ page }, info) => {
  const desktop = info.project.name === 'desktop';
  if (desktop) await page.setViewportSize({ width: 1366, height: 768 });
  await login(page, fixture.author);
  await page.goto('/procurement/proposals/' + fixture.quoteProposals[info.project.name] + scope + '&view=control&tab=overview');
  const previous = page.getByRole('row', { name: /Vật tư bảng giá 1 QA-QUOTE-GRID/ });
  await previous.getByText('1 bảng so sánh', { exact: true }).click();
  await expect(previous.getByRole('link', { name: 'Bảng giá gốc · Đã duyệt' })).toBeVisible();
  await previous.getByRole('link', { name: 'Bảng giá gốc · Đã duyệt' }).click();
  await expect(page.getByRole('table', { name: 'So sánh nhà cung cấp' })).toBeVisible();
  await page.getByRole('tab', { name: 'Đề xuất vật tư' }).click();
  await page.getByRole('checkbox', { name: 'Chọn Vật tư bảng giá 1', exact: true }).check();
  await page.getByRole('checkbox', { name: 'Chọn Vật tư bảng giá 2', exact: true }).check();
  await expect(page.getByRole('checkbox', { name: 'Chọn Vật tư bảng giá 1', exact: true })).toBeChecked();
  await page.getByRole('button', { name: 'Tạo bảng so sánh NCC từ dòng đã chọn' }).click();
  const main = page.getByRole('main');
  const header = page.getByRole('banner');
  const sidebar = page.getByRole('navigation', { name: 'Điều hướng chính' });
  const grid = main.getByRole('region', { name: 'Nhập đơn giá và VAT' });
  const title = main.getByLabel('Tên bảng so sánh');
  const cancel = main.getByRole('button', { name: 'Hủy', exact: true });
  const discard = page.getByRole('dialog', { name: 'Bảng so sánh chưa lưu' });
  await expect(header.getByText('So sánh nhà cung cấp', { exact: true })).toBeVisible();
  await expect(main.getByText(/2 dòng · 3 phương án NCC/)).toBeVisible();
  await expect.poll(async () => (await grid.boundingBox())?.height ?? 0).toBeGreaterThan(120);
  await expect(grid.getByRole('columnheader', { name: 'Đơn giá', exact: true })).toHaveCount(3);
  await expect(grid.getByRole('columnheader', { name: 'VAT (%)', exact: true })).toHaveCount(3);
  await expect(grid.getByRole('columnheader', { name: 'Thành tiền', exact: true })).toHaveCount(3);
  await expect(main.getByRole('dialog', { name: 'Vật tư trong bảng' })).toHaveCount(0);
  await expect(grid.getByText('Còn 1', { exact: true })).toBeVisible();
  if (desktop) {
    await expect(sidebar.getByText('QUẢN LÝ MUA HÀNG', { exact: true })).toBeVisible();
    const width = (await main.boundingBox())!.width;
    await header.getByRole('button', { name: 'Thu gọn thanh điều hướng' }).click();
    await expect(sidebar).toBeVisible();
    await expect.poll(async () => (await main.boundingBox())!.width).toBeGreaterThan(width + 150);
    await expect(sidebar.getByRole('link', { name: 'Ký duyệt', exact: true })).toBeVisible();
    await header.getByRole('button', { name: 'Mở rộng thanh điều hướng' }).click();
    await expect(sidebar.getByText('QUẢN LÝ MUA HÀNG', { exact: true })).toBeVisible();
  }
  await main.getByRole('button', { name: 'Thêm nhà cung cấp' }).click();
  await main.getByRole('button', { name: 'Thêm nhà cung cấp' }).click();
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(await page.evaluate(() => innerWidth));
  const pinnedHeader = grid.getByRole('columnheader', { name: 'Mã và tên vật tư' });
  const pinnedBody = grid.getByRole('rowheader', { name: /Vật tư bảng giá 1 QA-QUOTE-GRID/ });
  const beforeHead = (await pinnedHeader.boundingBox())!;
  const beforeBody = (await pinnedBody.boundingBox())!;
  const fixedFooter = (await cancel.boundingBox())!;
  await grid.evaluate(element => { element.scrollLeft = 280; element.scrollTop = 180; });
  expect(await grid.evaluate(element => element.scrollLeft)).toBeGreaterThan(0);
  expect(await grid.evaluate(element => element.scrollTop)).toBeGreaterThan(0);
  await expect.poll(async () => (await pinnedHeader.boundingBox())!.y).toBeCloseTo(beforeHead.y, 0);
  expect((await pinnedBody.boundingBox())!.x).toBeCloseTo(beforeBody.x, 0);
  expect((await cancel.boundingBox())!.y).toBeCloseTo(fixedFooter.y, 0);
  if (desktop) {
    await page.setViewportSize({ width: 1920, height: 1080 });
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(1920);
    const heading = grid.getByRole('columnheader', { name: 'Đơn giá', exact: true }).first();
    const input = grid.getByRole('textbox', { name: 'Đơn giá · Vật tư bảng giá 1 · phương án 1', exact: true });
    await grid.evaluate(element => { element.scrollLeft = 0; element.scrollTop = 0; });
    const headerBounds = (await heading.boundingBox())!;
    const inputBounds = (await input.boundingBox())!;
    expect(inputBounds.x).toBeGreaterThanOrEqual(headerBounds.x);
    expect(inputBounds.x + inputBounds.width).toBeLessThanOrEqual(headerBounds.x + headerBounds.width + 1);
    await expect.poll(async () => (await input.boundingBox())!.width).toBeGreaterThanOrEqual(130);
    await input.fill('9876543210,25');
    await expect(input).toHaveValue('9.876.543.210,25');
    expect(await input.evaluate(element => element.scrollWidth <= element.clientWidth + 1)).toBe(true);
    await expect(grid.getByRole('row', { name: /Vật tư bảng giá 1 QA-QUOTE-GRID/ }).getByText('19.753.086.420,5', { exact: true })).toBeVisible();
    await input.clear();
  }
  await title.fill('Bảng đang nhập');
  if (!desktop) await header.getByRole('button', { name: 'Mở điều hướng' }).click();
  await (desktop ? sidebar : page).getByRole('link', { name: 'Ký duyệt', exact: true }).click();
  await expect(discard).toBeVisible();
  await discard.getByRole('button', { name: 'Tiếp tục nhập' }).click();
  await expect(title).toHaveValue('Bảng đang nhập');
  await cancel.click();
  await expect(discard).toBeVisible();
  await discard.getByRole('button', { name: 'Tiếp tục nhập' }).click();
  const warning = page.waitForEvent('dialog', { timeout: 8000 });
  await page.evaluate(() => { window.setTimeout(() => window.location.reload(), 0); });
  const browserPrompt = await warning;
  expect(browserPrompt.type()).toBe('beforeunload');
  await browserPrompt.dismiss();
  await expect(title).toHaveValue('Bảng đang nhập');
  if (desktop) {
    await main.getByRole('combobox', { name: 'Nhà cung cấp 1' }).fill('NCC bảng giá kiểm thử');
    await page.getByRole('option', { name: 'NCC bảng giá kiểm thử', exact: true }).click();
    await clickWrite(page, 'Lưu nháp', '/evaluations');
    await expect(page).toHaveURL(/quoteEditor=edit/);
    await expect(title).toHaveValue('Bảng đang nhập');
    await cancel.click();
    await expect(page).not.toHaveURL(/quoteEditor=/);
    await expect(discard).toHaveCount(0);
  } else {
    await cancel.click();
    await discard.getByRole('button', { name: 'Rời màn hình' }).click();
    await expect(page).not.toHaveURL(/quoteEditor=/);
  }
});

test('proposal readers can open shared supplier comparisons', async ({ page }, info) => {
  await login(page, fixture.quoteReader);
  await page.goto('/procurement/proposals/' + fixture.quoteProposals[info.project.name] + scope + '&view=control&tab=overview');
  await page.getByRole('tab', { name: 'So sánh nhà cung cấp' }).click();
  const main = page.getByRole('main');
  const comparison = main.getByRole('table', { name: 'So sánh nhà cung cấp' });
  await expect(comparison.getByRole('columnheader', { name: /NCC bảng giá kiểm thử/ })).toBeVisible();
  await expect(comparison.getByText('100 ₫', { exact: true }).first()).toBeVisible();
  await expect(main.getByRole('button', { name: 'Lập bảng giá', exact: true })).toHaveCount(0);
  await expect(main.getByRole('button', { name: 'Xuất Excel', exact: true })).toHaveCount(0);
});

test('ERP sidebar keeps its preference across modules and browser reload', async ({ page }, info) => {
  test.skip(info.project.name !== 'desktop', 'Desktop sidebar; mobile navigation is covered in the quotation workspace test.');
  await login(page, fixture.organizationAdmin);
  const sidebar = page.getByRole('navigation', { name: 'Điều hướng chính' });
  const collapse = page.getByRole('button', { name: 'Thu gọn thanh điều hướng' });
  const expand = page.getByRole('button', { name: 'Mở rộng thanh điều hướng' });
  await expect(sidebar).toHaveCount(0);
  await page.getByRole('button', { expanded: false }).filter({ hasText: /Demo|Admin|Quản trị/i }).first().click();
  await expect(page.getByRole('menuitem', { name: 'Hồ sơ của tôi' })).toBeVisible();
  await page.keyboard.press('Escape');
  await page.getByRole('main').getByRole('link', { name: /Quản trị ERP/ }).click();
  await expect(sidebar).toBeVisible();
  const expandedWidth = (await sidebar.boundingBox())!.width;
  await collapse.click();
  await expect.poll(async () => (await sidebar.boundingBox())!.width).toBeLessThan(expandedWidth - 150);
  const admin = sidebar.getByRole('link', { name: 'Tổng quan quản trị' });
  await admin.hover();
  await expect(page.getByRole('tooltip')).toHaveText('Tổng quan quản trị');
  await admin.click();
  await expect(page).toHaveURL(/\/admin$/);
  await expect(expand).toBeVisible();
  await page.reload();
  await expect(expand).toBeVisible();
  const group = sidebar.getByRole('button', { name: 'Người dùng & phân quyền' });
  await group.focus();
  await page.keyboard.press('Enter');
  const menu = page.getByRole('menu', { name: 'Người dùng & phân quyền' });
  await expect(menu.getByRole('menuitem', { name: 'Người dùng' })).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(group).toBeFocused();
  await sidebar.getByRole('link', { name: 'Trang chủ ERP' }).click();
  await expect(sidebar).toHaveCount(0);
  await page.getByRole('main').getByRole('link', { name: /Quản trị ERP/ }).click();
  await expect(expand).toBeVisible();
  await expand.click();
  await expect(sidebar.getByText('Quản trị ERP', { exact: true })).toBeVisible();
});

test('operational overview and proposal entry reuse the authorized project scope', async ({ page }, info) => {
  await login(page, fixture.entryWriter);
  await page.goto('/procurement');
  await expect(page.getByRole('region', { name: 'Chỉ số mua hàng' })).toBeVisible();
  await expect(page.getByRole('search', { name: 'Bộ lọc tổng quan' }).getByRole('combobox', { name: 'Dự án', exact: true })).toHaveValue('Tất cả dự án (1)');
  const orders = page.getByRole('button', { name: /^Lệnh vật tư chưa hoàn thành/ });
  await orders.click();
  const report = page.getByRole('dialog', { name: /^Lệnh vật tư chưa hoàn thành/ });
  await expect(report.getByRole('group', { name: 'Lọc theo tiến độ' })).toBeVisible();
  await expect(page).toHaveURL(/report=procurement-orders/);
  await page.keyboard.press('Escape');
  await expect(report).toHaveCount(0);
  if (info.project.name === 'mobile') await page.getByRole('button', { name: 'Mở điều hướng' }).click();
  await page.getByRole('link', { name: 'Lập đề xuất', exact: true }).click();
  await expect(page.getByRole('region', { name: 'Lập đề xuất mới', exact: true })).toHaveCount(0);
  await page.getByRole('button', { name: 'Lập đề xuất', exact: true }).click();
  await expect(page).toHaveURL(new RegExp('project=' + fixture.entryProjectId));
  await expect(page.getByRole('heading', { name: 'Lập đề xuất vật tư', exact: true })).toBeVisible();
  await page.getByLabel('Tên kỹ sư').fill('Kỹ sư đang nhập');
  if (info.project.name === 'mobile') await page.getByRole('button', { name: 'Mở điều hướng' }).click();
  await page.getByRole('link', { name: 'Định mức dự án', exact: true }).click();
  await expect(page.getByRole('dialog', { name: 'Đề xuất chưa lưu' })).toBeVisible();
  await page.getByRole('button', { name: 'Tiếp tục nhập' }).click();
  await expect(page.getByLabel('Tên kỹ sư')).toHaveValue('Kỹ sư đang nhập');
  await page.getByRole('button', { name: 'Quay lại danh sách' }).click();
  await page.getByRole('button', { name: 'Rời màn hình' }).click();
  await page.goto('/procurement/projects?view=norm');
  await expect(page.getByRole('heading', { name: 'Chọn dự án để tiếp tục' })).toBeVisible();
  await expect(page.getByRole('combobox', { name: 'Chọn dự án', exact: true })).toBeVisible();
});

test('material entry uses responsive editable columns and stages Excel before saving', async ({ page }, info) => {
  await login(page, fixture.entryWriter);
  const entryScope = '?project=' + fixture.entryProjectId;
  const mobile = info.project.name === 'mobile';
  const widths = mobile ? [412] : [1280, 1440, 1920];
  async function checkGrid(name: string) {
    const grid = page.getByRole('table', { name });
    for (const width of widths) {
      if (!mobile) await page.setViewportSize({ width, height: 850 });
      const row = grid.getByRole('row').nth(1);
      const material = row.getByRole('combobox', { name: 'Vật tư 1' });
      const quantity = row.getByRole('textbox', { name: 'Số lượng 1' });
      await expect(material).toBeVisible();
      const materialCell = (await row.getByRole('cell').nth(1).boundingBox())!;
      const quantityCell = (await row.getByRole('cell').nth(3).boundingBox())!;
      expect(materialCell.width - (await material.boundingBox())!.width).toBeLessThan(28);
      expect(quantityCell.width - (await quantity.boundingBox())!.width).toBeLessThan(25);
      expect(Math.abs((await material.boundingBox())!.height - (await quantity.boundingBox())!.height)).toBeLessThan(2);
      expect((await row.getByRole('cell').first().boundingBox())!.width).toBeLessThanOrEqual(60);
      await expect(row.locator('label')).toHaveCount(0);
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1)).toBe(true);
      if (mobile) expect((await grid.boundingBox())!.width).toBeGreaterThan(width);
    }
    return grid;
  }
  let writes = 0;
  page.on('request', request => {
    const path = new URL(request.url()).pathname;
    if (request.method() !== 'GET' && /\/workbooks\/[^/]+\/import$|\/projects\/[^/]+\/(proposals|norms\/supplements)$/.test(path)) writes++;
  });
  async function stageWorkbook(name: string, fixtureBytes: string) {
    const before = writes;
    await page.getByRole('button', { name: 'Nhập Excel', exact: true }).click();
    const dialog = page.getByRole('dialog');
    const download = page.waitForEvent('download');
    await dialog.getByRole('button', { name: 'Tải Excel mẫu' }).click();
    expect((await download).suggestedFilename()).toBe(name);
    await dialog.getByLabel('Tệp XLSX').setInputFiles({ name,
      mimeType: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', buffer: Buffer.from(fixtureBytes, 'base64') });
    await dialog.getByRole('button', { name: 'Xem trước', exact: true }).click();
    await expect(dialog.getByRole('table', { name: 'Xem trước workbook' })).toContainText('ENTRY-02');
    await dialog.getByRole('button', { name: 'Nạp vào bảng vật tư' }).click();
    await expect(dialog.getByText('Thay toàn bộ các dòng đang nhập bằng các dòng từ Excel?')).toBeVisible();
    await dialog.getByRole('button', { name: 'Giữ dòng hiện tại' }).click();
    await dialog.getByRole('button', { name: 'Nạp vào bảng vật tư' }).click();
    await dialog.getByRole('button', { name: 'Thay thế dòng vật tư' }).click();
    await expect(dialog).toHaveCount(0);
    expect(writes).toBe(before);
  }

  await page.goto('/procurement/projects' + entryScope + '&view=norm-request&edit=1');
  await pick(page, 'Nghiệp vụ định mức', 'Bổ sung nhanh định mức');
  const norm = await checkGrid('Nhập dòng định mức');
  await expect(page.getByRole('region', { name: 'Luồng xử lý và phê duyệt' })).toBeVisible();
  if (mobile) {
    await page.goto('/procurement/proposals' + entryScope + '&view=mine&draft=1');
    await checkGrid('Dòng vật tư đề xuất');
    return;
  }
  await pick(page, 'Vật tư 1', /ENTRY-01/);
  await norm.getByRole('textbox', { name: 'Số lượng 1' }).fill('2');
  await stageWorkbook('Mau dinh muc.xlsx', fixture.entryNormWorkbook);
  await expect(norm.getByRole('textbox', { name: 'Số lượng 1' })).toHaveValue('4');
  await pick(page, 'Nhân sự áp giá', 'Synthetic Material Reviewer 1');
  await pick(page, 'Kiểm soát viên định mức', 'Synthetic Material Reviewer 1');
  await pick(page, 'Trưởng phòng dự án', 'Synthetic Material Reviewer 2');
  await pick(page, 'Giám đốc định mức', 'Synthetic Material Reviewer 3');
  await clickWrite(page, 'Trình duyệt bổ sung', '/norms/supplements');
  await expect(page.getByRole('status').filter({ hasText: 'Đã lưu' })).toBeVisible();

  await page.goto('/procurement/projects' + entryScope + '&view=norm');
  await page.getByRole('tab', { name: 'Lập và trình duyệt' }).click();
  await expect(page.getByText(/đang chờ duyệt/).first()).toBeVisible();
  await page.goto('/procurement/proposals' + entryScope + '&view=mine&draft=1');
  const proposal = await checkGrid('Dòng vật tư đề xuất');
  const contact = page.getByRole('region', { name: 'Thông tin đề xuất' });
  await contact.getByLabel('Tên kỹ sư').fill('Synthetic Engineer');
  await contact.getByLabel('Số ĐT kỹ sư').fill('0912 345 678');
  await contact.getByLabel('Địa chỉ giao hàng').fill('Địa chỉ kiểm thử');
  await page.getByRole('button', { name: 'Thêm dòng vật tư' }).click();
  await pick(page, 'Vật tư 2', /ENTRY-02/);
  await proposal.getByRole('textbox', { name: 'Số lượng 2' }).fill('6');
  await proposal.getByLabel('Ngày cần giao 2').fill('2026-12-28');
  await proposal.getByRole('textbox', { name: 'Lý do ngoài hoặc vượt định mức 2' }).fill('Vật tư thay thế');
  await proposal.getByRole('button', { name: 'Bỏ dòng 1' }).click();
  await expect(proposal.getByRole('textbox', { name: 'Số lượng 1' })).toHaveValue('6');
  await expect(proposal.getByLabel('Ngày cần giao 1')).toHaveValue('2026-12-28');
  await expect(proposal.getByRole('textbox', { name: 'Lý do ngoài hoặc vượt định mức 1' })).toHaveValue('Vật tư thay thế');
  await stageWorkbook('Mau de xuat.xlsx', fixture.entryProposalWorkbook);
  await expect(proposal.getByRole('textbox', { name: 'Số lượng 1' })).toHaveValue('3');
  await expect(proposal.getByLabel('Ngày cần giao 1')).toHaveValue('2026-12-27');
  await expect(contact.getByLabel('Tên kỹ sư')).toHaveValue('Synthetic Engineer');
  await proposal.getByRole('textbox', { name: 'Lý do ngoài hoặc vượt định mức 1' }).fill('Lý do từ đề xuất');
  await page.getByRole('button', { name: 'Quay lại danh sách' }).click();
  await expect(page.getByRole('dialog', { name: 'Đề xuất chưa lưu' })).toBeVisible();
  await page.getByRole('button', { name: 'Tiếp tục nhập' }).click();
  await clickWrite(page, 'Lưu đề xuất nháp', '/proposals');
  const saved = page.getByRole('dialog', { name: 'Đề xuất mới' });
  await expect(saved.getByText('ENTRY-02', { exact: true })).toBeVisible();
  await expect(saved.getByText('Lý do từ đề xuất', { exact: true })).toBeVisible();
});

async function clickWrite(page: Page, button: string, path: string | RegExp, status = 200) {
  const match = page.waitForResponse(response => response.request().method() !== 'GET'
    && (typeof path === 'string' ? new URL(response.url()).pathname.endsWith(path) : path.test(response.url())));
  await page.getByRole('button', { name: button, exact: true }).click();
  const reply = await match;
  expect(reply.status()).toBe(status);
  await expect(page.locator('form[aria-busy="true"]')).toHaveCount(0);
  return reply;
}

async function sign(page: Page, label: string, approve: boolean) {
  await page.goto('/procurement/approvals' + scope);
  await expect(page).toHaveURL(/\/procurement\/approvals\?project=/);
  await expect(page.getByRole('heading', { name: 'Ký duyệt', exact: true })).toBeVisible();
  const row = page.getByRole('button', { name: /^Xem bước ký/ }).filter({ hasText: label }).filter({ hasNotText: 'QA-INBOX-' });
  await expect(row, `Hàng đợi phải có bước ký ${label}`).toBeVisible();
  await row.click();
  if (approve) {
    await page.getByRole('button', { name: 'Ký duyệt', exact: true }).click();
    await pick(page, 'Chữ ký của tôi', 'synthetic.pdf');
    await clickWrite(page, 'Xác nhận ký duyệt hồ sơ', /\/decision$/);
  } else {
    await page.getByRole('button', { name: 'Từ chối', exact: true }).click();
    await page.getByLabel('Lý do từ chối').fill('Bổ sung căn cứ tổng hợp');
    await clickWrite(page, 'Xác nhận gửi từ chối', /\/decision$/);
  }
}

test('proposal detail changes project at the register and keeps the procurement view', async ({ page }, info) => {
  await login(page, fixture.controller);
  for (const view of ['control', 'quotes']) {
    await page.goto('/procurement/proposals/' + fixture.documentProposal + scope + '&view=' + view + '&tab=overview');
    await expect(page.getByRole('heading', { name: 'Kiểm soát vật tư' })).toBeVisible();
    if (info.project.name === 'desktop') {
      const label = view === 'control' ? 'Kiểm soát đề xuất MH' : 'So sánh nhà cung cấp';
      await expect(page.getByRole('link', { name: label, exact: true })).toHaveAttribute('aria-current', 'page');
    }
    await pick(page, 'Dự án', new RegExp(fixture.inboxProjectCode));
    await expect(page).toHaveURL(/\/procurement\/proposals\?/);
    const selected = new URL(page.url()).searchParams;
    expect(selected.get('view')).toBe(view);
    expect(selected.get('project')).not.toBe(fixture.projectId);
    expect(selected.has('tab')).toBe(false);
    await expect(page.getByRole('combobox', { name: 'Dự án', exact: true })).toHaveValue(new RegExp(fixture.inboxProjectCode));
  }
});

test('approval inbox opens tasks across projects and restores the mobile list', async ({ page }, info) => {
  await login(page, fixture.controller);
  await page.goto('/procurement/approvals');
  const first = page.getByRole('button', { name: /Xem bước ký · QA-INBOX-01/ });
  const second = page.getByRole('button', { name: /Xem bước ký · QA-INBOX-02/ });
  await expect(first).toBeVisible();
  await expect(second).toBeVisible();
  const master = page.getByRole('region', { name: 'Hộp thư ký duyệt' });
  const desktop = info.project.name === 'desktop';
  const sidebarCount = page.getByLabel('2 hồ sơ đến lượt ký');
  if (desktop) await expect(sidebarCount).toBeVisible();
  let documentLoads = 0;
  page.on('request', request => { if (request.isNavigationRequest()) documentLoads++; });
  await page.getByRole('button', { name: 'Theo dự án', exact: true }).click();
  await expect(master.getByRole('heading', { name: new RegExp(fixture.inboxProjectCode) })).toBeVisible();
  await pick(page, 'Dự án', new RegExp(fixture.inboxProjectCode));
  await expect(first).toHaveCount(0);
  await expect(second).toBeVisible();
  if (desktop) await expect(sidebarCount).toBeVisible();
  await page.getByRole('button', { name: 'Xóa bộ lọc' }).click();
  await page.getByRole('button', { name: 'Bộ lọc', exact: true }).click();
  await pick(page, 'Công ty', 'Synthetic B');
  await expect(first).toHaveCount(0);
  await expect(second).toBeVisible();
  await page.getByRole('button', { name: 'Xóa bộ lọc' }).click();
  await page.getByRole('button', { name: 'Bộ lọc', exact: true }).click();
  await page.getByRole('searchbox', { name: 'Tìm hồ sơ' }).fill('inbox-01');
  await expect(first).toBeVisible();
  await expect(second).toHaveCount(0);
  await page.getByRole('searchbox', { name: 'Tìm hồ sơ' }).clear();
  await first.click();
  await expect(page.getByRole('region', { name: 'Quy trình ký duyệt' }).getByText('Chỉ huy trưởng')).toBeVisible();
  await expect(page.getByRole('link', { name: 'Mở hồ sơ gốc' })).toBeVisible();
  await expect(page).toHaveURL(new RegExp('round=' + fixture.signingRound));
  if (desktop) {
    const a = (await master.boundingBox())!;
    const b = (await page.getByRole('region', { name: 'QA-INBOX-01', exact: true }).boundingBox())!;
    expect(a.width / (a.width + b.width)).toBeCloseTo(.27, 1);
    expect(b.x).toBeGreaterThan(a.x + a.width);
  } else {
    await expect(master).toBeHidden();
    await expect(page.getByRole('heading', { name: 'QA-INBOX-01', exact: true })).toBeFocused();
    await page.getByRole('button', { name: 'Danh sách hồ sơ' }).click();
    await expect(master).toBeVisible();
  }
  await second.click();
  await expect(page.getByRole('heading', { name: 'QA-INBOX-02', exact: true })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Từ chối', exact: true })).toBeInViewport();
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1)).toBe(true);
  expect(documentLoads).toBe(0);
});

test('desktop approval inbox refreshes counters and offers the next task after rejection', async ({ page }, info) => {
  test.skip(info.project.name !== 'desktop');
  await login(page, fixture.inboxReviewer);
  await page.goto('/procurement/approvals?round=' + fixture.rejectRound);
  await expect(page.getByRole('tab', { name: 'Chờ tôi duyệt 2' })).toBeVisible();
  for (const status of ['Hồ sơ của tôi', 'Đang trình duyệt', 'Đã duyệt', 'Trả lại/Từ chối', 'Tất cả hồ sơ', 'Đã xử lý'])
    await expect(page.getByRole('tab', { name: new RegExp(status + ' [0-9.]+$') })).toBeVisible();
  await page.getByRole('button', { name: 'Từ chối', exact: true }).click();
  const dialog = page.getByRole('dialog', { name: 'Từ chối hồ sơ' });
  const confirm = dialog.getByRole('button', { name: 'Xác nhận gửi từ chối' });
  await expect(confirm).toBeDisabled();
  await dialog.getByLabel('Lý do từ chối').fill('   ');
  await expect(confirm).toBeDisabled();
  const reason = 'Cần bổ sung chứng từ bàn giao';
  await dialog.getByLabel('Lý do từ chối').fill(reason);
  await clickWrite(page, 'Xác nhận gửi từ chối', /\/decision$/);
  await expect(page.getByRole('tab', { name: 'Chờ tôi duyệt 1' })).toBeVisible();
  await expect(page.getByRole('tab', { name: /^Trả lại\/Từ chối [1-9]/ })).toBeVisible();
  await expect(page.getByLabel('1 hồ sơ đến lượt ký')).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Chi tiết hồ sơ', exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Hồ sơ tiếp theo' }).click();
  await expect(page.getByRole('heading', { name: 'QA-DECISION-01', exact: true })).toBeVisible();
  await page.getByRole('tab', { name: 'Đã xử lý 1' }).click();
  await page.getByRole('button', { name: /Xem bước ký · QA-DECISION-02/ }).click();
  await expect(page.getByRole('region', { name: 'Lịch sử xử lý' })).toContainText(reason);
  await expect(page.getByRole('button', { name: 'Từ chối', exact: true })).toHaveCount(0);
});

test('compact timeline, document tabs and norm entry use scoped ERP data', async ({ page, browser }, info) => {
  await login(page, fixture.controller);
  await page.goto('/procurement/timeline' + scope);
  await page.getByRole('tab', { name: 'Quy trình ký duyệt' }).click();
  await page.getByRole('searchbox', { name: 'Tìm mã hồ sơ' }).fill('QA-INBOX-01');
  await page.getByLabel('Người hoặc vai trò đang xử lý').fill('Kiểm soát viên');
  await page.getByRole('button', { name: 'Lọc hồ sơ' }).click();
  const row = page.getByRole('table', { name: 'Hồ sơ trình ký' }).getByRole('row').filter({ hasText: 'QA-INBOX-01' });
  await expect(row).toBeVisible();
  await expect(row.getByText('Chỉ huy trưởng')).toHaveCount(0);
  await row.getByRole('button', { name: 'Xem chi tiết' }).click();
  const round = page.getByRole('dialog', { name: 'QA-INBOX-01' });
  await expect(round.getByRole('region', { name: 'Quy trình ký duyệt' })).toContainText('Chỉ huy trưởng');
  await expect(round.getByRole('region', { name: 'Lịch sử xử lý' })).toBeVisible();
  await expect(round.getByRole('link', { name: 'Đi đến ký duyệt' })).toHaveAttribute('href', new RegExp('round=' + fixture.signingRound));
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1)).toBe(true);
  if (info.project.name !== 'desktop') return;

  const writer = await browser.newPage();
  try {
    await login(writer, fixture.author);
    await writer.goto('/procurement/documents' + scope);
    await expect(writer.getByRole('table', { name: 'Tổng hợp đơn hàng' })).toBeVisible();
    await writer.getByRole('tab', { name: 'Theo dự án' }).click();
    await expect(writer.getByRole('table', { name: 'Chứng từ theo dự án' })).toBeVisible();
    await writer.getByRole('tab', { name: 'Chứng từ còn thiếu' }).click();
    await expect(writer.getByRole('searchbox', { name: 'Tìm mã đơn, đề xuất hoặc NCC' })).toBeVisible();
    await expect(writer.getByRole('table', { name: 'Chứng từ theo dự án' })).toHaveCount(0);
    await writer.getByRole('tab', { name: 'Kho chứng từ' }).click();
    await expect(writer.getByRole('searchbox', { name: 'Tên tệp, số đề xuất hoặc công trình' })).toBeVisible();
    await writer.goto('/procurement/projects' + scope + '&view=norm');
    await writer.getByRole('tab', { name: 'Lập và trình duyệt' }).click();
    await writer.getByRole('button', { name: 'Tạo bản nháp mới' }).click();
    await writer.getByRole('button', { name: 'Thêm hạng mục', exact: true }).first().click();
    await writer.getByRole('dialog').getByLabel('Tên hạng mục').fill('Hạng mục chưa lưu');
    await writer.getByRole('dialog').getByRole('button', { name: 'Lưu hạng mục' }).click();
    const status = writer.getByText('Có thay đổi chưa lưu');
    await expect(status).toBeVisible();
    // Opening the import saves the draft first, so nothing typed so far is lost.
    await writer.getByRole('button', { name: 'Nhập Excel' }).click();
    const importDialog = writer.getByRole('dialog', { name: 'Nhập định mức từ Excel' });
    await expect(importDialog.getByRole('button', { name: /dòng vào bản nháp/ })).toHaveCount(0);
    const downloading = writer.waitForEvent('download');
    await importDialog.getByRole('button', { name: 'Tải Excel mẫu' }).click();
    expect((await downloading).suggestedFilename()).toBe('Mau dinh muc.xlsx');
    await importDialog.getByRole('button', { name: 'Đóng chi tiết' }).click();
    await expect(status).toHaveCount(0);
    await writer.getByRole('button', { name: /^Hồ sơ( \(|$)/ }).click();
    await writer.getByLabel('Số hồ sơ').fill('QA-CHUA-LUU');
    await writer.getByRole('button', { name: 'Xong' }).click();
    await expect(status).toBeVisible();
    await writer.getByRole('link', { name: 'Timeline', exact: true }).click();
    await expect(writer.getByRole('dialog', { name: 'Định mức chưa lưu' })).toBeVisible();
    await writer.getByRole('button', { name: 'Tiếp tục nhập' }).click();
    await expect(status).toBeVisible();
  } finally {
    await writer.close();
  }
});

test('project norm keeps the workbook structure from import to approval and purchasing', async ({ page, browser }, info) => {
  const normScope = '?project=' + fixture.normProjectId;
  await login(page, fixture.normWriter);
  if (info.project.name === 'mobile') {
    // The desktop run above has put version 1 in force.
    await page.goto('/procurement/projects' + normScope + '&view=norm');
    const tree = page.getByRole('treegrid', { name: 'Dòng định mức' });
    await expect(tree.getByRole('row', { name: /VT-01/ }).first()).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1)).toBe(true);
    // On a phone the quantity column must be reachable beside the fixed code column.
    const quantity = tree.locator('[data-column=quantity]').first();
    await quantity.evaluate(cell => cell.scrollIntoView({ inline: 'end', block: 'nearest' }));
    const code = (await tree.locator('td[data-column=code]').first().boundingBox())!;
    const box = (await quantity.boundingBox())!;
    expect(box.x).toBeGreaterThanOrEqual(code.x + code.width - 1);
    return;
  }
  await page.goto('/procurement/projects' + normScope + '&view=norm-request&edit=1');
  await page.getByRole('button', { name: 'Nhập Excel' }).click();
  const dialog = page.getByRole('dialog', { name: 'Nhập định mức từ Excel' });
  // A file that cannot be read says why, and the next one is accepted from the same place.
  await dialog.getByLabel('Tệp định mức XLSX').setInputFiles({ name: 'QA-HONG.xlsx',
    mimeType: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', buffer: Buffer.from('a,b,c') });
  await expect(dialog.getByRole('alert')).toContainText('Tệp không đúng định dạng Excel Workbook (.xlsx).');
  await dialog.screenshot({ path: info.outputPath('norm-import-refused.png') });
  await dialog.getByLabel('Tệp định mức XLSX').setInputFiles({ name: 'QA-DM.xlsx',
    mimeType: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', buffer: Buffer.from(fixture.normListWorkbook, 'base64') });
  await expect(dialog.getByRole('group', { name: 'Đối soát mã' })).toBeVisible();
  await dialog.getByRole('button', { name: 'Xem trước nội dung' }).click();
  await expect(dialog.getByRole('treegrid', { name: 'Xem trước định mức' }).getByRole('row', { name: /VT-01/ })).toHaveCount(4);
  await dialog.getByRole('button', { name: 'Tiếp tục' }).click();
  await dialog.getByRole('button', { name: /^Nhập \d+ dòng vào bản nháp$/ }).click();
  const grid = page.getByRole('treegrid', { name: 'Nội dung bản nháp' });
  await expect(grid.getByRole('row', { name: /VT-01/ })).toHaveCount(4);
  await expect(page.getByRole('tab', { name: /Kiểm tra \(0 lỗi/ })).toBeVisible();

  // Moving a line survives saving and a reload.
  const cable = grid.getByRole('row', { name: /TB-01/ }).first();
  await cable.locator('[data-column=code]').click();
  await page.keyboard.press('Alt+ArrowDown');
  await clickWrite(page, 'Lưu nháp', '/norm-draft');
  await page.reload();
  await expect(grid.getByRole('row').filter({ has: page.locator('[data-column=code]') }).first()).toContainText('VT-01');

  // A new code is created by saving, without an approval. One that was typed over is offered for creation.
  for (const code of ['QA-MOI-01', 'QA-MOI-02']) {
    await page.getByRole('button', { name: 'Thêm vật tư' }).click();
    const material = page.getByRole('dialog', { name: 'Thêm vật tư' });
    await material.getByRole('tab', { name: 'Mã mới, chưa có trong thư viện' }).click();
    await material.getByLabel('Mã vật tư').fill(code);
    await material.getByLabel('Đơn vị tính').fill('Thùng mẫu');
    await material.getByLabel('KL BVTC được duyệt').fill('2');
    await material.getByRole('button', { name: 'Thêm dòng' }).click();
  }
  const typed = grid.getByRole('row', { name: /QA-MOI-02/ }).locator('[data-column=code]');
  await typed.focus();
  await page.keyboard.press('Enter');
  await grid.getByRole('textbox').or(grid.getByRole('combobox')).fill('QA-MOI-03');
  await page.keyboard.press('Enter');
  await clickWrite(page, 'Lưu nháp', '/norm-draft');
  await expect(page.getByRole('tab', { name: /Kiểm tra \(1 mã mới, 0 lỗi/ })).toBeVisible();
  await page.getByRole('button', { name: 'Tạo 1 mã mới' }).click();
  await clickWrite(page, 'Tạo 1 mã', '/norm-draft/codes');
  await expect(page.getByRole('tab', { name: /Kiểm tra \(0 lỗi/ })).toBeVisible();

  // The unit of a linked line can be changed. A slip is put right from the list of problems.
  await grid.getByRole('row', { name: /TB-01/ }).first().locator('[data-column=unit]').focus();
  await page.keyboard.press('Enter');
  await grid.getByRole('textbox').fill('Hộp mẫu');
  await page.keyboard.press('Enter');
  await clickWrite(page, 'Lưu nháp', '/norm-draft');
  await page.getByRole('tab', { name: /Kiểm tra \(1 lỗi/ }).click();
  await page.getByRole('button', { name: /^Đổi sang .* TB-01$/ }).click();
  await clickWrite(page, 'Lưu và kiểm tra lại', '/norm-draft');
  await expect(page.getByRole('tab', { name: /Kiểm tra \(0 lỗi/ })).toBeVisible();
  const footer = page.getByRole('contentinfo').filter({ hasText: 'Lưu nháp' }).or(page.locator('footer').filter({ hasText: 'Lưu nháp' }));
  const [saveBox, submitBox] = [await footer.getByRole('button', { name: 'Lưu nháp' }).boundingBox(), await footer.getByRole('button', { name: 'Trình duyệt', exact: true }).boundingBox()];
  expect(Math.abs(saveBox!.y - submitBox!.y)).toBeLessThan(2);

  await page.getByRole('button', { name: 'Trình duyệt', exact: true }).click();
  await pick(page, 'Người ký định mức', 'Synthetic Norm Signer');
  await page.getByRole('dialog').getByRole('button', { name: 'Trình duyệt', exact: true }).click();
  await expect(page.getByText(/Phiên bản 1 đang chờ duyệt/)).toBeVisible();

  // While it waits, the content is readable and can be corrected and submitted again to the same signer.
  await page.goto('/procurement/projects' + normScope + '&view=norm-request&edit=1');
  await expect(page.getByRole('treegrid', { name: 'Dòng định mức' }).getByRole('row', { name: /VT-01/ }).first()).toBeVisible();
  await page.getByRole('button', { name: 'Chỉnh sửa', exact: true }).click();
  await expect(page.getByText(/Phiên bản 1 vẫn đang chờ duyệt/)).toBeVisible();
  await page.getByRole('button', { name: 'Trình duyệt lại', exact: true }).click();
  await expect(page.getByRole('dialog').getByRole('combobox', { name: 'Người ký định mức' })).toContainText('Synthetic Norm Signer');
  await page.getByRole('dialog').getByRole('button', { name: 'Trình duyệt', exact: true }).click();
  await expect(page.getByText(/Phiên bản 2 đang chờ duyệt/)).toBeVisible();

  const signer = await browser.newPage();
  try {
    await login(signer, fixture.normSigner);
    await signer.goto('/procurement/approvals');
    await signer.getByRole('main').getByRole('button', { name: /Dự án định mức kiểm thử/ }).first().click();
    await expect(signer.getByRole('treegrid', { name: 'Dòng định mức' })).toContainText('Thiết bị chính');
    await signer.getByRole('button', { name: 'Ký duyệt', exact: true }).click();
    await clickWrite(signer, 'Xác nhận ký duyệt hồ sơ', /\/decision$/);
  } finally {
    await signer.close();
  }

  await page.goto('/procurement/projects' + normScope + '&view=norm');
  await expect(page.getByText('Đang áp dụng', { exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Tổng hợp theo mã' }).click();
  await expect(page.getByRole('table', { name: 'Tổng hợp theo mã' }).getByRole('row', { name: /VT-01/ })).toHaveCount(2);

  await page.goto('/procurement/proposals' + normScope + '&view=mine&draft=1');
  await page.getByRole('button', { name: 'Thêm từ định mức' }).click();
  const picker = page.getByRole('dialog', { name: 'Thêm vật tư từ định mức' });
  await picker.getByRole('searchbox').fill('Thanh treo');
  const take = picker.getByRole('button', { name: /^Lấy hết phần còn lại của VT-01/ });
  await expect(take).toHaveCount(3);
  for (let index = 0; index < 3; index++) await take.nth(index).click();
  await picker.getByRole('button', { name: 'Thêm 1 dòng đề xuất' }).click();
  await expect(page.getByRole('button', { name: 'Chọn dòng định mức 1' })).toHaveText('Chia 3 dòng');
  await expect(page.getByRole('textbox', { name: 'Số lượng 1' })).toHaveValue('24');
});

test('desktop opens project information from a non-action cell and scoped URL', async ({ page }, info) => {
  test.skip(info.project.name !== 'desktop');
  await login(page, fixture.author);
  await page.goto('/procurement/projects');
  const projectRow = page.getByRole('table', { name: 'Dự án triển khai' }).getByRole('row')
    .filter({ has: page.getByRole('cell', { name: fixture.projectCode, exact: true }) });
  await projectRow.getByRole('cell').first().click();
  const projectDrawer = page.getByRole('dialog');
  const facts = projectDrawer.getByRole('region', { name: 'Thông tin dự án' });
  await expect(facts.getByText('Loại dự án', { exact: true })).toBeVisible();
  await expect(facts.getByText('Áp định mức', { exact: true })).toBeVisible();
  await expect(facts.getByText('Hợp đồng sau VAT', { exact: true })).toBeVisible();
  await expect(facts.getByRole('textbox')).toHaveCount(0);
  await projectDrawer.getByRole('button', { name: 'Đóng chi tiết' }).click();
  await expect(projectRow.getByRole('button')).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(projectDrawer).toBeVisible();
  await page.goto('/procurement/projects' + scope);
  await expect(page.getByRole('region', { name: 'Thông tin dự án' }).getByText('Loại dự án', { exact: true })).toBeVisible();
});

test('desktop follows project dependency links to the same project', async ({ page }, info) => {
  test.skip(info.project.name !== 'desktop');
  await login(page, fixture.author);
  await page.goto('/procurement/projects');
  const row = page.getByRole('table', { name: 'Dự án triển khai' }).getByRole('row')
    .filter({ has: page.getByRole('cell', { name: fixture.projectCode, exact: true }) });
  await row.getByRole('link', { name: 'Xem định mức', exact: true }).click();
  await expect(page.getByRole('region', { name: 'Phiên bản định mức đang xem' })).toBeVisible();
  expect(new URL(page.url()).searchParams.get('project')).toBe(fixture.projectId);

  await page.goto('/procurement/projects' + scope);
  const openDependencies = async () => {
    await page.getByRole('button', { name: 'Kiểm tra phụ thuộc dự án' }).click();
    return page.getByRole('table', { name: 'Hồ sơ phụ thuộc' });
  };
  let dependencies = await openDependencies();
  const routes = [
    ['Định mức dự án', '/procurement/projects', 'norm', 'Phiên bản định mức đang xem'],
    ['Đề xuất của dự án', '/procurement/proposals', 'project', 'Đề xuất của dự án'],
    ['Thư viện mã hạng mục', '/procurement/projects', 'catalog', 'Thư viện mã hạng mục'],
    ['Thông tin NCC', '/procurement/suppliers', null, 'Danh sách nhà cung cấp'],
    ['Phiếu tạo mã mới', '/procurement/projects', 'code-request', 'Phiếu tạo mã mới'],
    ['Biên bản kiểm tra', '/procurement/inventory', null, 'Biên bản kiểm tra'],
    ['Kiểm kê kho', '/procurement/inventory', 'stocktake', 'Kiểm kê kho cuối dự án'],
    ['Chứng từ mua hàng', '/procurement/documents', null, 'Tệp chứng từ'],
    ['Quy ước đặt mã', '/procurement/projects', 'conventions', 'Thư viện quy ước đặt mã'],
    ['Lý do phát sinh', '/procurement/projects', 'reasons', 'Lý do phát sinh'],
    ['Thưởng đơn hàng', '/procurement/reports', null, 'Thưởng đơn hàng hoàn thành'],
  ] as const;
  for (const [label, path, view, region] of routes) {
    await dependencies.getByRole('link', { name: label, exact: true }).click();
    await expect(page.getByRole('region', { name: region, exact: true }).first()).toBeVisible();
    const url = new URL(page.url());
    expect(url.pathname).toBe(path);
    expect(url.searchParams.get('view')).toBe(view);
    expect(url.searchParams.get('project')).toBe(fixture.projectId);
    await page.goto('/procurement/projects' + scope);
    dependencies = await openDependencies();
  }
  await dependencies.getByRole('link', { name: 'Kho công trình', exact: true }).click();
  await expect(page.getByRole('region', { name: 'Kho công trình', exact: true })).toBeFocused();
  await dependencies.getByRole('link', { name: 'Sổ vật tư', exact: true }).click();
  await expect(page.getByRole('dialog', { name: 'Sổ vật tư' })).toBeVisible();
});

test('desktop creates a complete project and shows it after refresh even with a conflicting filter', async ({ page }, info) => {
  test.skip(info.project.name !== 'desktop');
  await login(page, fixture.author);
  await page.goto('/procurement/projects?projectType=xay-lap');
  await page.getByRole('button', { name: 'Tạo dự án', exact: true }).click();
  const drawer = page.getByRole('dialog', { name: 'Tạo dự án' });
  const create = drawer.getByRole('button', { name: 'Tạo dự án', exact: true });
  await drawer.getByRole('combobox', { name: 'Công ty và đơn vị' }).click();
  await page.getByRole('option').filter({ hasNotText: 'Chọn…' }).click();
  await pick(page, 'Đầu mã (khách hàng)', 'Tự nhập mã');
  await drawer.getByRole('textbox', { name: 'Mã dự án', exact: false }).fill('E2E-NEW-PROJECT');
  await drawer.getByRole('textbox', { name: 'Tên dự án', exact: false }).fill('Dự án kiểm thử tạo mới');
  await pick(page, 'Loại dự án', 'Bảo trì');
  await drawer.getByLabel('Hợp đồng sau VAT (VND)').fill('1.250.000.000');
  await drawer.getByLabel('Địa chỉ dự án').fill('Địa chỉ kiểm thử');
  await expect(drawer.getByRole('switch', { name: 'Áp định mức' })).toBeChecked();
  await expect(create).toBeDisabled();
  await drawer.getByLabel('Mã số thuế').fill('0000000001-002');
  await clickWrite(page, 'Tạo dự án', /\/projects$/);
  await expect(drawer).toBeHidden();
  await expect(page).toHaveURL(/\/procurement\/projects$/);
  await expect(page.getByRole('status').filter({ hasText: 'Đã tạo dự án E2E-NEW-PROJECT' })).toBeVisible();
  const row = page.getByRole('row').filter({ hasText: 'E2E-NEW-PROJECT' });
  await expect(row).toBeVisible();
  await page.reload();
  await expect(row).toBeVisible();
  await row.getByRole('button', { name: 'Dự án kiểm thử tạo mới' }).click();
  const facts = page.getByRole('region', { name: 'Thông tin dự án' });
  await expect(facts).toContainText('0000000001-002');
  await expect(facts).toContainText('Địa chỉ kiểm thử');
  await expect(facts).toContainText('Bảo trì');
  await expect(facts).toContainText('1.250.000.000');
  await expect(facts.getByRole('button', { name: 'Chỉnh sửa thông tin dự án' })).toBeVisible();
  const detail = page.getByRole('dialog', { name: 'Dự án kiểm thử tạo mới' });
  const warehouses = detail.getByRole('region', { name: 'Kho công trình' });
  await warehouses.getByLabel('Mã kho').fill('KHO-DU-AN-MOI');
  await warehouses.getByLabel('Tên kho').fill('Kho dự án kiểm thử tạo mới');
  await clickWrite(page, 'Thêm kho', '/warehouses');
  await expect(warehouses.getByRole('cell', { name: 'KHO-DU-AN-MOI' })).toBeVisible();
  await detail.getByRole('button', { name: 'Đóng chi tiết' }).click();

  await page.getByRole('link', { name: 'Định mức dự án', exact: true }).click();
  await row.getByRole('link', { name: 'Dự án kiểm thử tạo mới' }).click();
  await expect(page.getByText('Chưa có định mức cho dự án này.')).toBeVisible();
  await page.getByRole('button', { name: 'Lập định mức', exact: true }).click();
  await expect(page.getByRole('region', { name: 'Lập định mức', exact: true })).toBeVisible();
  await page.getByRole('link', { name: 'Lập đề xuất', exact: true }).click();
  await expect(page.getByRole('button', { name: 'Lập đề xuất', exact: true })).toBeVisible();
  const filters = new URL(page.url()).searchParams;
  filters.set('view', 'import');
  await page.goto('/procurement/projects?' + filters);
  await expect(page.getByRole('region', { name: 'Hàng đợi nhập Excel' })).toBeVisible();
});

test('desktop uses ERP identity, real database workflows and scoped exports', async ({ page, browser }, info) => {
  test.skip(info.project.name !== 'desktop');
  test.setTimeout(300000);
  await login(page, fixture.author);
  await expect(page.getByRole('link', { name: /Kiểm soát mua hàng/ })).toBeVisible();
  await expect(page.getByRole('link', { name: /Quản lý kinh doanh/ })).toHaveCount(0);
  await page.goto('/procurement/projects' + scope);
  await page.getByRole('button', { name: 'Chỉnh sửa thông tin dự án' }).click();
  const config = page.getByRole('switch', { name: 'Áp định mức' });
  await config.check();
  await clickWrite(page, 'Lưu cấu hình', '/configuration');
  await page.getByLabel('Mã kho').fill('KHO-E2E');
  await page.getByLabel('Tên kho').fill('Kho kiểm thử');
  await clickWrite(page, 'Thêm kho', '/warehouses');
  await page.getByRole('link', { name: 'Lý do phát sinh', exact: true }).click();
  await page.getByLabel('Thêm lý do mới').fill('Điều chỉnh thiết kế');
  await page.getByRole('button', { name: 'Thêm lý do', exact: true }).click();
  await page.getByRole('button', { name: 'Lưu danh sách lý do', exact: true }).click();
  await clickWrite(page, 'Xác nhận lưu danh sách lý do', '/configuration/reasons');
  await page.getByRole('link', { name: 'Thư viện mã hạng mục', exact: true }).click();
  await page.getByRole('textbox', { name: 'Mã đơn vị', exact: true }).fill('EA');
  await page.getByRole('textbox', { name: 'Tên đơn vị', exact: true }).fill('Cái');
  await clickWrite(page, 'Thêm đơn vị tính', '/material-units');
  await page.getByRole('textbox', { name: 'Mã vật tư', exact: true }).fill('E2E-M01');
  await page.getByRole('textbox', { name: 'Tên vật tư', exact: true }).fill('Vật tư kiểm thử');
  await pick(page, 'Đơn vị tính', /EA/);
  await clickWrite(page, 'Thêm vật tư', '/materials');
  await page.getByRole('table', { name: 'Thư viện vật tư' }).getByRole('cell', { name: 'Vật tư kiểm thử', exact: true }).click();
  await expect(page.getByRole('dialog', { name: 'E2E-M01' })).toContainText('Mã thay thế');
  await page.keyboard.press('Escape');
  await page.goto('/procurement/projects' + scope + '&view=conventions');
  await page.getByLabel('Mã hạng mục đầu tiên').fill('QA');
  await page.getByLabel('Mã loại đầu tiên').fill('VT');
  await page.getByLabel('Mã xuất xứ đầu tiên').fill('VN');
  await clickWrite(page, 'Tạo phiên bản quy ước đầu tiên', '/configuration/code-conventions');
  await expect(page.getByRole('tab', { name: 'Hạng mục (1)', exact: true })).toBeVisible();
  await page.goto('/procurement/projects' + scope + '&view=code-request');
  await page.getByLabel('Mô tả vật tư · mỗi dòng một tên', { exact: true }).fill('QA\tVT\t16x0,58\t\tVN\tEA\tMã kiểm thử thứ nhất\nQA\tVT\t20\t\tVN\tEA\tMã kiểm thử thứ hai');
  await page.getByRole('button', { name: 'Gợi ý mã' }).click();
  await expect(page.getByRole('table', { name: 'Mã dự kiến' })).toContainText('QA_VT_16x0c58_VN');
  await page.goto('/procurement/projects' + scope + '&view=import');
  await page.getByLabel('Chọn nhiều tệp XLSX').setInputFiles([
    { name: 'QA_Demo_TH.Dinh muc.xlsx', mimeType: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', buffer: Buffer.from('Preview required') },
    { name: 'QA_Demo_PDG-DX-1.xlsx', mimeType: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', buffer: Buffer.from('Preview required') },
  ]);
  await expect(page.getByRole('table', { name: 'Tệp trong hàng đợi' })).toContainText('So sánh nhà cung cấp');
  await expect(page.getByRole('button', { name: 'Nhập workbook', exact: true })).toHaveCount(0);
  await page.getByRole('link', { name: 'Định mức dự án', exact: true }).click();
  await page.getByRole('tab', { name: 'Lập và trình duyệt' }).click();
  const newDraft = page.getByRole('button', { name: 'Tạo bản nháp mới' });
  const addMaterial = page.getByRole('button', { name: 'Thêm vật tư', exact: true });
  await expect(newDraft.or(addMaterial).first()).toBeVisible();
  if (await newDraft.count()) await newDraft.click();
  await addMaterial.click();
  const library = page.getByRole('dialog', { name: 'Thêm vật tư' });
  await library.getByRole('searchbox').fill('e2e m01');
  await library.getByRole('button', { name: 'Thêm E2E-M01' }).click();
  await library.getByRole('button', { name: 'Thêm E2E-M01' }).click();
  await expect(library.getByText(/^Đã thêm 2 dòng/)).toBeVisible();
  await library.getByRole('button', { name: 'Xong' }).click();
  const normGrid = page.getByRole('treegrid', { name: 'Nội dung bản nháp' });
  await expect(normGrid.getByRole('row', { name: /E2E-M01/ })).toHaveCount(2);
  await normGrid.getByRole('button', { name: /^Xóa E2E-M01/ }).last().click();
  const confirmRemoval = page.getByRole('dialog').getByRole('button', { name: /^Xóa/ });
  if (await confirmRemoval.count()) await confirmRemoval.click();
  await expect(normGrid.getByRole('row', { name: /E2E-M01/ })).toHaveCount(1);
  await normGrid.getByRole('row', { name: /E2E-M01/ }).locator('[data-column=code]').dblclick();
  await page.keyboard.press('Control+A');
  await page.keyboard.type('e2e');
  await expect(page.getByRole('listbox', { name: 'Gợi ý vật tư' }).getByRole('option', { name: /E2E-M01/ })).toBeVisible();
  await page.keyboard.press('ArrowDown');
  await page.keyboard.press('Enter');
  await expect(page.getByRole('listbox', { name: 'Gợi ý vật tư' })).toHaveCount(0);
  await normGrid.getByRole('row', { name: /E2E-M01/ }).locator('[data-column=quantity]').dblclick();
  await page.keyboard.type('10');
  await page.keyboard.press('Enter');
  await clickWrite(page, 'Lưu nháp', '/norm-draft');
  await page.getByRole('button', { name: 'Trình duyệt', exact: true }).click();
  await pick(page, 'Người ký định mức', 'Synthetic Procurement');
  await page.getByRole('dialog').getByRole('button', { name: 'Trình duyệt', exact: true }).click();
  await expect(page.getByText(/Phiên bản 1 đang chờ duyệt/)).toBeVisible();

  const review = await browser.newPage();
  const lead = await browser.newPage();
  const director = await browser.newPage();
  await login(review, fixture.controller);
  await login(lead, fixture.site);
  await login(director, fixture.director);
  await sign(review, 'Định mức', true);

  await page.goto('/procurement/proposals' + scope);
  await page.getByRole('button', { name: 'Lập đề xuất' }).click();
  await expect(page.getByRole('heading', { name: 'Lập đề xuất vật tư', exact: true })).toBeVisible();
  await page.getByLabel('Tên kỹ sư').fill('Kỹ sư E2E');
  await page.getByLabel('Số ĐT kỹ sư').fill('0912345678');
  await page.getByLabel('Địa chỉ giao hàng').fill('Địa chỉ giao E2E');
  await pick(page, 'Vật tư 1', /E2E-M01/);
  await page.getByLabel('Số lượng 1').fill('2');
  await clickWrite(page, 'Lưu đề xuất nháp', '/proposals');
  await expect(page.getByRole('dialog', { name: 'Đề xuất mới' })).toBeVisible();
  await expect(page.getByRole('dialog', { name: 'Đề xuất mới' })).toContainText('Kỹ sư E2E');
  await expect(page.getByRole('dialog', { name: 'Đề xuất mới' })).toContainText('0912345678');
  await expect(page.getByRole('dialog', { name: 'Đề xuất mới' })).toContainText('Địa chỉ giao E2E');
  await page.getByRole('link', { name: 'Mở trang đầy đủ để in hoặc xuất' }).click();
  await expect(page).toHaveURL(/\/procurement\/proposals\/[^?]+/);
  const proposalExport = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Xuất đề xuất' }).click();
  expect((await proposalExport).suggestedFilename()).toBe('Chi tiet de xuat.xlsx');
  const proposal = new URL(page.url()).pathname;
  async function submitProposal(uploadSignature = false) {
    await pick(page, 'Kiểm soát viên', 'Synthetic Procurement');
    await pick(page, 'Chỉ huy trưởng', 'Synthetic Procurement');
    await pick(page, 'Giám đốc', 'Synthetic Procurement');
    if (uploadSignature) {
      const signature = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO0l8m0AAAAASUVORK5CYII=', 'base64');
      await page.getByLabel('Ảnh chữ ký').setInputFiles({ name: 'Chu ky synthetic.png', mimeType: 'image/png', buffer: signature });
      await page.getByRole('button', { name: 'Tải tệp lên', exact: true }).click();
      await expect(page.getByRole('combobox', { name: /Chữ ký người trình/ })).toContainText('Chu ky synthetic.png');
    } else {
      await pick(page, 'Chữ ký người trình', 'synthetic.pdf');
    }
    await clickWrite(page, 'Trình ký đề xuất', /\/proposals\/.*\/submit$/);
  }
  await submitProposal();
  await sign(review, 'Đề xuất mua hàng', false);
  await page.reload();
  await page.getByRole('button', { name: 'Sửa đề xuất' }).click();
  await page.getByLabel('Ghi chú đề xuất').fill('Đã bổ sung căn cứ');
  await clickWrite(page, 'Lưu phiên bản nháp', '/draft');
  await submitProposal(true);
  await sign(review, 'Đề xuất mua hàng', true);
  await sign(lead, 'Đề xuất mua hàng', true);
  await sign(director, 'Đề xuất mua hàng', true);
  await page.reload();
  await expect(page.getByRole('img', { name: 'Chữ ký Người trình' })).toBeVisible();
  await expect.poll(async () => page.getByRole('img', { name: 'Chữ ký Người trình' }).evaluate(image => (image as HTMLImageElement).naturalWidth)).toBe(1);

  await page.goto('/procurement/suppliers' + scope);
  await page.getByRole('button', { name: 'Thêm nhà cung cấp', exact: true }).click();
  await page.getByLabel('Tên nhà cung cấp').fill('NCC Kiểm thử');
  await page.getByLabel('Tên pháp lý').fill('NCC Kiểm thử pháp lý');
  await page.getByRole('dialog', { name: 'Nhà cung cấp mới' }).getByLabel('Mã số thuế', { exact: true }).fill('E2E-TAX');
  await page.getByLabel('Số tài khoản').fill('E2E-SYNTHETIC');
  await page.getByLabel('Ngân hàng', { exact: true }).fill('Ngân hàng mẫu');
  await clickWrite(page, 'Thêm nhà cung cấp', '/suppliers');

  await page.goto(proposal + scope + '&view=control&tab=overview');
  await expect(page.getByRole('columnheader', { name: 'Chênh lệch', exact: true })).toHaveCount(0);
  await page.getByRole('button', { name: 'Xem thêm cột', exact: true }).click();
  await expect(page.getByRole('columnheader', { name: 'Chênh lệch', exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Thu gọn cột', exact: true }).click();
  await page.getByRole('button', { name: 'Tích tất cả đang lọc' }).click();
  await expect(page.getByRole('checkbox', { name: 'Chọn Vật tư kiểm thử' })).toBeChecked();
  await page.getByRole('button', { name: 'Bỏ chọn', exact: true }).click();
  await expect(page.getByRole('checkbox', { name: 'Chọn Vật tư kiểm thử' })).not.toBeChecked();
  await page.getByRole('checkbox', { name: 'Chọn Vật tư kiểm thử' }).check();
  await page.getByRole('button', { name: 'Tạo bảng so sánh NCC từ dòng đã chọn' }).click();
  const quoteEditor = page.getByRole('main');
  await expect(quoteEditor.getByRole('heading', { name: 'Lập bảng so sánh nhà cung cấp' })).toBeVisible();
  await expect(page).toHaveURL(/quoteEditor=new/);
  await expect(quoteEditor.getByRole('combobox', { name: /^Nhà cung cấp [123]$/ })).toHaveCount(3);
  await expect(quoteEditor.getByRole('columnheader', { name: 'Giá LS thấp nhất' })).toBeVisible();
  await expect(quoteEditor.getByRole('columnheader', { name: 'Mã và tên vật tư' })).toHaveCSS('position', 'sticky');
  await quoteEditor.getByRole('combobox', { name: 'Nhà cung cấp 1' }).fill('NCC Kiểm thử');
  await page.getByRole('option', { name: 'NCC Kiểm thử', exact: true }).click();
  await quoteEditor.getByLabel('Tên bảng so sánh').fill('Bảng kiểm thử');
  await quoteEditor.getByLabel('Thời gian giao hàng · NCC Kiểm thử').fill('Năm ngày');
  await quoteEditor.getByLabel('Điều kiện thanh toán · NCC Kiểm thử').fill('Sau giao nhận');
  await quoteEditor.getByLabel('Thời gian bảo hành · NCC Kiểm thử').fill('Mười hai tháng');
  await quoteEditor.getByLabel('Lý do chọn NCC / Ghi chú trình ký').fill('Mẫu so sánh E2E');
  const unitPrice = quoteEditor.getByLabel('Đơn giá · Vật tư kiểm thử · phương án 1');
  await unitPrice.pressSequentially('1003,25');
  await expect(unitPrice).toHaveValue('1.003,25');
  await unitPrice.fill('=2.006,5/2');
  await unitPrice.press('Enter');
  await expect(unitPrice).toHaveValue('1.003,25');
  await unitPrice.focus();
  await unitPrice.press('Tab');
  await expect(quoteEditor.getByLabel('VAT % · Vật tư kiểm thử · phương án 1')).toBeFocused();
  await clickWrite(page, 'Lưu nháp', '/evaluations');
  await expect(page).toHaveURL(/quoteEditor=edit/);
  await expect(quoteEditor.getByLabel('Lý do chọn NCC / Ghi chú trình ký')).toHaveValue('Mẫu so sánh E2E');
  await expect(quoteEditor.getByRole('combobox', { name: /^Nhà cung cấp [123]$/ })).toHaveCount(1);
  await quoteEditor.getByRole('button', { name: 'Trình ký', exact: true }).click();
  await pick(page, 'Người duyệt báo giá', 'Synthetic Procurement');
  await clickWrite(page, 'Trình ký giá', /\/evaluations\/.*\/submit$/);
  await expect(page.getByText('Mẫu so sánh E2E', { exact: true })).toBeVisible();
  const quoteExport = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Xuất Excel', exact: true }).click();
  expect((await quoteExport).suggestedFilename()).toBe('Bang so sanh gia.xlsx');
  const quotePdf = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Xuất PDF', exact: true }).click();
  expect((await quotePdf).suggestedFilename()).toMatch(/^Bang so sanh gia.*\.pdf$/);
  await expect(page.getByRole('button', { name: 'In bảng so sánh', exact: true })).toBeEnabled();
  await page.getByRole('link', { name: 'Mở hồ sơ ký duyệt' }).click();
  await expect(page.getByRole('heading', { name: 'Ký duyệt', exact: true })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Ký duyệt', exact: true })).toHaveCount(0);
  await sign(review, 'NCC: NCC Kiểm thử', true);
  await page.goto('/procurement/approvals' + scope + '&approvalTab=submitted');
  await pick(page, 'Nhà cung cấp', 'NCC Kiểm thử');
  await page.getByRole('button', { name: /^Xem bước ký.*NCC: NCC Kiểm thử/ }).filter({ hasText: 'Bảng duyệt giá' }).first().click();
  const sheetFile = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Tải phiếu PDF' }).click();
  const sheet = await sheetFile;
  expect(sheet.suggestedFilename()).toMatch(/NCC Kiểm thử.*\.pdf$/);
  expect(readFileSync(await sheet.path()).subarray(0, 5).toString()).toBe('%PDF-');

  await page.goto(proposal + scope + '&view=control&tab=overview');
  await expect(page.getByRole('table', { name: 'Tiến độ mua hàng theo dòng' })).toContainText('NCC Kiểm thử');
  await expect(page.getByRole('table', { name: 'Tiến độ mua hàng theo dòng' })).toContainText('1.003,25');
  await page.goto(proposal + scope + '&tab=tracking');
  await pick(page, 'Dòng vật tư theo dõi', 'Vật tư kiểm thử');
  const today = new Date(Date.now() - 86400000).toISOString().slice(0, 10);
  await page.getByLabel('Ngày đặt', { exact: true }).fill(today);
  await clickWrite(page, 'Lưu mốc đặt hàng', '/order');
  await expect(page.getByRole('table', { name: 'Tiến độ dòng vật tư' })).toContainText(today.split('-').reverse().join('/'));
  await page.getByLabel('Ngày thực giao').fill(today);
  await clickWrite(page, 'Ghi nhận đã giao', '/delivery');
  const receipt = page.getByRole('region', { name: 'Xác nhận đã nhận hàng' });
  await receipt.getByRole('checkbox', { name: 'Vật tư kiểm thử' }).check();
  await pick(page, 'Tham chiếu biên bản nhận', 'synthetic.pdf');
  await page.getByRole('button', { name: 'Nhận hàng', exact: true }).click();
  await clickWrite(page, 'Xác nhận nhận hàng', '/receipts');
  await expect(page.getByRole('table', { name: 'Tiến độ dòng vật tư' })).toContainText('Đã nhận');
  await page.getByRole('tab', { name: 'So sánh nhà cung cấp' }).click();
  await pick(page, 'Bảng so sánh', /phiên bản 1/i);
  await pick(page, 'Chất lượng', '5/5');
  await pick(page, 'Tiến độ giao', '4/5');
  await page.getByRole('button', { name: 'Lưu đánh giá nhà cung cấp', exact: true }).click();
  const refreshedComparison = page.waitForResponse(response => response.request().method() === 'GET'
    && /\/evaluation-revisions\/[^/]+\/comparison$/.test(new URL(response.url()).pathname));
  await clickWrite(page, 'Xác nhận lưu đánh giá nhà cung cấp', '/rating');
  expect((await refreshedComparison).status()).toBe(200);
  await expect(page.getByText(/Chất lượng 5\/5/)).toBeVisible();

  await page.goto('/procurement/inventory' + scope);
  await page.getByRole('button', { name: 'Mở sổ vật tư' }).click();
  await pick(page, 'Vật tư trong kho', /E2E-M01/);
  await page.getByLabel('Số lượng ghi kho').fill('8');
  await clickWrite(page, 'Ghi bút toán kho', '/inventory/movements');
  await expect(page.getByRole('alert').filter({ hasText: /Còn tồn 10/ })).toBeVisible();
  await page.getByLabel('Ngưỡng tồn thấp').fill('3');
  await clickWrite(page, 'Lưu ngưỡng và hạn đặt', /\/inventory-policy\//);
  await page.getByRole('button', { name: 'Đóng chi tiết' }).click();
  await page.getByRole('link', { name: 'Kiểm kê kho', exact: true }).click();
  const materialRow = page.getByRole('table', { name: 'Danh sách kiểm kê' }).getByRole('row').filter({ hasText: 'E2E-M01' });
  await materialRow.getByRole('button', { name: 'Nhập số thực tế' }).click();
  await page.getByLabel('Số lượng thực tế').fill('9');
  await pick(page, 'Tình trạng', 'Còn tốt, dùng được');
  await pick(page, 'Đề xuất xử lý', 'Thu hồi về kho');
  await clickWrite(page, 'Lưu kiểm kê', /\/stocktake\/lines\//);
  await expect(materialRow).toContainText('9');
  await expect(page.getByRole('button', { name: 'Gửi duyệt kiểm kê', exact: true })).toBeDisabled();
  await materialRow.getByRole('button', { name: 'Ảnh kiểm kê' }).click();
  const photos = page.getByRole('dialog', { name: 'Ảnh kiểm kê' });
  await photos.getByLabel('Ảnh kiểm kê', { exact: true }).setInputFiles({
    name: 'anh-kiem-ke.png', mimeType: 'image/png',
    buffer: Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+bRvoAAAAASUVORK5CYII=', 'base64'),
  });
  await clickWrite(page, 'Tải tệp lên', /\/documents\/stocktake\/.*\/content$/);
  await expect(photos).toContainText('anh-kiem-ke.png');
  await page.getByRole('button', { name: 'Đóng chi tiết' }).click();
  await expect(materialRow.getByRole('button', { name: 'Ảnh (1)' })).toBeVisible();
  await page.getByRole('button', { name: 'Gửi duyệt kiểm kê', exact: true }).click();
  await clickWrite(page, 'Xác nhận gửi duyệt kiểm kê', '/stocktake/submit');
  await expect(page.getByRole('button', { name: 'Duyệt và ký', exact: true })).toHaveCount(0);
  await lead.goto('/procurement/inventory' + scope + '&view=stocktake');
  await pick(lead, 'Chữ ký của tôi', 'synthetic.pdf');
  await lead.getByRole('button', { name: 'Duyệt và ký', exact: true }).click();
  await clickWrite(lead, 'Xác nhận duyệt và ký', '/stocktake/decision');
  await expect(lead.getByRole('button', { name: 'Xem / in biên bản kiểm kê' })).toBeVisible();
  await page.getByRole('link', { name: 'Vật tư công trình', exact: true }).click();
  await page.getByRole('button', { name: 'Mở sổ vật tư' }).click();
  await pick(page, 'Vật tư trong kho', /E2E-M01/);
  await expect(page.getByRole('alert').filter({ hasText: /Còn tồn 10/ })).toBeVisible();
  await page.getByRole('button', { name: 'Đóng chi tiết' }).click();
  await page.getByLabel('Kết quả kiểm tra').fill('Đúng quy cách');
  await clickWrite(page, 'Lưu biên bản kiểm tra', '/inspections');
  await expect(page.getByRole('table', { name: 'Lịch sử kiểm tra' })).toContainText('Đúng quy cách');

  await page.goto('/procurement/payments' + scope);
  await page.getByRole('button', { name: 'Lập đề nghị thanh toán' }).click();
  await pick(page, 'Khoản công nợ 1', /NCC Kiểm thử/);
  await page.getByLabel('Số tiền đề nghị').fill('500');
  await pick(page, 'Người duyệt đề nghị', 'Synthetic Procurement');
  await clickWrite(page, 'Trình ký đề nghị thanh toán', '/payment-requests');
  await sign(director, 'Đề nghị thanh toán', true);
  await page.reload();
  await page.getByRole('button', { name: 'Ghi chi phiếu đã duyệt', exact: true }).click();
  await clickWrite(page, 'Xác nhận ghi chi phiếu đã duyệt', '/post');
  await expect(page.getByText('Đã ghi chi', { exact: true }).first()).toBeVisible();
  await page.goto('/procurement/suppliers' + scope);
  await page.getByRole('row').filter({ hasText: 'NCC Kiểm thử' }).getByRole('button', { name: 'Xem hồ sơ' }).click();
  await page.getByRole('tab', { name: 'Đánh giá' }).click();
  await expect(page.getByRole('table', { name: 'Đánh giá nhà cung cấp' })).toContainText('5');
  await page.getByRole('tab', { name: 'Giao dịch và công nợ' }).click();
  await page.getByRole('button', { name: 'Xem giá mua' }).click();
  await expect(page.getByRole('table', { name: 'Chi tiết giá mua' })).toContainText('Vật tư kiểm thử');

  await page.goto('/procurement/reports' + scope);
  await page.getByRole('group', { name: 'Lọc theo tiến độ' }).getByRole('button', { name: /^Hoàn thành/ }).click();
  await expect(page.getByRole('table', { name: 'Tiến độ đơn mua' })).toContainText('Hoàn thành');
  await expect(page.getByRole('table', { name: 'Chỉ số thời gian ký' })).toContainText('Synthetic Procurement');
  await expect(page.getByRole('region', { name: 'Thưởng đơn hàng hoàn thành' })).toContainText('1 đơn hoàn thành');
  const downloaded = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Xuất Excel', exact: true }).click();
  expect((await downloaded).suggestedFilename()).toBe('Danh sach de xuat.xlsx');
  await page.goto('/procurement/construction-report' + scope);
  const constructionDownload = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Xuất Excel', exact: true }).click();
  expect((await constructionDownload).suggestedFilename()).toBe('Bao cao thi cong.xlsx');
  await page.goto('/procurement/reports' + scope + '&view=prices');
  await expect(page.getByRole('table', { name: 'Giá theo vật tư' })).toContainText('NCC Kiểm thử');
  await page.getByRole('button', { name: 'E2E-M01' }).click();
  const priceHistory = page.getByRole('dialog', { name: 'E2E-M01' });
  await expect(priceHistory.getByRole('table', { name: 'Lịch sử giá' })).toContainText('NCC Kiểm thử');
  await page.keyboard.press('Escape');
  await page.goto('/procurement/projects?view=access');
  await expect(page.getByRole('table', { name: 'Ma trận phân quyền' })).toContainText(fixture.projectCode);
  await expect(priceHistory).toHaveCount(0);
  await page.goto('/procurement/projects' + scope + '&view=norm-request');
  await expect(page.getByRole('table', { name: 'Hồ sơ định mức' })).toContainText('Đang áp dụng');
  await page.getByRole('button', { name: 'Phiên bản 1', exact: true }).click();
  await expect(page.getByRole('dialog').getByRole('treegrid', { name: 'Vật tư' })).toContainText('E2E-M01');
  await page.keyboard.press('Escape');
  await page.goto('/procurement/timeline' + scope);
  await page.getByRole('tab', { name: 'Quy trình ký duyệt' }).click();
  await expect(page.getByRole('combobox', { name: /^Trạng thái ký/ })).toContainText('Đang trình ký');
  await page.getByRole('tab', { name: 'Tiến độ mua hàng' }).click();
  await page.getByRole('tab', { name: 'Đã nhận đủ hàng', exact: true }).click();
  await expect(page.getByRole('table', { name: 'Đề xuất theo công đoạn' })).toContainText('Đã nhận đủ hàng');

  const outside = await browser.newPage();
  await login(outside, fixture.outside);
  await outside.goto(proposal + '?project=' + fixture.outsideProjectId);
  await expect(outside.getByRole('alert')).toContainText(/phạm vi|quyền nghiệp vụ/);
  const target = proposal.replace('/procurement', base) + '/revisions';
  expect((await outside.request.get(target)).status()).toBe(404);
  expect((await outside.request.get(base + '/projects/' + fixture.projectId + '/inspections')).status()).toBe(404);
  expect((await outside.request.get(base + '/projects/' + fixture.projectId + '/stocktake')).status()).toBe(404);
  expect((await browser.newPage().then(anonymous => anonymous.request.get(base + '/workspace'))).status()).toBe(401);
  await Promise.all([outside.close(), review.close(), lead.close(), director.close()]);
});

test('mobile opens the scoped Procurement navigation and registers', async ({ page }, info) => {
  test.skip(info.project.name !== 'mobile');
  await login(page, fixture.author);
  await page.getByRole('link', { name: /Kiểm soát mua hàng/ }).click();
  await expect(page.getByRole('heading', { name: 'Tổng quan', exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Mở điều hướng' }).click();
  await page.getByRole('link', { name: 'Dự án triển khai', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Dự án triển khai', exact: true })).toBeVisible();
  const projectRow = page.getByRole('table', { name: 'Dự án triển khai' }).getByRole('row').filter({ hasText: fixture.projectCode });
  const project = projectRow.getByRole('button');
  await projectRow.getByRole('cell').first().tap();
  const drawer = page.getByRole('dialog');
  await expect(drawer).toBeVisible();
  await expect(drawer.getByText('Loại dự án', { exact: true })).toBeVisible();
  await expect.poll(() => drawer.evaluate(dialog => Math.abs(dialog.getBoundingClientRect().width - window.innerWidth))).toBeLessThan(1);
  await drawer.getByRole('button', { name: 'Đóng chi tiết' }).click();
  await expect(drawer).toHaveCount(0);
  await expect(project).toBeFocused();
  await pick(page, 'Dự án', new RegExp(fixture.projectCode));
  await page.getByRole('button', { name: 'Mở điều hướng' }).click();
  await page.getByRole('link', { name: 'Thư viện mã hạng mục', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Thư viện mã hạng mục', level: 1 })).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1)).toBe(true);
  await page.getByRole('button', { name: 'Mở điều hướng' }).click();
  await page.getByRole('link', { name: 'Dự án triển khai', exact: true }).click();
  const warehouseCode = page.getByLabel('Mã kho');
  const warehouseName = page.getByLabel('Tên kho');
  await expect(warehouseCode).toBeVisible();
  await expect(warehouseName).toBeVisible();
  const codeBounds = (await warehouseCode.boundingBox())!;
  const nameBounds = (await warehouseName.boundingBox())!;
  expect(nameBounds.y - (codeBounds.y + codeBounds.height)).toBeGreaterThanOrEqual(12);
  await page.getByLabel('Mã kho').fill('KHO-MOBILE');
  await page.getByLabel('Tên kho').fill('Kho tạo trên điện thoại');
  await clickWrite(page, 'Thêm kho', '/warehouses');
  await expect(page.getByRole('table', { name: 'Kho công trình' })).toContainText('Kho tạo trên điện thoại');
});

test('desktop previews a signature in approvals before signing', async ({ page }, info) => {
  test.skip(info.project.name !== 'desktop');
  await login(page, fixture.controller);
  await page.goto('/procurement/approvals' + scope + '&round=' + fixture.signingRound);
  await page.getByRole('button', { name: 'Ký duyệt', exact: true }).click();
  const signature = page.getByRole('dialog', { name: 'Ký duyệt hồ sơ' });
  await signature.getByText('Tải chữ ký cá nhân', { exact: true }).click();
  const bytes = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO0l8m0AAAAASUVORK5CYII=', 'base64');
  await signature.getByLabel('Ảnh chữ ký').setInputFiles({ name: 'Chu-ky-ky-duyet.png', mimeType: 'image/png', buffer: bytes });
  const local = signature.getByRole('img', { name: 'Ảnh chữ ký đã chọn' });
  await expect.poll(() => local.evaluate(img => (img as HTMLImageElement).naturalWidth)).toBe(1);
  await clickWrite(page, 'Tải tệp lên', /\/my-signatures\/.*\/content$/);
  const preview = signature.getByRole('img', { name: 'Chữ ký của tôi · Chu-ky-ky-duyet.png' });
  await expect.poll(() => preview.evaluate(img => (img as HTMLImageElement).naturalWidth)).toBe(1);
  await expect(signature.getByRole('combobox', { name: /Chữ ký của tôi/ })).toContainText('Chu-ky-ky-duyet.png');
  await page.reload();
  await page.getByRole('button', { name: 'Ký duyệt', exact: true }).click();
  await expect.poll(() => preview.evaluate(img => (img as HTMLImageElement).naturalWidth)).toBe(1);
});

test('desktop uploads and downloads private document bytes in the ERP and denies a foreign account', async ({ page, browser }, info) => {
  test.skip(info.project.name !== 'desktop');
  await login(page, fixture.author);
  const dossier = '/procurement/proposals/' + fixture.documentProposal;
  await page.goto(dossier + scope + '&revision=' + fixture.documentRevision);
  const documents = page.getByRole('region', { name: 'Chứng từ đề xuất' });
  const bytes = Buffer.from('%PDF-1.4\nSynthetic Procurement browser\n%%EOF', 'utf8');
  await documents.getByLabel('Tệp chứng từ').setInputFiles({ name: 'De xuat synthetic.pdf', mimeType: 'application/pdf', buffer: bytes });
  await clickWrite(page, 'Tải tệp lên', /\/documents\/proposal\/.*\/content$/);
  const row = documents.getByRole('row').filter({ hasText: 'De xuat synthetic.pdf' });
  await expect(row).toContainText('Sẵn sàng');
  const download = page.waitForEvent('download');
  const response = page.waitForResponse(value => new URL(value.url()).pathname.includes('/documents/proposal/')
    && new URL(value.url()).pathname.endsWith('/content') && value.request().method() === 'GET');
  await row.getByRole('button', { name: 'Tải về', exact: true }).click();
  const content = await response;
  expect(await content.body()).toEqual(bytes);
  expect((await download).suggestedFilename()).toBe('De xuat synthetic.pdf');
  await row.getByRole('button', { name: 'Xem trước De xuat synthetic.pdf' }).click();
  const pdf = page.getByRole('dialog', { name: 'De xuat synthetic.pdf' });
  await expect(pdf.locator('iframe')).toHaveAttribute('src', /^blob:/);
  await pdf.getByRole('button', { name: 'Đóng xem trước' }).click();
  await expect(pdf).toHaveCount(0);
  const photo = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO0l8m0AAAAASUVORK5CYII=', 'base64');
  await documents.getByLabel('Tệp chứng từ').setInputFiles({ name: 'Anh-de-xuat.png', mimeType: 'image/png', buffer: photo });
  const local = documents.getByRole('img', { name: 'Tệp chứng từ đã chọn' });
  await expect.poll(() => local.evaluate(img => (img as HTMLImageElement).naturalWidth)).toBe(1);
  await clickWrite(page, 'Tải tệp lên', /\/documents\/proposal\/.*\/content$/);
  const thumbnail = documents.getByRole('img', { name: 'Anh-de-xuat.png' });
  await expect(thumbnail).toBeVisible();
  await expect.poll(() => thumbnail.evaluate(img => (img as HTMLImageElement).naturalWidth)).toBe(1);
  await documents.getByRole('button', { name: 'Phóng to Anh-de-xuat.png' }).click();
  const enlarged = page.getByRole('dialog', { name: 'Anh-de-xuat.png' });
  await expect(enlarged.getByRole('img', { name: 'Anh-de-xuat.png' })).toBeVisible();
  await enlarged.getByRole('button', { name: 'Đóng ảnh' }).click();
  await page.goto('/procurement/documents' + scope);
  await page.getByRole('tab', { name: 'Kho chứng từ' }).click();
  const register = page.getByRole('table', { name: 'Chứng từ mua hàng' });
  await expect(register.getByRole('link', { name: 'De xuat synthetic.pdf' })).toBeVisible();
  const photoRow = register.getByRole('row').filter({ hasText: 'Anh-de-xuat.png' });
  await photoRow.getByRole('button', { name: 'Xem tệp' }).click();
  const largePreview = page.getByRole('dialog', { name: 'Anh-de-xuat.png' }).getByRole('img', { name: 'Anh-de-xuat.png' });
  await expect.poll(() => largePreview.evaluate(img => (img as HTMLImageElement).naturalWidth)).toBe(1);
  await page.getByRole('dialog', { name: 'Anh-de-xuat.png' }).getByRole('button', { name: 'Đóng chi tiết' }).click();
  await expect(register.getByText('Chu ky synthetic.png', { exact: true })).toHaveCount(0);
  const fileRow = register.getByRole('row').filter({ hasText: 'De xuat synthetic.pdf' });
  await fileRow.getByRole('cell', { name: /^\d+ B$/ }).click();
  const fileDetails = page.getByRole('dialog', { name: 'De xuat synthetic.pdf' });
  await expect(fileDetails.getByRole('button', { name: 'Tải về', exact: true })).toBeVisible();
  await fileDetails.getByRole('button', { name: 'Đóng chi tiết' }).click();
  await fileRow.getByRole('cell').nth(2).getByRole('button').click();
  await expect(page.getByRole('dialog')).toBeVisible();
  await expect(fileDetails).toHaveCount(0);
  await page.goto('/procurement/signatures');
  await expect(page.getByRole('combobox', { name: 'Dự án', exact: true })).toHaveCount(0);
  const canvas = page.locator('canvas[aria-label="Vùng vẽ chữ ký"]');
  await expect(canvas).toBeVisible();
  const bounds = (await canvas.boundingBox())!;
  await page.mouse.move(bounds.x + 15, bounds.y + 15);
  await page.mouse.down();
  await page.mouse.move(bounds.x + 65, bounds.y + 36, { steps: 4 });
  await page.mouse.up();
  await page.getByRole('button', { name: 'Xem trước chữ ký' }).click();
  await clickWrite(page, 'Lưu chữ ký đã vẽ', /\/my-signatures\/.*\/content$/);
  await expect(page.getByRole('row').filter({ hasText: 'Chu-ky.png' })).toContainText('Sẵn sàng');
  await page.goto('/procurement/signatures?project=' + fixture.outsideProjectId);
  await expect(page.getByRole('img', { name: 'Chữ ký của tôi' })).toBeVisible();
  const outside = await browser.newPage();
  await login(outside, fixture.outside);
  const workspace = outside.waitForResponse(response => new URL(response.url()).pathname === base + '/workspace');
  await outside.goto(dossier + '?project=' + fixture.outsideProjectId);
  expect((await workspace).status()).toBe(200);
  await expect(outside.getByRole('alert')).toContainText(/phạm vi|quyền nghiệp vụ/);
  expect((await outside.request.get(content.url())).status()).toBe(404);
  expect((await outside.request.get(base + '/documents/order-register?projectId=' + fixture.projectId)).status()).toBe(403);
  await outside.close();
});

test('supplier order gets a code, papers, a handover and confirmations', async ({ page }, info) => {
  test.skip(info.project.name !== 'desktop');
  await login(page, fixture.author);
  await page.goto('/procurement/documents' + scope + '&documentsTab=orders');
  const orders = page.getByRole('table', { name: 'Tổng hợp đơn hàng' });
  await orders.getByRole('button', { name: /^QA-QUOTE-desktop/ }).click();
  const drawer = page.getByRole('dialog', { name: /NCC bảng giá kiểm thử/i });
  const tick = async (name: string, path: RegExp) => {
    const saved = page.waitForResponse(response => path.test(new URL(response.url()).pathname) && response.request().method() !== 'GET');
    await drawer.getByRole('checkbox', { name, exact: true }).click();
    expect((await saved).status()).toBe(200);
  };
  const tab = (name: string) => page.getByRole('tablist', { name: 'Kiểm soát chứng từ' }).getByRole('tab', { name }).click();
  await drawer.getByRole('tab', { name: 'Thông tin đơn' }).click();
  await drawer.getByLabel('Số lệnh').fill('901');
  await clickWrite(page, 'Lưu số lệnh', /\/order-number$/);
  await expect(page.getByRole('dialog', { name: /^901/ })).toBeVisible();
  await page.screenshot({ path: info.outputPath('order-info.png') });
  await drawer.getByRole('tab', { name: 'Chứng từ' }).click();
  await expect(drawer.getByText('Còn thiếu', { exact: false }).first()).toBeVisible();
  await drawer.getByRole('button', { name: 'Chi tiết Hồ sơ chất lượng (CO, CQ)' }).click();
  await tick('Cần Hồ sơ chất lượng (CO, CQ)', /\/needs$/);
  await expect(drawer.getByRole('checkbox', { name: 'Cần Hồ sơ chất lượng (CO, CQ)' })).toBeChecked();
  await tick('Đã có Hợp đồng', /\/documents$/);
  await expect(drawer.getByRole('checkbox', { name: 'Đã có Hợp đồng' })).toBeChecked();
  await tick('Đã có Hợp đồng', /\/remove$/);
  await expect(drawer.getByRole('checkbox', { name: 'Đã có Hợp đồng' })).not.toBeChecked();
  await tick('Đã có Hóa đơn GTGT', /\/documents$/);
  await tick('Đã có Hồ sơ chất lượng (CO, CQ)', /\/documents$/);
  await drawer.getByLabel('Số chứng từ').fill('CQ-QA-01');
  await clickWrite(page, 'Lưu thông tin chứng từ', /\/documents\/[^/]+$/);
  const sent = page.waitForResponse(response => /\/documents\/order\/.*\/content$/.test(new URL(response.url()).pathname) && response.request().method() === 'PUT');
  await drawer.getByLabel('Tệp chứng từ', { exact: true }).setInputFiles({ name: 'CQ synthetic.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF-1.4\nSynthetic CQ\n%%EOF', 'utf8') });
  expect((await sent).status()).toBe(200);
  await expect(drawer.getByText('CQ-QA-01 · 1 tệp')).toBeVisible();
  await expect(drawer.getByText('Kế toán nhận thông báo:', { exact: false })).toBeVisible();
  await drawer.getByRole('button', { name: 'Đóng Hồ sơ chất lượng (CO, CQ)' }).scrollIntoViewIfNeeded();
  await page.screenshot({ path: info.outputPath('paper-details.png') });
  await drawer.getByRole('button', { name: 'Đóng Hồ sơ chất lượng (CO, CQ)' }).click();
  // The list says whose turn it is and offers the step on the row.
  await drawer.getByRole('button', { name: 'Đóng chi tiết' }).click();
  const row = orders.getByRole('row').filter({ hasText: 'NCC bảng giá kiểm thử' }).filter({ hasText: '901' });
  await expect(row.getByText('Chờ mua hàng bàn giao', { exact: true })).toHaveCount(2);
  await page.screenshot({ path: info.outputPath('orders-handover.png') });
  await row.getByRole('button', { name: 'Bàn giao 2 chứng từ' }).click();
  const step = page.getByRole('dialog', { name: /^Bàn giao chứng từ/ });
  await expect(step.getByText('CQ-QA-01', { exact: false })).toBeVisible();
  await page.screenshot({ path: info.outputPath('handover-dialog.png') });
  const handed = page.waitForResponse(response => /\/supplier-orders\/handover$/.test(new URL(response.url()).pathname));
  await step.getByRole('button', { name: 'Bàn giao 2 chứng từ' }).click();
  expect((await handed).status()).toBe(200);
  await expect(step).toHaveCount(0);
  await expect(row.getByText('Chờ kế toán xác nhận', { exact: true })).toBeVisible();
  await expect(row.getByText('Chờ admin xác nhận', { exact: true })).toBeVisible();
  await page.screenshot({ path: info.outputPath('orders-confirm.png') });
  await orders.getByRole('button', { name: /^901/ }).click();
  await expect(drawer.getByRole('checkbox', { name: 'Đã có Hóa đơn GTGT' })).toBeDisabled();
  await expect(page.getByLabel('2 chứng từ chờ bạn xác nhận')).toHaveCount(1);
  await drawer.getByRole('tab', { name: /^Lịch sử/ }).click();
  const history = drawer.getByRole('list', { name: 'Lịch sử đơn hàng' });
  await expect(history.getByText(/^Bàn giao:/)).toHaveCount(2);
  await expect(history.getByText('Bỏ tích đã có: Hợp đồng')).toBeVisible();
  await drawer.getByRole('button', { name: 'Hồ sơ chất lượng (CO, CQ)' }).click();
  await expect(history.getByText(/Hóa đơn/)).toHaveCount(0);
  await drawer.getByRole('button', { name: 'Đóng chi tiết' }).click();
  await row.getByRole('button', { name: 'Xác nhận 2 chứng từ' }).click();
  await clickWrite(page, 'Kế toán xác nhận đã nhận 1 chứng từ', /\/supplier-orders\/decision$/);
  await row.getByRole('checkbox').check();
  await clickWrite(page, 'Admin xác nhận đã nhận 1 chứng từ', /\/supplier-orders\/decision$/);
  await expect(row.getByText('Đã nhận', { exact: true })).toHaveCount(2);
  const download = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Xuất Excel' }).click();
  expect((await download).suggestedFilename()).toBe('Don hang va chung tu.xlsx');

  // The other screens show the same order with the same checklist and lead back to it.
  await tab('Theo dự án');
  await expect(page.getByRole('table', { name: 'Chứng từ theo dự án' }).getByRole('columnheader', { name: 'CO, CQ' })).toBeVisible();
  await page.getByRole('table', { name: 'Chứng từ theo dự án' }).getByRole('button', { name: 'Chi tiết' }).first().click();
  await expect(page.getByRole('dialog').getByRole('row').filter({ hasText: '901' })).toContainText('Hóa đơn: Đã có');
  await page.screenshot({ path: info.outputPath('coverage-project.png') });
  await page.getByRole('button', { name: 'Đóng chi tiết' }).click();
  await tab('Kho chứng từ');
  await expect(page.getByRole('table', { name: 'Chứng từ mua hàng' }).getByRole('row').filter({ hasText: 'CQ synthetic.pdf' })).toContainText('CQ-QA-01');
  await tab('Chứng từ còn thiếu');
  await page.getByRole('searchbox', { name: 'Tìm mã đơn, đề xuất hoặc NCC' }).fill('901');
  const lacking = page.getByRole('table', { name: 'Đơn hàng cần bổ sung chứng từ' }).getByRole('row').filter({ hasText: '901' });
  await expect(lacking).toContainText('Báo giá: Còn thiếu');
  await page.screenshot({ path: info.outputPath('coverage-missing.png') });
  await lacking.getByRole('link', { name: 'Mở bảng kiểm' }).click();
  await expect(page).toHaveURL(/order=/);
  // Choosing photos on the row is enough: a phone photo over 3 MB is made smaller, the paper is recorded, both files are attached.
  const large = Buffer.from(await page.evaluate(async () => {
    const canvas = document.createElement('canvas'); canvas.width = 1800; canvas.height = 1300;
    const context = canvas.getContext('2d')!; const image = context.createImageData(1800, 1300);
    for (let index = 0; index < image.data.length; index += 4) { image.data[index] = Math.random() * 255; image.data[index + 1] = Math.random() * 255; image.data[index + 2] = Math.random() * 255; image.data[index + 3] = 255; }
    context.putImageData(image, 0, 0);
    return canvas.toDataURL('image/png').split(',')[1];
  }), 'base64');
  expect(large.length).toBeGreaterThan(3 * 1024 * 1024);
  await drawer.getByLabel('Tải tệp Báo giá có dấu').setInputFiles([{ name: 'Bao gia lon.png', mimeType: 'image/png', buffer: large },
    { name: 'Bao gia.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF-1.4\nSynthetic quotation\n%%EOF', 'utf8') }]);
  await expect(drawer.getByText('2 tệp', { exact: true })).toBeVisible();
  await expect(drawer.getByRole('button', { name: /^Chụp ảnh/ }).first()).toBeHidden();
  await page.screenshot({ path: info.outputPath('checklist.png') });
  await page.setViewportSize({ width: 390, height: 844 });
  await drawer.getByRole('checkbox', { name: 'Đã có Hợp đồng', exact: true }).scrollIntoViewIfNeeded();
  expect(await drawer.evaluate(element => element.scrollWidth <= element.clientWidth + 1)).toBe(true);
  await page.screenshot({ path: info.outputPath('checklist-phone.png') });
  await page.setViewportSize({ width: 1280, height: 720 });
  await expect(drawer.getByRole('checkbox', { name: 'Đã có Báo giá có dấu' })).toBeChecked();
  await drawer.getByRole('tab', { name: 'Thông tin đơn' }).click();
  await drawer.getByRole('link').first().click();
  const linked = page.getByRole('table', { name: 'Đơn hàng của đề xuất' });
  await expect(linked).toContainText('Báo giá: Đã có');
  await page.screenshot({ path: info.outputPath('proposal-orders.png'), fullPage: true });
  await linked.getByRole('link', { name: 'Mở bảng kiểm' }).click();
  await expect(page.getByRole('dialog', { name: /^901/ })).toBeVisible();

  // Several orders can be told at once that they need no contract.
  await page.getByRole('button', { name: 'Đóng chi tiết' }).click();
  await row.getByRole('checkbox').check();
  await page.getByRole('combobox', { name: 'Các đơn đã chọn' }).click();
  await page.getByRole('option', { name: 'Không áp dụng' }).click();
  await page.screenshot({ path: info.outputPath('orders-bulk.png') });
  await clickWrite(page, 'Áp dụng cho 1 đơn', /\/supplier-orders\/needs$/);
  await expect(row).toContainText('Hợp đồng: Không áp dụng');

  // The director's view: the same order with five steps, opened first.
  await page.goto('/procurement/timeline' + scope);
  const steps = page.getByRole('table', { name: 'Tiến độ đơn hàng' });
  await expect(steps.getByRole('columnheader')).toHaveText(['Đơn hàng', /Hợp đồng/, /Thanh toán/, /Giao hàng/, /Kỹ sư nhận/, /CO\/CQ/]);
  expect(await steps.evaluate(table => table.scrollWidth <= table.parentElement!.clientWidth + 1)).toBe(true);
  await page.getByRole('button', { name: /^Chưa giao đủ/ }).click();
  await expect(steps.getByRole('row').filter({ hasText: '901' })).toBeVisible();
  await page.screenshot({ path: info.outputPath('order-timeline.png'), fullPage: true });
  await page.setViewportSize({ width: 1700, height: 960 });
  await page.screenshot({ path: info.outputPath('order-timeline-wide.png') });
  await page.setViewportSize({ width: 1280, height: 720 });
  await page.getByRole('button', { name: /^Chờ kỹ sư nhận/ }).click();
  await expect(page.getByRole('row').filter({ hasText: '901' })).toHaveCount(0);
  await page.getByRole('button', { name: /^Tất cả đơn hàng/ }).click();
  await steps.getByRole('button', { name: /^901/ }).click();
  await expect(page.getByRole('dialog', { name: /^901/ }).getByRole('list', { name: 'Tiến độ đơn hàng' })).toBeVisible();
});

test('opens company and business unit information from their rows', async ({ page }) => {
  await login(page, fixture.organizationAdmin);
  await page.goto('/procurement/companies');
  const companies = page.getByRole('table', { name: 'Công ty', exact: true });
  const companyCode = companies.getByText('P3-A', { exact: true });
  await companyCode.click();
  const company = page.getByRole('dialog', { name: 'Synthetic A', exact: true });
  await expect(company).toContainText('P3-A');
  const units = company.getByRole('table', { name: 'Đơn vị của công ty' });
  await units.getByText('MAIN', { exact: true }).click();
  const unit = page.getByRole('dialog', { name: 'Synthetic unit', exact: true });
  await expect(unit).toContainText('Synthetic A');
});
