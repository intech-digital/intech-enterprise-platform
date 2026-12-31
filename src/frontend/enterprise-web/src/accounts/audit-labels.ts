import type { Tone } from '../ui';

const verbs: Record<string, string> = { create: 'Tạo', update: 'Cập nhật', archive: 'Lưu trữ', restore: 'Khôi phục', submit: 'Trình duyệt', approve: 'Duyệt', reject: 'Từ chối', revoke: 'Thu hồi',
  decide: 'Quyết định', sign: 'Ký', import: 'Nhập', upload: 'Tải tệp lên', reserve: 'Chuẩn bị tải tệp cho', delete: 'Xóa', confirm: 'Xác nhận', assign: 'Phân công', post: 'Ghi sổ', draft: 'Lưu nháp',
  save: 'Lưu', record: 'Ghi nhận', configure: 'Cấu hình', bulk: 'Cập nhật hàng loạt', batch: 'Cập nhật hàng loạt', undo: 'Hoàn tác', close: 'Đóng', reopen: 'Mở lại', return: 'Trả lại', grant: 'Cấp', enroll: 'Cho phép vào', register: 'Đăng ký', policy: 'Cập nhật chính sách' };
const nouns: Record<string, string> = { access: 'quyền Mua hàng', catalog: 'danh mục vật tư', document: 'chứng từ', evaluation: 'bảng so sánh giá', inspection: 'biên bản kiểm tra', inventory: 'kho', material: 'vật tư', norm: 'định mức',
  payment: 'đề nghị thanh toán', policy: 'chính sách', project: 'dự án', proposal: 'đề xuất mua hàng', receipt: 'nhận hàng', signature: 'chữ ký', stock: 'tồn kho', stocktake: 'kiểm kê', supplier: 'nhà cung cấp',
  tracking: 'theo dõi đặt hàng', unit: 'đơn vị tính', warehouse: 'kho', workbook: 'tệp Excel' };

export const auditActions: Record<string, string> = {
  login: 'Đăng nhập', logout: 'Đăng xuất', permission_denied: 'Bị từ chối quyền', user_created: 'Tạo tài khoản', user_updated: 'Cập nhật tài khoản', password_reset: 'Đặt lại mật khẩu', password_changed: 'Đổi mật khẩu',
  sessions_revoked: 'Thu hồi phiên đăng nhập', bootstrap: 'Khởi tạo hệ thống', 'identity.login_locked': 'Khóa đăng nhập', 'identity.login_unlocked': 'Mở khóa đăng nhập',
  'identity.sales_access_updated': 'Đổi quyền Kinh doanh', 'identity.scoped_role_created': 'Tạo vai trò dự án', 'identity.scoped_role_updated': 'Sửa vai trò dự án',
  'identity.scoped_role_assigned': 'Cấp vai trò theo dự án', 'identity.scoped_role_revoked': 'Thu hồi vai trò theo dự án', 'identity.account_archived': 'Lưu trữ tài khoản',
  'identity.legacy_sales_reference_linked': 'Liên kết tài khoản Kinh doanh Legacy', 'identity.legacy_procurement_profile': 'Ghi nhận hồ sơ Mua hàng Legacy',
  company_created: 'Tạo công ty', company_updated: 'Cập nhật công ty', unit_created: 'Tạo đơn vị', unit_updated: 'Cập nhật đơn vị', 'organization.entry_created': 'Tạo phòng ban hoặc chức vụ',
  'organization.entry_updated': 'Cập nhật phòng ban hoặc chức vụ', 'organization.affiliation_added': 'Thêm quan hệ tổ chức', 'organization.affiliation_removed': 'Gỡ quan hệ tổ chức',
  file_upload_started: 'Bắt đầu tải tệp', file_uploaded: 'Tải tệp lên', file_upload_failed: 'Tải tệp lỗi', file_archive_requested: 'Yêu cầu gỡ tệp', file_archived: 'Gỡ tệp', file_reconciled: 'Dọn tệp chưa hoàn tất',
  file_policy_updated: 'Đổi chính sách tệp', backup_requested: 'Yêu cầu sao lưu', backup_run: 'Chạy sao lưu', backup_verify_requested: 'Yêu cầu kiểm tra bản sao lưu', backup_verified: 'Kiểm tra bản sao lưu',
  backup_restore_test_requested: 'Yêu cầu khôi phục thử', backup_restore_tested: 'Khôi phục thử', backup_import_requested: 'Tải bản sao lưu lên', backup_imported: 'Nhập bản sao lưu', backup_downloaded: 'Tải bản sao lưu xuống',
  backup_policy_updated: 'Đổi lịch sao lưu', backup_expired: 'Xóa bản sao lưu hết hạn', sales_target_updated: 'Giao chỉ tiêu doanh số', report_configuration_saved: 'Lưu cấu hình báo cáo', report_manual_requested: 'Chạy báo cáo thủ công',
  notification_policy_saved: 'Lưu chính sách thông báo', draft_discarded: 'Bỏ bản nháp cơ hội', assistant_chat: 'Hỏi trợ lý', care_summary_consented: 'Đồng ý tóm tắt chăm sóc',
  'project.initialize_access': 'Khởi tạo quyền dự án', 'access.enroll': 'Cho phép vào Mua hàng', 'access.module_revoke': 'Thu hồi quyền vào Mua hàng', 'access.grant': 'Cấp quyền dự án', 'access.grant_revoke': 'Thu hồi quyền dự án',
  'supplier_order.update': 'Sửa ghi chú đơn hàng', 'supplier_order.need': 'Chọn chứng từ cần có của đơn hàng', 'supplier_order.document': 'Ghi nhận chứng từ đơn hàng', 'supplier_order.document_edit': 'Sửa chứng từ đơn hàng',
  'supplier_order.document_remove': 'Bỏ chứng từ đơn hàng', 'supplier_order.unmark': 'Bỏ tích chứng từ đơn hàng', 'supplier_order.handover': 'Bàn giao chứng từ đơn hàng', 'supplier_order.decide': 'Xác nhận hoặc trả lại chứng từ đơn hàng',
  'proposal.order_number': 'Sửa số lệnh',
  'access.batch': 'Cấp hoặc thu hồi quyền hàng loạt', 'signature.account.reserve': 'Chuẩn bị tải chữ ký', 'signature.account.upload': 'Tải chữ ký lên',
};
/** Falls back to a readable phrase for module.verb codes and to the code itself when nothing matches. */
export function actionLabel(code: string) {
  if (auditActions[code]) return auditActions[code];
  const parts = code.split('.');
  const verb = verbs[parts.at(-1) ?? ''];
  const noun = nouns[parts[0]];
  return parts.length > 1 && verb && noun ? verb + ' ' + noun : code;
}
export const auditModules: Record<string, string> = { accounts: 'Tài khoản & quyền', organization: 'Tổ chức', sales: 'Kinh doanh', procurement: 'Mua hàng', files: 'Tệp', backup: 'Sao lưu', notifications: 'Thông báo', system: 'Hệ thống' };
export const outcomes: Record<string, { label: string; tone: Tone }> = { success: { label: 'Thành công', tone: 'success' }, denied: { label: 'Bị từ chối', tone: 'warning' }, failed: { label: 'Lỗi', tone: 'danger' } };
export const when = (value: string | null | undefined) => value ? new Date(value).toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh', dateStyle: 'short', timeStyle: 'short' }) : '—';
