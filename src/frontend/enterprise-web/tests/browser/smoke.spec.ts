import { expect, test } from '@playwright/test';
test('Vietnamese ERP home and sign-in fit the viewport with a live local API', async ({ page }) => {
  await page.goto('/');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Không gian làm việc INTECH');
  await expect(page.getByRole('link', { name: /Quản lý kinh doanh/ })).toHaveCount(0);
  await expect(page.getByRole('link', { name: /Kiểm soát mua hàng/ })).toHaveCount(0);
  await expect(page.getByText('PostgreSQL', { exact: true })).toHaveCount(0);
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
  await page.getByRole('link', { name: 'Đăng nhập vào ERP' }).click();
  await expect(page.getByRole('heading', { name: 'Đăng nhập', exact: true })).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
});
