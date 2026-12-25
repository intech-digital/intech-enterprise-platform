import {test,expect} from '@playwright/test';
import path from 'node:path';
import {api,login} from './helpers';
import type { Lookups } from '../../src/sales/contracts';
import type { Page, InboxRow, Policy } from '../../src/notifications/api';

test('P06 mobile inbox detail settings install guidance and denied permission use actual persisted APIs',async({page})=>{
  await page.addInitScript(()=>{if('Notification'in window)Object.defineProperty(Notification,'permission',{get:()=> 'denied',configurable:true});});
  await login(page,'manager-insti-demo');
  const lookups = await api<Lookups>(page, '/api/sales/lookups');
  expect(lookups.status).toBe(200);
  const company = lookups.data.companies.find(row => row.code === 'INSTI');
  expect(company).toBeDefined();
  const policy = await api<Policy>(page, '/api/notifications/policies', 'POST', {
    companyId: company!.id, businessUnitId: null, enabled: true, scanSeconds: 30,
    categories: ['over', 'due', 'stale'], roles: ['manager'], pushEnabled: false,
  });
  expect(policy.status).toBe(200);
  const baseline = await api<{ created: number }>(page, '/api/notifications/policies/' + policy.data.id + '/initialize', 'POST',
    { includeCurrent: true, includePush: false, confirmSynthetic: true, limit: 100 });
  expect(baseline.status).toBe(200);
  expect(baseline.data.created).toBeGreaterThan(0);
  await expect.poll(async () => {
    const inbox = await api<Page<InboxRow>>(page, '/api/notifications');
    return inbox.status === 200 ? inbox.data.total : 0;
  }, { timeout: 30_000 }).toBeGreaterThan(0);
  for(const [url,title,name]of [['/notifications','Thông báo của tôi','mobile-inbox'],['/notifications/settings','Cài đặt thông báo','mobile-settings']]){await page.goto(url);await expect(page.getByRole('heading',{name:title,exact:true})).toBeVisible();await expect(page.getByLabel('Đang tải dữ liệu')).toHaveCount(0);expect(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth)).toBe(true);await page.screenshot({path:path.resolve('../../../artifacts/phase06-screenshots/'+name+'.png'),fullPage:true});}
  await expect(page.getByText(/Quyền thông báo đang bị từ chối/)).toBeVisible();await expect(page.getByText(/Android\/Chrome/)).toBeVisible();await page.goto('/notifications');const detailLink=page.getByRole('link',{name:'Mở thông báo',exact:true}).first();await expect(detailLink).toBeVisible();await detailLink.click();await expect(page.getByRole('heading',{name:'Chi tiết thông báo',exact:true})).toBeVisible();expect(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth)).toBe(true);await page.screenshot({path:path.resolve('../../../artifacts/phase06-screenshots/mobile-detail.png'),fullPage:true});
});
