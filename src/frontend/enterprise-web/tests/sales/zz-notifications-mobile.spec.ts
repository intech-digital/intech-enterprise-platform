import {test,expect} from '@playwright/test';
import path from 'node:path';
import {login} from './helpers';

test('P06 mobile inbox detail settings install guidance and denied permission use actual persisted APIs',async({page})=>{
  await page.addInitScript(()=>{if('Notification'in window)Object.defineProperty(Notification,'permission',{get:()=> 'denied',configurable:true});});await login(page,'manager-isv-demo');
  for(const [url,title,name]of [['/notifications','Thông báo của tôi','mobile-inbox'],['/notifications/settings','Cài đặt thông báo','mobile-settings']]){await page.goto(url);await expect(page.getByRole('heading',{name:title,exact:true})).toBeVisible();await expect(page.getByLabel('Đang tải dữ liệu')).toHaveCount(0);expect(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth)).toBe(true);await page.screenshot({path:path.resolve('../../../artifacts/phase06-screenshots/'+name+'.png'),fullPage:true});}
  await expect(page.getByText(/Quyền thông báo đang bị từ chối/)).toBeVisible();await expect(page.getByText(/Android\/Chrome/)).toBeVisible();await page.goto('/notifications');const detailLink=page.getByRole('link',{name:'Mở thông báo',exact:true}).first();await expect(detailLink).toBeVisible();await detailLink.click();await expect(page.getByRole('heading',{name:'Chi tiết thông báo',exact:true})).toBeVisible();expect(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth)).toBe(true);await page.screenshot({path:path.resolve('../../../artifacts/phase06-screenshots/mobile-detail.png'),fullPage:true});
});
