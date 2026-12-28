import type { AdministrationAccess } from '../core-api';
import type { WorkspaceIconName } from '../WorkspaceIcon';

export const adminPages = [
  { capability: 'users', path: '/admin/users', label: 'Người dùng', group: 'Tài khoản & quyền', icon: 'account' },
  { capability: 'roles', path: '/admin/roles', label: 'Vai trò & phân quyền', group: 'Tài khoản & quyền', icon: 'account' },
  { capability: 'modules', path: '/admin/modules', label: 'Quản lý module', group: 'Tài khoản & quyền', icon: 'data' },
  { capability: 'procurementProjects', path: '/admin/procurement-projects', label: 'Quyền dự án Mua hàng', group: 'Tài khoản & quyền', icon: 'data' },
  { capability: 'organizations', path: '/admin/organizations', label: 'Công ty & đơn vị', group: 'Cơ cấu tổ chức', icon: 'organization' },
  { capability: 'organizations', path: '/admin/departments', label: 'Phòng ban', group: 'Cơ cấu tổ chức', icon: 'organization' },
  { capability: 'organizations', path: '/admin/positions', label: 'Chức vụ', group: 'Cơ cấu tổ chức', icon: 'organization' },
  { capability: 'security', path: '/admin/security', label: 'Bảo mật tài khoản', group: 'Hệ thống', icon: 'account' },
  { capability: 'audit', path: '/admin/audit-logs', label: 'Nhật ký quản trị', group: 'Hệ thống', icon: 'data' },
] as const satisfies readonly { capability: keyof AdministrationAccess; path: string; label: string; group: string; icon: WorkspaceIconName }[];

export const visibleAdminPages = (access?: AdministrationAccess) => adminPages.filter(page => access?.[page.capability]);
