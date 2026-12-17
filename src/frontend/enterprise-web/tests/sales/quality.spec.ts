import {test,expect} from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';
import fs from 'node:fs';
import path from 'node:path';
import {login,field,api} from './helpers';

test('P09 accessibility keyboard safety and synthetic screenshots',async({page},info)=>{
  test.setTimeout(240000);await login(page,'manager-isv-demo');const dir=path.resolve('../../../artifacts/phase09-screenshots');fs.mkdirSync(dir,{recursive:true});const checks:object[]=[];
  for(const [name,url]of [['dashboard','/sales?year=2026&month=12'],['customers','/sales/customers'],['draft','/sales/opportunities/new'],['reports','/sales/reports'],['notifications','/notifications/'],['notification-settings','/notifications/settings']]){
    // The create route opens the same modal drawer on both viewports; its background h1 is aria-hidden.
    const start=Date.now();await page.goto(url);if(name==='draft'){const dialog=page.getByRole('dialog');await expect(dialog).toBeVisible();await expect(dialog.getByRole('heading',{name:'Tiếp nhận cơ hội mới',exact:true}).first()).toBeVisible();}else await expect(page.getByRole('heading',{level:1})).toBeVisible();await expect(page.getByLabel('Đang tải dữ liệu')).toHaveCount(0);await page.evaluate(()=>document.fonts.ready);
    const scan=await new AxeBuilder({page}).withTags(['wcag2a','wcag2aa','wcag21aa']).analyze();checks.push({name,url,loadAndScanMs:Date.now()-start,passes:scan.passes.length,incomplete:scan.incomplete.map(r=>r.id),violations:scan.violations.map(r=>({id:r.id,impact:r.impact,nodes:r.nodes.map(n=>({target:n.target,failureSummary:n.failureSummary}))}))});
    await page.screenshot({path:path.join(dir,info.project.name+'-'+name+'.png'),fullPage:true});
    expect(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1)).toBe(true);
    if(name==='draft'){
      const input=field(page,'Tên cơ hội / dự án');await input.focus();await expect(input).toBeFocused();await page.keyboard.press('Tab');await expect(input).not.toBeFocused();
      await input.fill('<img src=x onerror="window.__qaXss=1">');await expect(page.getByRole('status')).toContainText('Đã lưu bản nháp');await page.reload();await expect(input).toHaveValue('<img src=x onerror="window.__qaXss=1">');expect(await page.evaluate(()=>Reflect.get(window,'__qaXss'))).toBeUndefined();
    }
  }
  fs.writeFileSync(path.resolve('../../../artifacts/phase09-accessibility-'+info.project.name+'.json'),JSON.stringify({automatedScan:true,manualKeyboardByAutomation:true,independentVisualReview:false,checks},null,2));
  const findings=checks as {name:string;violations:{id:string}[]}[];expect(findings.flatMap(c=>c.violations.map(v=>c.name+':'+v.id))).toEqual([]);
  expect((await api(page,'/api/sales/storage-status')).status).toBe(200);
});
