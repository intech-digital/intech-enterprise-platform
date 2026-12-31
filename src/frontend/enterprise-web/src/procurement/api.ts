import { useQuery } from '@tanstack/react-query';
import { useSession } from '../session';
import { clearCsrf, csrfToken } from '../core-api';
import { problemText, workbookProblem, type WorkbookDetail } from './workbookProblem';

export interface Page<T> { count: number; items: T[] }
export interface Choice { id: string; name: string; code?: string }
export interface Grant { key: string; reach: 'Project' | 'Assigned' | 'Owner' }
export interface Project extends Choice {
  companyId: string; businessUnitId: string | null; company: string | null; unit: string | null;
  projectType?: string | null; address?: string | null; createdByMe?: boolean; grants: Grant[];
}
export interface Creation { companyId: string; businessUnitId: string | null; companyCode?: string; company: string; unit: string | null }
export interface Workspace { procurementOnly: boolean; procurementRole?: string | null; notificationsEnabled: boolean; projects: Project[]; creation: Creation[] }
export interface Outcome { id: string; relatedId: string | null; version: number | null; state: string | null }
export type Method = 'POST' | 'PUT';
export interface Request { path: string; method?: Method; body?: unknown }
export const xlsx = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet';

export class ProcurementError extends Error {
  constructor(public readonly status: number, public readonly code: string, public readonly detail: WorkbookDetail = {}) {
    const messages: Record<number, string> = {
      400: 'Dữ liệu chưa hợp lệ. Kiểm tra lại các trường và quy tắc nghiệp vụ.',
      401: 'Phiên đăng nhập đã hết hạn. Hãy đăng nhập lại.',
      403: 'Bạn không có quyền thực hiện thao tác này.',
      404: 'Không tìm thấy hồ sơ trong phạm vi được cấp quyền.',
      409: 'Trạng thái hồ sơ hoặc dữ liệu đã thay đổi. Kiểm tra lại trước khi gửi.',
      412: 'Phiên bản đã thay đổi. Tải dữ liệu mới trước khi tiếp tục.',
      413: 'Tệp vượt quá giới hạn dung lượng.',
      415: 'Chỉ nhận tệp Excel định dạng XLSX.',
    };
    const reasons: Record<string, string> = {
      project_code_conflict: 'Mã dự án đã tồn tại trong công ty và đơn vị đã chọn.',
      invalid_project_workbook_name: 'Mã dự án phải có phần sau đầu mã. Mã và tên dự án không được chứa dấu gạch dưới.',
      order_document_handed_over: 'Chứng từ đã bàn giao. Chỉ bàn giao lại hoặc bỏ chứng từ khi bị trả lại.',
      order_document_not_waiting: 'Có chứng từ không còn chờ xác nhận. Tải lại danh sách.',
      receipt_quantity_exceeds_remaining: 'Số lượng nhận vượt phần còn lại của dòng vật tư.',
      invalid_project_type: 'Chọn một loại dự án trong danh sách.',
      invalid_project_contract: 'Giá trị hợp đồng sau VAT phải là số nguyên VND lớn hơn 0.',
      invalid_project_tax_code: 'Mã số thuế gồm 10 chữ số hoặc 10 chữ số kèm dấu gạch ngang và 3 chữ số của chi nhánh.',
      proposal_engineer_name_required: 'Vui lòng nhập tên kỹ sư phụ trách nhận hàng.',
      proposal_engineer_phone_invalid: 'Số điện thoại kỹ sư chưa hợp lệ (8–15 chữ số).',
      proposal_delivery_address_required: 'Vui lòng nhập địa chỉ giao hàng.',
      project_creation_denied: 'Bạn không có quyền tạo dự án cho công ty và đơn vị đã chọn.',
      reason_in_use: 'Lý do đã được dùng trong hồ sơ. Hãy giữ lại lý do gốc.',
      duplicate_supplier: 'Tên giao dịch, tên cũ hoặc mã số thuế đã có trong dự án.',
      norm_draft_exists: 'Dự án đã có bản nháp định mức. Mở bản nháp đó để tiếp tục.',
      norm_draft_missing: 'Bản nháp định mức không còn. Có thể người khác đã trình duyệt hoặc bỏ bản nháp.',
      norm_draft_has_errors: 'Bản nháp còn lỗi. Mở mục Kiểm tra để xử lý trước khi trình duyệt.',
      norm_draft_outdated: 'Đã có phiên bản định mức mới hơn. Cập nhật bản nháp trước khi trình duyệt.',
      norm_draft_current: 'Bản nháp đã theo phiên bản mới nhất.',
      norm_is_pending: 'Phiên bản mới nhất đang chờ duyệt bổ sung hoặc áp giá. Chờ kết quả hoặc thu hồi trước khi sửa.',
      norm_change_reason_required: 'Ghi nội dung điều chỉnh trước khi trình duyệt.',
      norm_replace_required: 'Có dòng đã phát sinh đề xuất mua hàng. Bấm Đổi mã trên dòng đó để giữ phần đã mua ở mã cũ.',
      norm_replace_same_material: 'Mã mới trùng mã hiện tại.',
      norm_replace_requires_split: 'Dòng đã có đề xuất mua hàng. Chỉ phần chưa mua được chuyển sang mã mới.',
      norm_replace_nothing_left: 'Toàn bộ khối lượng của dòng đã có đề xuất mua hàng, không còn phần để đổi mã.',
      norm_line_in_use: 'Có dòng đã phát sinh đề xuất mua hàng bị xóa hoặc đổi mã. Khôi phục dòng đó, hoặc dùng Thay mã vật tư.',
      norm_no_codes_to_create: 'Không còn mã nào cần tạo. Dòng đã có mã, hoặc còn thiếu mã, đơn vị tính.',
      norm_price_denied: 'Bạn chưa có quyền ghi đơn giá định mức.',
      invalid_norm_groups: 'Cấu trúc hạng mục không hợp lệ hoặc quá 6 cấp.',
      invalid_norm_lines: 'Danh sách dòng định mức không hợp lệ hoặc vượt giới hạn.',
      norm_allocation_required: 'Có mã nằm ở nhiều dòng định mức. Chọn dòng định mức cho từng dòng đề xuất.',
      norm_allocation_stale: 'Dòng định mức đã chọn không còn trong phiên bản đang áp dụng. Chọn lại.',
      norm_allocation_total: 'Tổng phân bổ vào các dòng định mức phải bằng số lượng đề xuất.',
      norm_allocation_mixed: 'Chỉ gộp được các dòng định mức cùng mã, cùng quy cách và cùng đơn vị tính.',
      invalid_norm_allocation: 'Phân bổ vào dòng định mức không hợp lệ.',
      material_code_conflict: 'Có mã đã tồn tại trong danh mục. Bấm Liên kết lại danh mục.',
      code_request_pending: 'Có mã đang chờ duyệt ở một đề nghị khác.',
      stale_version: 'Dữ liệu vừa được người khác thay đổi. Tải lại trước khi tiếp tục.',
      workbook_already_imported: 'Tệp này đã được nhập vào công trình.',
      workbook_validation_failed: 'Tệp còn lỗi. Hãy xem trước và sửa từng dòng lỗi.',
      norm_not_approved: 'Công trình chưa có định mức đã duyệt.',
      invalid_unit: 'Đơn vị tính không hợp lệ hoặc dài quá 80 ký tự.',
      norm_material_mapping_required: 'Định mức đã duyệt còn vật tư chưa liên kết. Cần đối soát trước khi trình ký đề xuất.',
      confirm_over_norm: 'Khối lượng vượt định mức. Cần xác nhận và ghi lý do.',
      proposal_self_sign: 'Người trình không thể ký đề xuất của mình. Chọn người khác có quyền ở bước duyệt.',
      invalid_signers: 'Chọn đủ người duyệt khác nhau cho các bước ký.',
      ineligible_signer: 'Người được chọn không còn quyền ký ở bước này trong dự án.',
      proposal_variance_reason_required: 'Bổ sung lý do cho từng dòng vật tư ngoài hoặc vượt định mức trước khi trình ký.',
      project_norm_policy_unresolved: 'Dự án chưa xác định có áp dụng định mức hay không.',
      signature_required: 'Chọn chữ ký cá nhân hiện hành rồi gửi lại.',
      supplier_bank_profile_required: 'Nhà cung cấp còn thiếu tài khoản hoặc ngân hàng.',
      receipt_requester_only: 'Chỉ người lập đề xuất hoặc người quản lý dự án được xác nhận nhận hàng.',
      line_already_received: 'Vật tư này đã được xác nhận nhận hàng.',
      approved_quote_unresolved: 'Dòng vật tư cần có đúng một báo giá đã duyệt.',
      approved_quote_overlap: 'Số lượng của bảng vượt phần còn lại sau khi tính các bảng đã duyệt. Sửa số lượng mua hoặc giữ bảng để đối chiếu.',
      completed_lines_draft_only: 'Dòng đã giao hoặc đã nhận chỉ được lưu bảng giá để đối chiếu.',
      line_tracking_closed: 'Có dòng đã hủy hoặc đã xác nhận nhận hàng. Chọn lại các dòng còn xử lý được.',
      legacy_quotation_reconciliation_required: 'Hồ sơ Legacy cần đối soát trước khi tiếp tục ký duyệt trên ERP.',
      legacy_quotation_line_set_required: 'Phiên bản tiếp tục trên ERP phải giữ các dòng vật tư đã đối soát từ Legacy.',
      approval_withdraw_requires_unprocessed_round: 'Chỉ thu hồi lượt trình hiện tại khi chưa có bước nào được xử lý.',
      selected_quote_incomplete: 'Bổ sung đủ giá và điều khoản của nhà cung cấp được chọn trước khi trình ký.',
      payment_not_approved_or_confirmed: 'Chỉ ghi chi phiếu đã duyệt và có xác nhận.',
      report_period_or_scope_too_large: 'Hãy thu hẹp công trình hoặc khoảng thời gian báo cáo.',
      approval_inbox_limit_exceeded: 'Hộp thư vượt giới hạn tải hiện tại (500 bước ký).',
    };
    const problem = workbookProblem(code, detail);
    super(reasons[code] ?? (problem && problemText(problem)) ?? messages[status] ?? 'Không thể kết nối hoặc xử lý yêu cầu. Vui lòng thử lại.');
  }
}

async function call(path: string, method: string, body?: unknown, key?: string, signal?: AbortSignal, contentType?: string) {
  const headers: Record<string, string> = { Accept: 'application/json' };
  if (method !== 'GET') headers['X-CSRF-TOKEN'] = await csrfToken(signal);
  if (key) headers['Idempotency-Key'] = key;
  if (body !== undefined) headers['Content-Type'] = contentType ?? (body instanceof File ? xlsx : 'application/json');
  const response = await fetch('/api/procurement' + path, {
    method, signal, cache: 'no-store', credentials: 'same-origin', headers,
    body: body === undefined || body instanceof File ? body : JSON.stringify(body),
  });
  if (!response.ok) {
    if (response.status === 400 || response.status === 401) clearCsrf();
    const error = await response.json().catch(() => ({})) as { code?: string } & WorkbookDetail;
    throw new ProcurementError(response.status, error.code ?? '', error);
  }
  return response;
}

export function query(params: Record<string, string | number | boolean | null | undefined>) {
  const search = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) if (value !== undefined && value !== null && value !== '') search.set(key, String(value));
  return search.size ? '?' + search : '';
}

export function useProcurement<T>(path: string | null, enabled = true, { retryTransient = false, keepPrevious = false } = {}) {
  const session = useSession();
  return useQuery({
    queryKey: ['procurement', session.data?.user.id, path], enabled: enabled && Boolean(path && session.data && !session.data.user.mustChangePassword),
    queryFn: ({ signal }) => readProcurement<T>(path!, signal),
    retry: retryTransient
      ? (failures, error) => failures === 0 && (error instanceof ProcurementError ? error.status >= 500 : error instanceof TypeError)
      : false,
    placeholderData: keepPrevious ? (previous, last) => last?.queryKey[1] === session.data?.user.id ? previous : undefined : undefined,
  });
}

export async function readProcurement<T>(path: string, signal?: AbortSignal): Promise<T> {
  return (await call(path, 'GET', undefined, undefined, signal)).json() as Promise<T>;
}

export function useWorkspace() {
  const moduleEnabled = useSession().data?.moduleAccess?.procurement === true;
  return useProcurement<Workspace>('/workspace', moduleEnabled);
}
export const permits = (project: Project | undefined, action: string, projectOnly = false) =>
  Boolean(project?.grants.some(grant => grant.key === action && (!projectOnly || grant.reach === 'Project')));
export const canCreateProposal = (project: Project | undefined) => project?.grants.some(grant =>
  grant.key === 'proposal.write' && (grant.reach === 'Project' || grant.reach === 'Owner')) === true;

export async function command(request: Request, key: string): Promise<Outcome> {
  return (await call(request.path, request.method ?? 'POST', request.body, key)).json() as Promise<Outcome>;
}

export async function previewFile<T>(path: string, file: File): Promise<T> {
  // The browser refuses a file that was saved again after it was chosen. The request itself would only say that the network failed.
  await file.slice(0, 1).arrayBuffer().catch(() => { throw new ProcurementError(0, 'workbook_file_changed'); });
  return (await call(path, 'POST', file)).json() as Promise<T>;
}

export async function previewCode<T>(path: string, body: unknown, signal: AbortSignal): Promise<T> {
  return (await call(path, 'POST', body, undefined, signal)).json() as Promise<T>;
}

export async function uploadDocument(path: string, file: File, key: string) {
  await call(path, 'PUT', file, key, undefined, file.type);
}

export async function documentBytes(path: string) {
  return (await call(path, 'GET')).blob();
}

export const download = async (path: string, name: string) => saveBlob(await documentBytes(path), name);

export function saveBlob(blob: Blob, name: string) {
  const href = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = href;
  a.download = name;
  a.click();
  window.setTimeout(() => URL.revokeObjectURL(href), 1000);
}
