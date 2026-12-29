import type { AdministrationAccess } from '../core-api';
import type { WorkspaceIconName } from '../WorkspaceIcon';

export const adminPages = [
  { capability: 'users', path: '/admin/users', label: 'Người dùng', group: 'Người dùng & phân quyền', icon: 'account' },
  { capability: 'roles', path: '/admin/roles', label: 'Vai trò & phân quyền', group: 'Người dùng & phân quyền', icon: 'shield' },
  { capability: 'procurementProjects', path: '/admin/procurement-projects', label: 'Quyền dự án Mua hàng', group: 'Người dùng & phân quyền', icon: 'data' },
  { capability: 'organizations', path: '/admin/organizations', label: 'Cơ cấu tổ chức', group: 'Cơ cấu tổ chức', icon: 'organization' },
  { capability: 'modules', path: '/admin/modules', label: 'Cấu hình phân hệ', group: 'Quản trị phân hệ', icon: 'settings' },
  { capability: 'backups', path: '/admin/backups', label: 'Sao lưu & khôi phục', group: 'Quản trị dữ liệu', icon: 'backup' },
  { capability: 'users', path: '/admin/legacy-reconciliation', label: 'Đối soát Legacy', group: 'Quản trị dữ liệu', icon: 'compare' },
  { capability: 'users', path: '/admin/files', label: 'Tệp quản trị', group: 'Quản trị dữ liệu', icon: 'file' },
  { capability: 'users', path: '/admin/file-policy', label: 'Chính sách tệp', group: 'Quản trị dữ liệu', icon: 'file' },
  { capability: 'security', path: '/admin/security', label: 'Bảo mật tài khoản', group: 'Hệ thống', icon: 'lock' },
  { capability: 'audit', path: '/admin/audit-logs', label: 'Nhật ký quản trị', group: 'Hệ thống', icon: 'history' },
] as const satisfies readonly { capability: keyof AdministrationAccess; path: string; label: string; group: string; icon: WorkspaceIconName }[];

export const visibleAdminPages = (access?: AdministrationAccess) => adminPages.filter(page => access?.[page.capability]);
