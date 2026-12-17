import { test, expect } from '@playwright/test';
import { login, shot } from './helpers';
import { field } from './helpers';
test('mobile Sales dashboard, customer list, pipeline and catalogs fit the viewport', async ({page})=>{
  await login(page,'viewer-isv-demo');for(const [url,heading,name]of [['/sales','Tổng quan kinh doanh','mobile-dashboard'],['/sales/customers','Khách hàng','mobile-customers'],['/sales/opportunities?view=board','Cơ hội & chăm sóc','mobile-pipeline'],['/sales/catalogs','Danh mục kinh doanh','mobile-catalogs']]){await page.goto(url);await expect(page.getByRole('heading',{name:heading,exact:true})).toBeVisible();await expect(page.getByLabel('Đang tải dữ liệu')).toHaveCount(0);expect(await page.evaluate(()=>document.documentElement.scrollWidth<=window.innerWidth)).toBe(true);await shot(page,name);}await page.getByRole('button',{name:'Mở điều hướng',exact:true}).click();await expect(page.getByRole('link',{name:'Khách hàng',exact:true}).last()).toBeVisible();
});
test('mobile customer form keeps labels, required fields and drawer controls usable',async({page})=>{
  await login(page,'sale-isv-01');await page.goto('/sales/customers/new');await expect(field(page,'Tên khách hàng')).toBeVisible();await field(page,'Tên khách hàng').fill('Mobile synthetic long customer name for responsive form');expect(await page.evaluate(()=>document.documentElement.scrollWidth<=window.innerWidth)).toBe(true);await shot(page,'mobile-customer-form');await field(page,'Ghi chú').scrollIntoViewIfNeeded();await expect(page.getByRole('button',{name:'Tạo khách hàng',exact:true})).toBeVisible();await page.getByRole('button',{name:'Đóng',exact:true}).click();await expect(page.getByRole('heading',{name:'Khách hàng',exact:true})).toBeVisible();
});
