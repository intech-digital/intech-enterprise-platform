import type { Tone } from '../ui';

export type BackupPolicy = { enabled: boolean; frequency: 'hourly' | 'daily' | 'weekly'; minuteOfDay: number; dayOfWeek: number; dailyDays: number; weeklyWeeks: number; monthlyMonths: number;
  preMigrationDays: number; manualDays: number | null; testAfterBackup: boolean; version: number; updatedAt: string };
export type BackupJob = { id: string; kind: string; trigger: string; status: string; stage: string; packageId: string | null; requestedBy: string | null; note: string | null; createdAt: string; notBefore: string;
  startedAt: string | null; finishedAt: string | null; attempts: number; errorCode: string | null; report: Record<string, unknown> | null };
export type BackupPackage = { id: string; fileName: string; trigger: string; environment: string; instance: string; keyId: string; note: string | null; createdBy: string | null; createdAt: string; state: string; bytes: number; sha256: string;
  tables: number; rows: number; objects: number; objectBytes: number; schemaVersion: string; offsite: boolean | string | null; retainUntil: string | null; verifiedAt: string | null; restoreTestedAt: string | null; deletedAt: string | null };
export type BackupOverview = { problem: string | null; environment: string; runner: { seenAt: string; freeBytes: number | null; totalBytes: number | null; keyId: string | null; offsite: boolean } | null; policy: BackupPolicy; nextRun: string | null;
  lastSuccess: { id: string; createdAt: string } | null; lastRecoverable: { id: string; createdAt: string; restoreTestedAt: string } | null; lastRun: BackupJob | null; lastTest: BackupJob | null; active: BackupJob[]; totalBytes: number; count: number };

export function bytes(value: number | null | undefined) {
  if (value == null) return '—';
  const units = ['B', 'KB', 'MB', 'GB', 'TB'];
  const power = value > 0 ? Math.min(units.length - 1, Math.floor(Math.log(value) / Math.log(1024))) : 0;
  return (value / 1024 ** power).toLocaleString('vi-VN', { maximumFractionDigits: power ? 1 : 0 }) + ' ' + units[power];
}
export const backupErrors: Record<string, string> = {
  disabled: 'Sao lưu chưa được bật trong cấu hình máy chủ.', directory_missing: 'Không tìm thấy thư mục sao lưu trên máy chủ.', key_missing: 'Chưa có khóa mã hóa sao lưu.', key_invalid: 'Khóa mã hóa sao lưu không hợp lệ.',
  key_unknown: 'Bản sao lưu dùng khóa mã hóa mà máy chủ này không có.', key_in_directory: 'Khóa mã hóa đang nằm chung thư mục với bản sao lưu. Cần tách riêng.', container_refused: 'Chế độ container không được dùng ở môi trường này.',
  tool_missing: 'Máy chạy sao lưu thiếu công cụ PostgreSQL.', offsite_missing: 'Không truy cập được nơi lưu bản sao thứ hai.', offsite_failed: 'Đã sao lưu tại chỗ nhưng chưa chép được sang nơi lưu thứ hai.', worker_unseen: 'Tiến trình chạy nền chưa từng khởi động với cấu hình sao lưu.',
  worker_offline: 'Tiến trình chạy nền không phản hồi. Lịch và lệnh sao lưu sẽ chờ đến khi hoạt động lại.', disk_space: 'Không đủ dung lượng trống trên ổ sao lưu.', dump_failed: 'Không xuất được cơ sở dữ liệu.', restore_failed: 'Không nạp được cơ sở dữ liệu từ bản sao lưu.',
  database_unavailable: 'Không kết nối được cơ sở dữ liệu.', storage_unavailable: 'Không kết nối được kho tệp.', file_missing: 'Một tệp đính kèm không còn trong kho tệp.', file_checksum: 'Một tệp đính kèm có nội dung khác bản đã ghi nhận.',
  store_write_failed: 'Không ghi được vào thư mục sao lưu.', package_format: 'Tệp không đúng định dạng bản sao lưu INTECH ERP.', package_corrupt: 'Bản sao lưu bị hỏng.', package_checksum: 'Mã kiểm tra của bản sao lưu không khớp.', package_manifest: 'Danh mục trong bản sao lưu không hợp lệ.',
  package_missing: 'Không còn tệp sao lưu trên máy chủ.', package_environment: 'Bản sao lưu thuộc môi trường khác.', package_exists: 'Bản sao lưu này đã có trong hệ thống.', package_schema_newer: 'Bản sao lưu được tạo từ phiên bản ERP mới hơn.',
  restore_target_missing: 'Chưa cấu hình nơi khôi phục thử.', restore_database_denied: 'Tài khoản khôi phục không được tạo cơ sở dữ liệu thử.', restore_rows_mismatch: 'Số dòng sau khôi phục khác bản gốc.', restore_schema_mismatch: 'Cấu trúc sau khôi phục khác bản gốc.',
  restore_files_mismatch: 'Tệp sau khôi phục khác bản gốc.', restore_accounts_mismatch: 'Tài khoản hoặc quyền sau khôi phục khác bản gốc.', target_not_empty: 'Nơi khôi phục đã có dữ liệu.', target_invalid: 'Cấu hình nơi khôi phục không hợp lệ.',
  worker_interrupted: 'Tiến trình chạy nền dừng giữa chừng.', lock_lost: 'Mất khóa điều phối khi đang chạy.', timeout: 'Quá thời gian cho phép.', job_unknown: 'Loại công việc không được hỗ trợ.', recovered_environment: 'Công việc cũ được đóng sau khi khôi phục hệ thống.', unexpected: 'Lỗi chưa xác định. Xem nhật ký tiến trình chạy nền.',
};
export const backupError = (code: string | null | undefined) => code ? backupErrors[code] ?? 'Lỗi ' + code : '';
export const backupProblem = (overview: BackupOverview) => backupError(overview.problem);
export const kinds: Record<string, string> = { backup: 'Sao lưu', verify: 'Kiểm tra tệp', 'restore-test': 'Khôi phục thử', import: 'Nhập bản sao lưu' };
export const triggers: Record<string, string> = { manual: 'Thủ công', schedule: 'Theo lịch', 'pre-migration': 'Trước nâng cấp', upload: 'Tải lên' };
export const stages: Record<string, string> = { queued: 'Đang chờ', starting: 'Đang chuẩn bị', database: 'Đang xuất cơ sở dữ liệu', fingerprint: 'Đang ghi nhận số liệu đối chiếu', files: 'Đang đóng gói tệp', verify: 'Đang kiểm tra tệp', offsite: 'Đang chép sang nơi lưu thứ hai',
  restore: 'Đang nạp vào cơ sở dữ liệu thử', compare: 'Đang so khớp dữ liệu', retry: 'Chờ thử lại', done: 'Hoàn tất' };
export const jobStates: Record<string, { label: string; tone: Tone }> = { queued: { label: 'Đang chờ', tone: 'neutral' }, running: { label: 'Đang chạy', tone: 'info' }, succeeded: { label: 'Thành công', tone: 'success' },
  warning: { label: 'Cần xem lại', tone: 'warning' }, failed: { label: 'Lỗi', tone: 'danger' } };
export function packageState(row: BackupPackage): { label: string; tone: Tone } {
  if (row.state === 'expired') return { label: 'Hết hạn, đã xóa', tone: 'neutral' };
  if (row.state === 'missing') return { label: 'Mất tệp', tone: 'danger' };
  if (row.state === 'corrupt') return { label: 'Bị hỏng', tone: 'danger' };
  return row.restoreTestedAt ? { label: 'Khôi phục được', tone: 'success' } : { label: 'Chưa khôi phục thử', tone: 'warning' };
}
