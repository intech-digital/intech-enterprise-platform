import { expect, type Page } from '@playwright/test';
import { api, field, select } from './helpers';
import type { OpportunityDetail } from '../../src/sales/contracts';

export async function editAndArchiveQuote(page:Page,id:string) {
  await page.getByRole('button',{name:'Thêm lần báo giá',exact:true}).click();await field(page,'Số báo giá').fill('UI-Q3');await field(page,'Giá trị báo giá').fill('1.01');await page.getByRole('button',{name:'Lưu báo giá',exact:true}).click();await expect(page.getByRole('heading',{name:'Lần báo giá mới',exact:true})).not.toBeVisible();
  await page.getByRole('button',{name:'Sửa báo giá 3',exact:true}).click();await field(page,'Giá trị báo giá').fill('2.02');await page.getByRole('button',{name:'Lưu báo giá',exact:true}).click();await expect(page.getByRole('heading',{name:'Sửa lần báo giá',exact:true})).not.toBeVisible();expect((await api<OpportunityDetail>(page,'/api/sales/opportunities/'+id)).data.opportunity.quoteValue).toBe('2.02');
  await page.getByRole('button',{name:'Lưu trữ báo giá 3',exact:true}).click();await page.getByRole('button',{name:'Xác nhận lưu trữ',exact:true}).click();await expect(page.getByRole('heading',{name:'Lưu trữ lần báo giá?',exact:true})).not.toBeVisible();await expect(page.getByRole('button',{name:'Lưu trữ báo giá 3',exact:true})).toHaveCount(0);expect((await api<OpportunityDetail>(page,'/api/sales/opportunities/'+id)).data.opportunity.quoteValue).toBe('90000000.02');
}
export async function completePendingCare(page:Page,id:string) {
  await page.getByRole('button',{name:'Thêm chăm sóc',exact:true}).click();await field(page,'Nội dung / kết quả chăm sóc').fill('UI synthetic pending care');await page.getByRole('button',{name:'Lưu chăm sóc',exact:true}).click();await expect(page.getByRole('heading',{name:'Hoạt động chăm sóc mới',exact:true})).not.toBeVisible();let d=(await api<OpportunityDetail>(page,'/api/sales/opportunities/'+id)).data;expect(d.opportunity.nextAction).toBe('UI persisted follow-up');expect(d.cares[1].completed).toBe(false);
  await page.getByRole('button',{name:'Sửa chăm sóc 2',exact:true}).click();await select(page,'Trạng thái hoạt động','Đã hoàn thành');await field(page,'Việc tiếp theo').fill('');await page.getByRole('button',{name:'Lưu chăm sóc',exact:true}).click();await expect(page.getByRole('heading',{name:'Cập nhật chăm sóc',exact:true})).not.toBeVisible();d=(await api<OpportunityDetail>(page,'/api/sales/opportunities/'+id)).data;expect(d.opportunity.nextAction).toBe('');expect(d.opportunity.nextDate).toBeNull();expect(d.cares[1].completed).toBe(true);
}
