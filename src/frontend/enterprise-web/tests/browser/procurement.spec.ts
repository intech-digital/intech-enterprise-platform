import { expect, test, type Page } from '@playwright/test';

interface Fixture {
  projectId: string; projectCode: string; outsideProjectId: string; author: string; controller: string; site: string; director: string;
  documentProposal: string; documentRevision: string;
  outside: string; password: string;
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

async function clickWrite(page: Page, button: string, path: string | RegExp, status = 200) {
  const match = page.waitForResponse(response => response.request().method() !== 'GET'
    && (typeof path === 'string' ? new URL(response.url()).pathname.endsWith(path) : path.test(response.url())));
  await page.getByRole('button', { name: button, exact: true }).click();
  const reply = await match;
  if (reply.status() !== status) expect(reply.status(), await reply.text()).toBe(status);
  await expect(page.locator('form[aria-busy="true"]')).toHaveCount(0);
  return reply;
}

async function sign(page: Page, label: string, approve: boolean) {
  await page.goto('/procurement/approvals' + scope);
  await expect(page).toHaveURL(/\/procurement\/approvals\?project=/);
  await expect(page.getByRole('heading', { name: 'Ký duyệt', exact: true })).toBeVisible();
  const row = page.getByRole('row').filter({ hasText: label });
  await expect(row, `Hàng đợi phải có bước ký ${label}`).toBeVisible();
  await row.getByRole('button', { name: 'Xem bước ký' }).click();
  if (approve) {
    await pick(page, 'Chữ ký của tôi', 'synthetic.pdf');
    await page.getByRole('button', { name: 'Ký duyệt hồ sơ', exact: true }).click();
    await clickWrite(page, 'Xác nhận ký duyệt hồ sơ', /\/decision$/);
  } else {
    await page.getByRole('button', { name: 'Từ chối', exact: true }).click();
    await page.getByLabel('Lý do từ chối').fill('Bổ sung căn cứ tổng hợp');
    await page.getByRole('button', { name: 'Gửi từ chối', exact: true }).click();
    await clickWrite(page, 'Xác nhận gửi từ chối', /\/decision$/);
  }
}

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
  await page.getByLabel('Tên vật tư').fill('Vật tư kiểm thử');
  await pick(page, 'Đơn vị tính', /EA/);
  await clickWrite(page, 'Thêm vật tư', '/materials');
  await page.getByRole('button', { name: 'E2E-M01', exact: true }).click();
  await expect(page.getByRole('dialog', { name: 'E2E-M01' })).toContainText('Mã thay thế');
  await page.keyboard.press('Escape');
  await page.goto('/procurement/projects' + scope + '&view=conventions');
  await page.getByLabel('Mã hạng mục đầu tiên').fill('QA');
  await page.getByLabel('Mã loại đầu tiên').fill('VT');
  await page.getByLabel('Mã xuất xứ đầu tiên').fill('VN');
  await clickWrite(page, 'Tạo phiên bản quy ước đầu tiên', '/configuration/code-conventions');
  await expect(page.getByRole('tab', { name: 'Hạng mục (1)', exact: true })).toBeVisible();
  await page.goto('/procurement/projects' + scope + '&view=code-request');
  await page.getByText('Dán nhiều dòng từ Excel hoặc bảng Word', { exact: true }).click();
  await page.getByLabel('Dữ liệu vật tư', { exact: true }).fill('QA\tVT\t16x0,58\t\tVN\tEA\tMã kiểm thử thứ nhất\nQA\tVT\t20\t\tVN\tEA\tMã kiểm thử thứ hai');
  await page.getByRole('button', { name: 'Kiểm tra lô mã' }).click();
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
  await pick(page, 'Vật tư 1', /E2E-M01/);
  await page.getByLabel('Số lượng 1').fill('10');
  await clickWrite(page, 'Lưu định mức', '/norms');
  await pick(page, 'Người ký định mức', 'Synthetic Procurement');
  await clickWrite(page, 'Trình ký định mức', /\/norms\/.*\/submit$/);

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
  await pick(page, 'Vật tư 1', /E2E-M01/);
  await page.getByLabel('Số lượng 1').fill('2');
  await clickWrite(page, 'Lưu đề xuất nháp', '/proposals');
  await expect(page.getByRole('dialog', { name: 'Đề xuất mới' })).toBeVisible();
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

  await page.goto(proposal + scope + '&tab=quote');
  await page.getByRole('button', { name: 'Lập bảng giá' }).click();
  await pick(page, 'Nhà cung cấp 1', 'NCC Kiểm thử');
  await page.getByLabel('Điều kiện giao hàng').fill('Năm ngày');
  await page.getByLabel('Điều kiện thanh toán').fill('Sau giao nhận');
  await page.getByLabel('Bảo hành').fill('Mười hai tháng');
  const unitPrice = page.getByLabel('Đơn giá · Vật tư kiểm thử');
  await unitPrice.pressSequentially('1003,25');
  await expect(unitPrice).toHaveValue('1.003,25');
  await clickWrite(page, 'Lưu bảng so sánh', '/evaluations');
  const quoteExport = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Xuất bảng so sánh' }).click();
  expect((await quoteExport).suggestedFilename()).toBe('Bang so sanh gia.xlsx');
  await pick(page, 'Người duyệt báo giá', 'Synthetic Procurement');
  await clickWrite(page, 'Trình ký giá', /\/evaluations\/.*\/submit$/);
  await sign(review, 'Bảng duyệt giá', true);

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
  await pick(page, 'Bảng so sánh', /phiên bản 1/);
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
  await page.getByRole('button', { name: 'Xem hồ sơ' }).click();
  await page.getByRole('tab', { name: 'Đánh giá' }).click();
  await expect(page.getByRole('table', { name: 'Đánh giá nhà cung cấp' })).toContainText('5');
  await page.getByRole('tab', { name: 'Giao dịch và công nợ' }).click();
  await page.getByRole('button', { name: 'Xem giá mua' }).click();
  await expect(page.getByRole('table', { name: 'Chi tiết giá mua' })).toContainText('Vật tư kiểm thử');

  await page.goto('/procurement/reports' + scope);
  await pick(page, 'Tiến độ', 'Hoàn thành');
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
  await expect(page.getByRole('dialog').getByRole('table', { name: 'Vật tư' })).toContainText('E2E-M01');
  await page.keyboard.press('Escape');
  await page.goto('/procurement/timeline' + scope);
  await expect(page.getByRole('tab', { name: 'Đang trình ký' })).toBeVisible();
  await page.getByRole('tab', { name: 'Hoàn thành', exact: true }).click();
  await expect(page.getByRole('table', { name: 'Đề xuất theo công đoạn' })).toContainText('Hoàn thành');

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
  const project = page.getByRole('table', { name: 'Dự án triển khai' }).getByRole('row').filter({ hasText: fixture.projectCode }).getByRole('button');
  await project.click();
  const drawer = page.getByRole('dialog');
  await expect(drawer).toBeVisible();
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
  await page.getByLabel('Mã kho').fill('KHO-MOBILE');
  await page.getByLabel('Tên kho').fill('Kho tạo trên điện thoại');
  await clickWrite(page, 'Thêm kho', '/warehouses');
  await expect(page.getByRole('table', { name: 'Kho công trình' })).toContainText('Kho tạo trên điện thoại');
});

test('desktop uploads and downloads private document bytes in the ERP and denies a foreign account', async ({ page, browser }, info) => {
  test.skip(info.project.name !== 'desktop');
  await login(page, fixture.author);
  const dossier = '/procurement/proposals/' + fixture.documentProposal;
  await page.goto(dossier + scope + '&revision=' + fixture.documentRevision);
  const documents = page.getByRole('region', { name: 'Chứng từ đề xuất' });
  const bytes = Buffer.from('%PDF-1.4\nSynthetic Procurement browser\n%%EOF', 'utf8');
  await documents.getByLabel('Tệp chứng từ').setInputFiles({ name: 'De xuat synthetic.pdf', mimeType: 'application/pdf', buffer: bytes });
  await documents.getByRole('button', { name: 'Tải tệp lên', exact: true }).click();
  const row = documents.getByRole('row').filter({ hasText: 'De xuat synthetic.pdf' });
  await expect(row).toContainText('Sẵn sàng');
  const download = page.waitForEvent('download');
  const response = page.waitForResponse(value => new URL(value.url()).pathname.includes('/documents/proposal/')
    && new URL(value.url()).pathname.endsWith('/content') && value.request().method() === 'GET');
  await row.getByRole('button', { name: 'Tải về', exact: true }).click();
  const content = await response;
  expect(await content.body()).toEqual(bytes);
  expect((await download).suggestedFilename()).toBe('De xuat synthetic.pdf');
  await page.goto('/procurement/documents' + scope);
  const register = page.getByRole('table', { name: 'Chứng từ mua hàng' });
  await expect(register.getByRole('link', { name: 'De xuat synthetic.pdf' })).toBeVisible();
  await expect(register.getByText('Chu ky synthetic.png', { exact: true })).toHaveCount(0);
  await page.goto('/procurement/signatures' + scope);
  const canvas = page.locator('canvas[aria-label="Vùng vẽ chữ ký"]');
  await expect(canvas).toBeVisible();
  const bounds = (await canvas.boundingBox())!;
  await page.mouse.move(bounds.x + 15, bounds.y + 15);
  await page.mouse.down();
  await page.mouse.move(bounds.x + 65, bounds.y + 36, { steps: 4 });
  await page.mouse.up();
  await page.getByRole('button', { name: 'Xem trước chữ ký' }).click();
  await clickWrite(page, 'Lưu chữ ký đã vẽ', /\/documents\/signature\/.*\/content$/);
  await expect(page.getByRole('row').filter({ hasText: 'Chu-ky.png' })).toContainText('Sẵn sàng');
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
