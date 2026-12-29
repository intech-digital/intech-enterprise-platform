import { CoreError, type Grant, type User } from '../core-api';

export type Profile = { employeeCode: string | null; email: string | null; phone: string | null; position: string | null };
export type SalesGrant = { enabled: boolean; role: string; scopes: Grant[] };
type ModuleAssignment = { role: string | null; scopedRoles?: { code: string; name: string }[] | null };
export type DirectoryUser = User & { locked: boolean; hasCredential: boolean; canEdit: boolean; employeeCode: string | null; position: string | null;
  email?: string | null; modules?: Record<string, ModuleAssignment>;
  affiliations?: { companyId: string; departmentId: string | null; positionId: string | null; department: string | null; position: string | null }[];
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
export const moduleEditorTabs = [
  { id: 'sales', label: 'Kinh doanh' },
  { id: 'procurement', label: 'Mua hàng' },
] as const;
export const moduleRoleLabel = (code: string, role: string) => code === 'sales' || role === 'director' ? roleLabel(role, code === 'sales') : role;
export const userModules = (user: DirectoryUser): Record<string, ModuleAssignment> => user.modules ?? {
  ...(user.sales && { sales: { role: user.salesRole } }), ...(user.procurement && { procurement: { role: user.procurementRole } }),
};
export const moduleRoles = (module: string, assignment?: ModuleAssignment) => assignment ? [
  ...(assignment.role ? [{ code: assignment.role, name: moduleRoleLabel(module, assignment.role) }] : []),
  ...(assignment.scopedRoles ?? []),
] : [];
export const stateLabels: Record<string, string> = { inactive: 'Ngừng hoạt động', locked: 'Tạm khóa', unprovisioned: 'Chưa có mật khẩu ERP',
  reset: 'Cần đổi mật khẩu', active: 'Hoạt động' };
export const loginState = (user: Pick<DirectoryUser, 'active' | 'locked' | 'mustChangePassword' | 'hasCredential'>) => !user.active ? 'inactive'
  : user.locked ? 'locked' : !user.hasCredential ? 'unprovisioned' : user.mustChangePassword ? 'reset' : 'active';
export const legacyState = (user: DirectoryUser) => user.linkedSales && user.linkedProcurement ? 'both' : user.linkedSales || user.linkedProcurement ? 'one' : 'none';
export const matchesModule = (user: DirectoryUser, filter: string) => {
  const modules = userModules(user);
  return !filter || Object.hasOwn(modules, filter) || (filter === 'both' && Object.keys(modules).length >= 2)
    || (filter === 'none' && Object.keys(modules).length === 0);
};
/** Belongs to a company or unit by a data scope, or to a company by an affiliation. */
export const inOrganization = (user: DirectoryUser, company: string, unit: string) => !(company || unit)
  || user.memberships.some(grant => (!company || grant.companyId === company) && (!unit || grant.businessUnitId === unit))
  || (!unit && Boolean(user.affiliations?.some(row => row.companyId === company)));
export type EditorSection = 'overview' | 'profile' | 'access' | 'security' | 'history';
const oldSections: Record<string, EditorSection> = { summary: 'overview', organization: 'profile', core: 'access', sales: 'access', procurement: 'access', legacy: 'history' };
/** Links saved before the five-section layout keep working. */
export const editorSection = (value: string | null): EditorSection => oldSections[value ?? ''] ?? (['profile', 'access', 'security', 'history'].includes(value ?? '') ? value as EditorSection : 'overview');
export const accountUrl = (id: string, section: EditorSection, filters?: URLSearchParams) => {
  const params = new URLSearchParams(filters);
  params.delete('account');
  params.set('section', section);
  return '/admin/users/' + encodeURIComponent(id) + '?' + params;
};
export const errorText = (error: unknown) => error instanceof CoreError ? error.message : error instanceof Error ? error.message : 'Không thể xử lý yêu cầu.';
export const scopeKey = (scope: Grant) => scope.companyId + '/' + (scope.businessUnitId ?? '');
export const sameScopes = (a: Grant[], b: Grant[]) => a.length === b.length && a.every(scope => b.some(item => scopeKey(item) === scopeKey(scope)));
