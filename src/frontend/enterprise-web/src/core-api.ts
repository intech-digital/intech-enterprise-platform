export interface User { id: string; username: string; displayName: string; role: string; active: boolean; mustChangePassword: boolean; version: number }
export interface Grant { companyId: string; businessUnitId: string | null }
export interface ErpApplication { code: string; name: string; description: string; path: string; icon: string }
export interface AdministrationAccess { users: boolean; roles: boolean; modules: boolean; organizations: boolean; security: boolean; audit: boolean; procurementProjects: boolean; backups?: boolean }
export interface Session { user: User; memberships: Grant[]; moduleAccess?: Record<string, boolean>; applications?: ErpApplication[];
  profile?: { employeeCode: string | null; email: string | null; phone: string | null; position: string | null } | null;
  administration?: AdministrationAccess; salesRole?: string | null; salesMemberships?: Grant[] | null }
export interface Company { id: string; code: string; name: string; active: boolean; version: number }
export interface Unit extends Company { companyId: string; line: string; location: string }
export interface Audit { id: string; action: string; resourceType: string; resourceId: string; at: string; outcome: string; correlationId: string }
export class CoreError extends Error { constructor(public status: number, public code = '', public detail = '') { super(({ 400: 'Thông tin không hợp lệ hoặc mã bảo vệ đã hết hạn. Hãy tải lại trang.', 401: 'Phiên đăng nhập hết hạn hoặc thông tin đăng nhập không đúng.', 403: 'Bạn không có quyền thực hiện thao tác này.', 409: 'Mã hoặc tên đăng nhập đã tồn tại.', 412: 'Bản ghi đã thay đổi. Hãy tải lại trước khi lưu.', 428: 'Thiếu phiên bản bản ghi.', 429: 'Quá nhiều yêu cầu. Vui lòng thử lại sau.' } as Record<number, string>)[status] ?? 'Không thể xử lý yêu cầu. Vui lòng thử lại.'); } }
let csrf: string | null = null;
export function clearCsrf() { csrf = null; }
export async function csrfToken(signal?: AbortSignal): Promise<string> {
  if (!csrf) { const r = await fetch('/api/auth/csrf', { credentials: 'same-origin', cache: 'no-store', signal }); if (!r.ok) throw new CoreError(r.status); csrf = ((await r.json()) as { token: string }).token; }
  return csrf;
}
export async function uploadCoreFile(companyId: string, file: File): Promise<void> {
  const response = await fetch('/api/auth/csrf', { credentials: 'same-origin', cache: 'no-store' }); if (!response.ok) throw new CoreError(response.status);
  const token = (await response.json()) as { token: string };
  const uploaded = await fetch('/api/core/files?companyId=' + encodeURIComponent(companyId), { method: 'POST', credentials: 'same-origin', body: file, headers: { 'X-CSRF-TOKEN': token.token, 'X-File-Name': encodeURIComponent(file.name), 'Content-Type': file.type || 'application/octet-stream' } });
  if (!uploaded.ok) throw new CoreError(uploaded.status);
}
export async function coreApi<T>(path: string, method = 'GET', body?: unknown, version?: number, decode?: (text: string) => unknown, signal?: AbortSignal): Promise<T> {
  const headers: Record<string, string> = { Accept: 'application/json' };
  if (method !== 'GET') {
    headers['X-CSRF-TOKEN'] = await csrfToken(signal);
    if (body !== undefined) headers['Content-Type'] = 'application/json';
    if (version !== undefined) headers['If-Match'] = `"${version}"`;
  }
  const r = await fetch(path, { method, credentials: 'same-origin', cache: 'no-store', headers, body: body === undefined ? undefined : JSON.stringify(body), signal });
  if (!r.ok) { if (r.status === 400 || r.status === 401) csrf = null; const p = await r.json().catch(() => ({})) as { code?: string; title?: string }; throw new CoreError(r.status, p.code, p.title); }
  if (r.status === 204) return undefined as T;
  const text = await r.text(); return (decode ? decode(text) : JSON.parse(text)) as T;
}
