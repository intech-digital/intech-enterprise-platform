import type { Tone } from '../ui';

// Groups follow the prefix of the server permission key. Meanings always come from the server catalogue.
const groups = [
  ['project', 'Dự án'], ['catalog', 'Mã vật tư'], ['norm', 'Định mức'], ['proposal', 'Đề xuất mua hàng'], ['supplier', 'Nhà cung cấp'], ['evaluation', 'So sánh giá'],
  ['price', 'Xem giá'], ['contract', 'Giá trị hợp đồng'], ['tracking', 'Đặt hàng & theo dõi'], ['handover', 'Bàn giao'], ['delivery', 'Giao hàng'], ['receipt', 'Nhận hàng'], ['inventory', 'Kho'], ['inspection', 'Kiểm tra & kiểm kê'],
  ['payment', 'Thanh toán'], ['report', 'Báo cáo'], ['attachment', 'Chứng từ'], ['signature', 'Chữ ký'], ['notification', 'Thông báo'], ['business_config', 'Cấu hình nghiệp vụ'],
] as const;

export type NamedPermission = { code: string; name: string };
export function groupPermissions<T extends NamedPermission>(permissions: T[]) {
  const known = groups.map(([prefix, label]) => ({ prefix: prefix as string, label: label as string, items: permissions.filter(row => row.code.split('.')[0] === prefix) }));
  const rest = permissions.filter(row => !groups.some(([prefix]) => row.code.split('.')[0] === prefix));
  return [...known, { prefix: 'other', label: 'Khác', items: rest }].filter(group => group.items.length);
}

export const blockedLabels: Record<string, string> = {
  account_inactive: 'Tài khoản ngừng hoạt động', not_enrolled: 'Chưa được vào phân hệ Mua hàng', outside_scope: 'Ngoài công ty hoặc đơn vị của dự án',
  organization_inactive: 'Công ty hoặc đơn vị ngừng hoạt động', project_archived: 'Dự án đã lưu trữ', director_has_full_access: 'Giám đốc ERP đã có toàn quyền',
};

/** What each role can do in Sales. Mirrors SalesService, SalesReports, AlertEngine and ReportAccess on the server. */
export const salesRights = [
  { code: 'view', name: 'Xem khách hàng, cơ hội và báo cáo trong phạm vi', roles: ['viewer', 'sale', 'manager', 'admin', 'director'] },
  { code: 'customer', name: 'Thêm và sửa khách hàng trong phạm vi', roles: ['sale', 'manager', 'admin', 'director'], note: { sale: 'Được tạo cho người khác trong phạm vi' } as Record<string, string> },
  { code: 'own', name: 'Sửa cơ hội và chăm sóc', roles: ['sale', 'manager', 'admin', 'director'], note: { sale: 'Hồ sơ mình phụ trách hoặc chưa có người phụ trách' } as Record<string, string> },
  { code: 'closed', name: 'Mở lại hoặc sửa cơ hội đã chốt', roles: ['manager', 'admin', 'director'] },
  { code: 'reassign', name: 'Phân công lại người phụ trách', roles: ['sale', 'manager', 'admin', 'director'], note: { sale: 'Chỉ nhận cơ hội chưa phân công' } as Record<string, string> },
  { code: 'archive', name: 'Lưu trữ hồ sơ', roles: ['manager', 'admin', 'director'] },
  { code: 'target', name: 'Giao chỉ tiêu doanh số', roles: ['manager', 'admin', 'director'] },
  { code: 'automation', name: 'Cấu hình cảnh báo và báo cáo định kỳ', roles: ['manager', 'admin', 'director'] },
];

/** Rights of the ERP role itself. Mirrors CorePolicy and the "Admin" endpoint policy. */
export const coreRights = [
  { code: 'login', name: 'Đăng nhập, đổi mật khẩu và xem hồ sơ của mình', roles: ['viewer', 'sale', 'manager', 'admin', 'director'] },
  { code: 'users', name: 'Quản lý tài khoản, tổ chức và bảo mật', roles: ['admin', 'director'], note: { admin: 'Trong công ty hoặc đơn vị được cấp, trừ Quản trị và Giám đốc' } as Record<string, string> },
  { code: 'audit', name: 'Xem nhật ký quản trị', roles: ['admin', 'director'], note: { admin: 'Công ty được cấp toàn phần' } as Record<string, string> },
  { code: 'roles', name: 'Tạo vai trò dự án và cấp quyền Quản trị', roles: ['director'] },
  { code: 'all', name: 'Toàn quyền Kinh doanh và Mua hàng', roles: ['director'] },
  { code: 'backup', name: 'Sao lưu và khôi phục dữ liệu', roles: ['director'] },
];
export const coreDescriptions: Record<string, string> = {
  viewer: 'Tài khoản cơ bản. Quyền nghiệp vụ được cấp riêng theo phân hệ.', sale: 'Mang quyền Nhân viên kinh doanh khi chưa cấu hình quyền Kinh doanh riêng.',
  manager: 'Mang quyền Quản lý Kinh doanh khi chưa cấu hình quyền Kinh doanh riêng.', admin: 'Quản trị tài khoản và tổ chức trong phạm vi được cấp.', director: 'Toàn quyền ERP trên mọi công ty.',
};
export const salesDescriptions: Record<string, string> = {
  viewer: 'Chỉ xem dữ liệu trong phạm vi được cấp.', sale: 'Làm việc trên khách hàng trong phạm vi và cơ hội mình phụ trách.', manager: 'Điều hành toàn bộ hồ sơ trong phạm vi được cấp.',
  admin: 'Quản lý mọi công ty trong phân hệ Kinh doanh, gồm chỉ tiêu và cấu hình báo cáo. Không kèm quyền Mua hàng hay quản trị ERP.',
};
export const loginTone: Record<string, Tone> = { active: 'success', locked: 'warning', reset: 'info', unprovisioned: 'warning', inactive: 'neutral' };
