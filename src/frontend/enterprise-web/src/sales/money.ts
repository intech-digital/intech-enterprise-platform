// Decimal values remain lexical strings from the JSON response, before JS Number can round them.
class JsonNumber { constructor(readonly source: string) {} }
const decimalKeys = new Set(['value', 'amount', 'quoteValue', 'priceAsked', 'priceOffered', 'contractValue', 'monthActual', 'ytdActual', 'yearActual', 'monthTarget', 'ytdTarget', 'yearTarget', 'pipeline', 'nearValue', 'wonValue', 'lostValue', 'totalValue', 'openValue', 'waitingValue', 'activePipeline', 'explicitWonYear', 'months', 'actualMonths']);
export function decodeSalesJson(text: string): unknown {
  const raw: unknown = JSON.parse(text, (_key: string, value: unknown, context?: { source?: string }) => {
    if (typeof value !== 'number') return value;
    if (!context?.source) throw new Error('Trình duyệt chưa hỗ trợ đọc số tiền chính xác. Vui lòng cập nhật trình duyệt.');
    return new JsonNumber(context.source);
  });
  const walk = (value: unknown, key: string): unknown => {
    if (value instanceof JsonNumber) return decimalKeys.has(key) ? value.source : Number(value.source);
    if (Array.isArray(value)) return value.map(v => walk(v, key));
    if (value && typeof value === 'object') return Object.fromEntries(Object.entries(value).map(([k, v]) => [k, walk(v, k)]));
    return value;
  };
  return walk(raw, '');
}
export function validMoney(value: string): boolean { return /^(0|[1-9]\d{0,17})(\.\d{1,2})?$/.test(value); }
export function money(value?: string | null): string {
  if (value == null || !/^\d{1,29}(?:\.\d{1,2})?$/.test(value)) return '—';
  const [whole, fraction = ''] = value.split('.');
  return new Intl.NumberFormat('vi-VN').format(BigInt(whole)) + (fraction && /[1-9]/.test(fraction) ? ',' + fraction.padEnd(2, '0') : '') + '\u00a0₫';
}
export function moneyCents(value: string): bigint {
  const [whole, fraction = ''] = value.split('.');
  return BigInt(whole) * 100n + BigInt(fraction.padEnd(2, '0'));
}
export function fromMoneyCents(cents: bigint): string {
  return `${cents / 100n}.${(cents % 100n).toString().padStart(2, '0')}`;
}
export function compactMoney(value: string): string {
  if (!/^\d{1,29}(?:\.\d{1,2})?$/.test(value)) return '—';
  const cents = moneyCents(value);
  const million = cents >= 100_000_000_000_000_000n; // one million tỷ
  const billion = cents >= 100_000_000_000n;
  if (!billion && cents < 100_000_000n) return money(value);
  const denomination = million ? 1_000_000_000_000_000n : billion ? 1_000_000_000n : 1_000_000n;
  const hundredths = (cents + denomination / 2n) / denomination;
  const remainder = (hundredths % 100n).toString().padStart(2, '0').replace(/0+$/, '');
  return new Intl.NumberFormat('vi-VN').format(hundredths / 100n) + (remainder ? ',' + remainder : '') + (million ? '\u00a0triệu\u00a0tỷ' : billion ? '\u00a0tỷ' : '\u00a0tr');
}
export function businessDate(value?: string | null): string {
  if (!value) return '—';
  if (value.includes('T')) { const date = new Date(value); return Number.isFinite(date.getTime()) ? new Intl.DateTimeFormat('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh', day: '2-digit', month: '2-digit', year: 'numeric' }).format(date) : '—'; }
  const iso = value.slice(0, 10); return /^\d{4}-\d{2}-\d{2}$/.test(iso) ? iso.split('-').reverse().join('/') : '—';
}
export function vietnamToday(): string { return new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Ho_Chi_Minh', year: 'numeric', month: '2-digit', day: '2-digit' }).format(new Date()); }
