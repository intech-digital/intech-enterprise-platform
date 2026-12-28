export type QuotationMode = 'new' | 'edit';

export function quotationWorkspace(pathname: string, search: string | URLSearchParams): QuotationMode | undefined {
  if (!/^\/procurement\/proposals\/[^/]+\/?$/.test(pathname)) return;
  const mode = new URLSearchParams(search).get('quoteEditor');
  if (mode === 'new' || mode === 'edit') return mode;
}
