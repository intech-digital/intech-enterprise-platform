export interface Health { status: string; postgres?: string; redis?: string; version?: string }
export class ApiError extends Error {
  constructor(public readonly status: number) { super('Không thể kết nối dịch vụ. Vui lòng thử lại.'); }
}
// Same-origin calls only; Vite proxies to the isolated Local API. Never accept arbitrary remote API URLs.
export async function getHealth(path: '/health/live' | '/health/ready', signal?: AbortSignal): Promise<Health> {
  const response = await fetch(path, { signal, cache: 'no-store', headers: { Accept: 'application/json' } });
  const data: unknown = await response.json().catch(() => null);
  if (typeof data !== 'object' || data === null || !('status' in data) || typeof data.status !== 'string') throw new ApiError(response.status);
  if (!response.ok && response.status !== 503) throw new ApiError(response.status);
  return data as Health;
}
