import { expect, type Page } from '@playwright/test';
import fs from 'node:fs';
import path from 'node:path';
import { decodeSalesJson } from '../../src/sales/money';
export function ownedManifest() {
  const pointer = JSON.parse(fs.readFileSync(path.resolve('../../../.local/sales-e2e-pointer.json'),'utf8')) as { manifest: string };
  if (!/^sales-e2e-[a-f0-9]{32}[\\/]manifest.json$/.test(path.relative(path.resolve('../../../.local'),pointer.manifest))) throw new Error('Unverified test fixture');
  return { file: pointer.manifest, directory: path.dirname(pointer.manifest), data: JSON.parse(fs.readFileSync(pointer.manifest,'utf8')) as { database: string; accounts: { username: string; password: string; changedPassword: string }[] } };
}
export async function login(page: Page, username: string) {
  const manifest = ownedManifest(); const state = path.join(manifest.directory,'changed.json'); const changed = fs.existsSync(state) ? JSON.parse(fs.readFileSync(state,'utf8')) as string[] : [];
  const account = manifest.data.accounts.find(a => a.username === username); if (!account) throw new Error('Synthetic account not found');
  async function submit(pathName:string,button:string,fill:()=>Promise<void>,expected:number) {
    await expect.poll(async()=>{
      await fill();
      const [response] = await Promise.all([
        page.waitForResponse(r => r.url().endsWith(pathName) && r.request().method() === 'POST'),
        page.getByRole('button', { name: button, exact: true }).click(),
      ]);
      return response.status() === 429 ? 0 : response.status();
    },{timeout:70000,intervals:[1000,5000,10000],message:'Synthetic authentication must succeed without bypassing the real rate limiter'}).toBe(expected);
  }
  const fillLogin=async(password:string)=>{await page.getByLabel('Tên đăng nhập').fill(username);await page.getByLabel('Mật khẩu').fill(password);};
  await page.goto('/login');await submit('/api/auth/login','Đăng nhập',()=>fillLogin(changed.includes(username)?account.changedPassword:account.password),200);
  if (!changed.includes(username)) {
    await expect(page.getByRole('heading', { name: 'Đổi mật khẩu', exact: true })).toBeVisible();
    await submit('/api/auth/password','Lưu mật khẩu mới',async()=>{await page.getByLabel('Mật khẩu hiện tại').fill(account.password);await page.getByLabel(/^Mật khẩu mới/).fill(account.changedPassword);await page.getByLabel('Nhập lại mật khẩu mới').fill(account.changedPassword);},204);
    changed.push(username); fs.writeFileSync(state,JSON.stringify(changed),{mode:0o600});
    await expect(page.getByRole('heading', { name: 'Đăng nhập', exact: true })).toBeVisible();
    await submit('/api/auth/login','Đăng nhập',()=>fillLogin(account.changedPassword),200);
  }
  await expect(page.getByRole('heading', { name: 'Không gian làm việc INTECH', exact: true })).toBeVisible();
}
export async function select(page: Page, label: string, option: string) { await page.getByRole('combobox', { name: new RegExp('^' + label.replace(/[.*+?^${}()|[\]\\]/g,'\\$&') + '(?:\\s|$)') }).click(); await page.getByRole('option', { name: option, exact: true }).click(); }
export function field(page: Page, label: string) { return page.getByLabel(new RegExp('^' + label.replace(/[.*+?^${}()|[\]\\]/g,'\\$&') + '(?:\\s*\\*)?$')); }
export async function api<T = Record<string,unknown>>(page: Page, pathName: string, method = 'GET', body?: unknown, version?: number): Promise<{ status: number; data: T }> {
  const response = await page.evaluate(async ({ pathName, method, body, version }) => {
    const headers: Record<string,string> = { Accept: 'application/json' };
    if (method !== 'GET') { const csrf = await(await fetch('/api/auth/csrf',{credentials:'same-origin'})).json() as { token: string }; headers['X-CSRF-TOKEN'] = csrf.token; headers['Content-Type'] = 'application/json'; if(version != null) headers['If-Match'] = `"${version}"`; }
    const r = await fetch(pathName,{method,credentials:'same-origin',headers,body:body === undefined ? undefined : JSON.stringify(body)}); return { status:r.status,text:await r.text() };
  },{pathName,method,body,version});
  return { status:response.status, data:response.text ? decodeSalesJson(response.text) as T : undefined as T };
}
export async function shot(page: Page, name: string) { await page.evaluate(()=>window.scrollTo({top:0,behavior:'instant'})); await page.screenshot({ path: path.resolve('../../../artifacts/phase04-screenshots',name+'.png'), fullPage: !name.startsWith('mobile-') && !(await page.locator('.MuiDrawer-paper').count()) }); }
export function saveRecords(values: object) { const file = path.join(ownedManifest().directory,'records.json'); const old = fs.existsSync(file) ? JSON.parse(fs.readFileSync(file,'utf8')) as object : {}; fs.writeFileSync(file,JSON.stringify({...old,...values}),{mode:0o600}); }
export function records(): Record<string,string> { return JSON.parse(fs.readFileSync(path.join(ownedManifest().directory,'records.json'),'utf8')) as Record<string,string>; }
export async function transition(page: Page, label: string, reason = '') { await page.getByRole('button',{name:label,exact:true}).click(); const dialog=page.getByRole('dialog',{name:label.startsWith('Mở lại')?'Mở lại cơ hội':'Xác nhận chuyển giai đoạn'}); if(reason) await dialog.getByLabel('Lý do chuyển giai đoạn').fill(reason); await dialog.getByRole('button',{name:'Xác nhận chuyển',exact:true}).click(); await expect(dialog).not.toBeVisible(); }
export async function restartApi(page: Page) { const dir=ownedManifest().directory; const runtime=path.join(dir,'runtime.json'); const previous=(JSON.parse(fs.readFileSync(runtime,'utf8')) as {restartCount:number}).restartCount; fs.writeFileSync(path.join(dir,'restart-request'),String(Date.now())); await expect.poll(()=>(JSON.parse(fs.readFileSync(runtime,'utf8')) as {restartCount:number}).restartCount).toBeGreaterThan(previous); await expect.poll(async()=>{try{return(await page.request.get('/health/ready')).status();}catch{return 0;}}).toBe(200); }
