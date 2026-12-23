import { useQuery } from '@tanstack/react-query';
import { clearCsrf, coreApi, csrfToken, CoreError } from '../core-api';
import { useSession } from '../session';
import { decodeSalesJson } from './money';
import type { Capabilities, Catalogs, Lookups } from './contracts';
export const salesApi = <T,>(path: string, method = 'GET', body?: unknown, version?: number, signal?: AbortSignal): Promise<T> => coreApi<T>('/api/sales' + path, method, body, version, decodeSalesJson, signal);
export function queryString(values: Record<string, string | number | boolean | null | undefined>): string {
  const params = new URLSearchParams(); Object.entries(values).forEach(([key, value]) => { if (value != null && value !== '') params.set(key, String(value)); }); return '?' + params.toString();
}
export function useSalesQuery<T>(key: readonly unknown[], path: string, enabled = true, pollMs:number|false=false,
  keepPrevious?: (previousKey: readonly unknown[]) => boolean) {
  const session = useSession();
  const userId = session.data?.user.id;
  return useQuery({
    queryKey: ['sales', userId, ...key],
    queryFn: ({ signal }) => salesApi<T>(path, 'GET', undefined, undefined, signal),
    enabled: !!session.data && !session.data.user.mustChangePassword && enabled,
    retry: false, refetchInterval: pollMs,
    placeholderData: keepPrevious ? (previous, query) =>
      query && query.queryKey[1] === userId && keepPrevious(query.queryKey) ? previous : undefined : undefined,
  });
}
export const useLookups = () => useSalesQuery<Lookups>(['lookups'], '/lookups');
export const useCatalogs = () => useSalesQuery<Catalogs>(['catalogs'], '/catalogs');
export const useCapabilities = (kind?: 'customers' | 'opportunities', id?: string) => useSalesQuery<Capabilities>(['capabilities', kind, id], '/capabilities' + (id ? queryString({ [kind === 'customers' ? 'customerId' : 'opportunityId']: id }) : ''));
export function salesError(error: Error | null): string {
  if (error instanceof CoreError) {
    if (error.status === 409) return error.code === 'core_request_rejected' ? 'Dữ liệu trùng hoặc hồ sơ không còn ở trạng thái cho phép. Kiểm tra tên, mã số thuế và tải lại dữ liệu.' : error.detail || 'Thao tác không phù hợp trạng thái hiện tại.';
    if (error.status === 412) return 'Hồ sơ đã được người khác cập nhật. Nội dung bạn nhập vẫn được giữ. Tải bản mới, đối chiếu rồi nhập lại thay đổi; hệ thống chưa ghi đè dữ liệu.';
    if (error.status === 404) return 'Không tìm thấy hồ sơ trong phạm vi của bạn.';
    if (error.status === 503) return 'Dịch vụ chưa sẵn sàng. File hoặc AI chưa được cấu hình và kiểm chứng; dữ liệu chưa được lưu thành công.';
    return error.detail || error.message;
  }
  return error?.message || 'Không thể kết nối. Kiểm tra dịch vụ và thử lại.';
}
export async function uploadSalesFile(path: string, file: File, version?: number): Promise<void> {
  const signal = AbortSignal.timeout(45000);
  const token = await csrfToken(signal);
  const headers: Record<string, string> = {
    'X-CSRF-TOKEN': token, 'X-File-Name': encodeURIComponent(file.name), 'Content-Type': file.type || 'application/octet-stream',
  };
  if (version !== undefined) headers['If-Match'] = `"${version}"`;
  const response = await fetch('/api/sales' + path, { method: 'POST', credentials: 'same-origin', cache: 'no-store', headers, signal, body: file });
  if (!response.ok) {
    if (response.status === 400 || response.status === 401) clearCsrf();
    const problem = await response.json().catch(() => ({})) as { code?: string; title?: string };
    throw new CoreError(response.status, problem.code, problem.title);
  }
}
