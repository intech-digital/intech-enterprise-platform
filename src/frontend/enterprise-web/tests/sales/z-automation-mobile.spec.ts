import {test,expect} from '@playwright/test';
import path from 'node:path';
import {login} from './helpers';
test('P05 mobile drafts reports and alert engine fit the viewport',async({page})=>{
  await login(page,'manager-isv-demo');for(const [url,title,name]of [['/sales/drafts','Bản nháp cơ hội của tôi','mobile-drafts'],['/sales/reports','Báo cáo kinh doanh','mobile-reports'],['/sales/alerts','Cảnh báo & việc cần làm','mobile-alerts']]){await page.goto(url);await expect(page.getByRole('heading',{name:title,exact:true})).toBeVisible();await expect(page.getByLabel('Đang tải dữ liệu')).toHaveCount(0);expect(await page.evaluate(()=>document.documentElement.scrollWidth<=window.innerWidth)).toBe(true);await page.screenshot({path:path.resolve('../../../artifacts/phase05-screenshots',name+'.png')});}
});
