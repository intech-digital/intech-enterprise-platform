import { CoreError, type Grant, type User } from '../core-api';

export type Profile = { employeeCode: string | null; email: string | null; phone: string | null; position: string | null };
export type SalesGrant = { enabled: boolean; role: string; scopes: Grant[] };
export type DirectoryUser = User & { locked: boolean; hasCredential: boolean; canEdit: boolean; employeeCode: string | null; position: string | null;
  sales: boolean; procurement: boolean; salesRole: string | null; procurementRole: string | null;
  linkedSales: boolean; linkedProcurement: boolean; memberships: (Grant & { company: string | null; unit: string | null })[] };
export type AccountDetails = { user: User; memberships: Grant[]; profile: Profile | null; sales: SalesGrant | null; locked: boolean;
  salesSummary: { role: string; source: 'core' | 'direct'; scope: Grant[]; companyWide: boolean; canWriteOwned: boolean; canWriteOthers: boolean } | null;
  redactSales: boolean; canEdit: boolean; canManageSales: boolean; procurementRole: string | null; links: { normalizedUsername: string; source: string }[];
  events: { action: string; at: string; actor: string | null; details: string | null }[] };
export type AccountOptions = { coreRoles: string[]; salesRoles: string[] };
export const emptyProfile: Profile = { employeeCode: null, email: null, phone: null, position: null };
export const emptySales: SalesGrant = { enabled: false, role: 'viewer', scopes: [] };
export const roleLabels: Record<string, string> = { viewer: 'Người dùng ERP', sale: 'Nhân viên kinh doanh', manager: 'Quản lý', admin: 'Quản trị', director: 'Giám đốc' };
const salesLabels: Record<string, string> = { ...roleLabels, viewer: 'Chỉ đọc' };
export const roleLabel = (role: string, sales = false) => (sales ? salesLabels : roleLabels)[role] ?? role;
export const modules = [
  { id: 'sales', label: 'Kinh doanh', role: (user: DirectoryUser) => user.salesRole && roleLabel(user.salesRole, true) },
  { id: 'procurement', label: 'Mua hàng', role: (user: DirectoryUser) => user.procurementRole },
] as const;
export const stateLabels: Record<string, string> = { inactive: 'Ngừng hoạt động', locked: 'Tạm khóa', unprovisioned: 'Chưa có mật khẩu ERP',
  reset: 'Cần đổi mật khẩu', active: 'Hoạt động' };
export const loginState = (user: Pick<DirectoryUser, 'active' | 'locked' | 'mustChangePassword' | 'hasCredential'>) => !user.active ? 'inactive'
  : user.locked ? 'locked' : !user.hasCredential ? 'unprovisioned' : user.mustChangePassword ? 'reset' : 'active';
export const legacyState = (user: DirectoryUser) => user.linkedSales && user.linkedProcurement ? 'both' : user.linkedSales || user.linkedProcurement ? 'one' : 'none';
export const moduleLabels: Record<string, string> = { ...Object.fromEntries(modules.map(module => [module.id, module.label])),
  both: 'Cả hai phân hệ', none: 'Chưa cấp phân hệ' };
export const matchesModule = (user: DirectoryUser, filter: string) => !filter || modules.some(module => module.id === filter && user[module.id])
  || (filter === 'both' && user.sales && user.procurement) || (filter === 'none' && modules.every(module => !user[module.id]));
export const accountUrl = (id: string, username: string, section: string) => '/users?' + new URLSearchParams({ account: id, username, section });
export const errorText = (error: unknown) => error instanceof CoreError ? error.message : error instanceof Error ? error.message : 'Không thể xử lý yêu cầu.';
export const scopeKey = (scope: Grant) => scope.companyId + '/' + (scope.businessUnitId ?? '');
export const sameScopes = (a: Grant[], b: Grant[]) => a.length === b.length && a.every(scope => b.some(item => scopeKey(item) === scopeKey(scope)));
