import {test,expect} from '@playwright/test';
import path from 'node:path';
import {login,select} from './helpers';
test('P05 mobile drafts reports and alert engine fit the viewport',async({page})=>{
  await login(page,'manager-isv-demo');for(const [url,title,name]of [['/sales/settings','Cài đặt','mobile-sales-settings'],['/sales/reports','Báo cáo kinh doanh','mobile-reports'],['/sales/alerts','Cảnh báo & việc cần làm','mobile-alerts']]){await page.goto(url);await expect(page.getByRole('heading',{name:title,exact:true})).toBeVisible();await expect(page.getByLabel('Đang tải dữ liệu')).toHaveCount(0);expect(await page.evaluate(()=>document.documentElement.scrollWidth<=window.innerWidth)).toBe(true);await page.screenshot({path:path.resolve('../../../artifacts/phase05-screenshots',name+'.png')});}
});

test('mobile scrolls the target matrix within the page and keeps the salesperson visible', async ({ page }) => {
  await login(page, 'manager-isv-demo');
  await page.goto('/sales/targets?year=2026');
  const region = page.getByRole('region', { name: 'Bảng chỉ tiêu theo tháng' });
  await expect(region.getByRole('columnheader', { name: 'T12', exact: true })).toBeAttached();
  const geometry = await region.evaluate(element => {
    const rowHeader = element.querySelector('tbody th');
    const left = rowHeader?.getBoundingClientRect().left;
    element.scrollLeft = element.scrollWidth;
    return {
      scrolls: element.scrollLeft > 0,
      sticky: left !== undefined && Math.abs(rowHeader!.getBoundingClientRect().left - left) <= 1,
      fitsPage: document.documentElement.scrollWidth <= window.innerWidth,
    };
  });
  expect(geometry).toEqual({ scrolls: true, sticky: true, fitsPage: true });
  await select(page, 'Năm chỉ tiêu', '2000');
  await expect(page).toHaveURL(/year=2000/);
  await expect(region.getByRole('table')).toBeVisible();
});
