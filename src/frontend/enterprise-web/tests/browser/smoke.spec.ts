import { expect, test } from '@playwright/test';
test('Vietnamese shell renders actual API health and fits viewport', async ({ page, isMobile }) => {
  await page.goto('/');
  await expect(page.getByRole('heading', { level: 1 })).toContainText('Nền tảng');
  await expect(page.getByText('Đang hoạt động', { exact: true })).toBeVisible();
  await expect(page.getByText('NotConfigured', { exact: true })).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
  if (isMobile) {
    await page.getByRole('button', { name: 'Mở điều hướng' }).click();
    await expect(page.getByRole('link', { name: 'Tổng quan nền tảng' }).last()).toBeVisible();
  }
});
