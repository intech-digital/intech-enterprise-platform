import { useEffect, useState, type ReactNode, type RefObject } from 'react';
import { Box, Button, Paper, Popper, Typography } from '@mui/material';
import { query, useProcurement, type Page } from './api';
import { number } from './shared';

/** A material that a norm line can use. Without an id it comes from the company library and joins the project when the norm is saved. */
export interface CatalogMaterial { id: string | null; code: string; name: string; unit: string | null; specification?: string | null; brand?: string | null; origin?: string | null }
export const materialKey = (row: CatalogMaterial) => row.id ?? row.code + '|' + (row.unit ?? '');
export const sourceLabel = (row: CatalogMaterial) => row.id ? 'Đã có trong dự án' : 'Thư viện công ty';

export function useSettled<T>(value: T, delay = 180) {
  const [settled, setSettled] = useState(value);
  useEffect(() => { const timer = window.setTimeout(() => setSettled(value), delay); return () => window.clearTimeout(timer); }, [value, delay]);
  return settled;
}
/** Project catalog and company library in one list, best match first. */
export const useMaterialOptions = (project: string, search: string, { limit = 50, offset = 0, enabled = true } = {}) =>
  useProcurement<Page<CatalogMaterial> & { approximate: boolean }>('/projects/' + project + '/material-options' + query({ search, limit, offset }), enabled, { keepPrevious: true });

export interface SuggestProps {
  text: string; anchor: HTMLElement;
  /** Receives the keys typed in the cell first; true when the list used the key. */
  keys: RefObject<((key: string) => boolean) | null>;
  active: (id?: string) => void; done: () => void;
}
const listId = 'norm-suggestions';
/** Suggestions under a cell while someone types a code or a description. */
export function MaterialSuggest({ project, text, anchor, keys, active, exact, pick, more }: SuggestProps & {
  project: string; exact: boolean; pick: (material: CatalogMaterial) => void; more: () => void;
}) {
  const term = useSettled(text.trim());
  const found = useMaterialOptions(project, term, { limit: 8, enabled: term.length > 1 });
  const [at, setAt] = useState(-1);
  const current = term.length > 1 && term === text.trim() && !found.isPlaceholderData ? found.data : undefined;
  const items = (term.length > 1 ? found.data?.items : undefined) ?? [];
  const place = at < items.length ? at : -1;
  useEffect(() => { active(place < 0 ? undefined : listId + '-' + place); }, [active, place]);
  useEffect(() => {
    keys.current = key => {
      if (key === 'ArrowDown' || key === 'ArrowUp') { if (!items.length) return false; setAt(key === 'ArrowDown' ? (place + 1) % items.length : place <= 0 ? items.length - 1 : place - 1); return true; }
      if (key !== 'Enter' && key !== 'Tab') return false;
      // A code typed in full takes its entry, so the description and the unit come along.
      const same = exact ? current?.items.filter(row => row.code.toUpperCase() === text.trim().toUpperCase()) : undefined;
      const chosen = items[place] ?? (same?.length === 1 ? same[0] : undefined);
      if (chosen) pick(chosen);
      return Boolean(chosen);
    };
    return () => { keys.current = null; };
  });
  const note = (children: ReactNode) => <Typography variant="caption" component="div" role="status" color="text.secondary" sx={{ px: 1.25, py: .75 }}>{children}</Typography>;
  return <Popper open anchorEl={anchor} placement="bottom-start" sx={{ zIndex: 'modal' }}>
    <Paper elevation={6} onMouseDown={event => event.preventDefault()} sx={{ width: 'min(620px, 94vw)', mt: .5, overflow: 'hidden', border: 1, borderColor: 'divider' }}>
      {term.length < 2 ? note('Gõ mã hoặc nội dung để tìm trong thư viện vật tư.') : found.error ? note('Chưa tìm được. Vẫn có thể nhập mã trực tiếp.') : !found.data ? note('Đang tìm…')
        : !items.length ? note('Không có mã phù hợp trong thư viện công ty.') : <>
          {found.data.approximate && note('Không có mã khớp hoàn toàn. Các mã gần giống:')}
          <Box role="listbox" id={listId} aria-label="Gợi ý vật tư" sx={{ maxHeight: 320, overflow: 'auto' }}>
            {items.map((row, index) => <Box key={materialKey(row)} id={listId + '-' + index} role="option" aria-selected={index === place} onClick={() => pick(row)}
              ref={(element: HTMLElement | null) => { if (index === place) element?.scrollIntoView?.({ block: 'nearest' }); }}
              sx={{ display: 'grid', gridTemplateColumns: 'minmax(0, 190px) minmax(0, 1fr) 56px', columnGap: 1.25, px: 1.25, py: .75, cursor: 'pointer', fontSize: 13, borderBottom: 1, borderColor: 'divider', bgcolor: index === place ? 'primary.light' : undefined, '&:hover': { bgcolor: 'action.hover' } }}>
              <Box component="span" sx={{ fontWeight: 600, overflowWrap: 'anywhere', fontFeatureSettings: '"calt" 0' }}>{row.code}</Box>
              <span>{row.name}<Typography component="span" display="block" variant="caption" color="text.secondary">{sourceLabel(row)}</Typography></span>
              <span>{row.unit ?? '—'}</span></Box>)}</Box></>}
      <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, px: .5, borderTop: 1, borderColor: 'divider', bgcolor: 'background.default' }}>
        <Button size="small" tabIndex={-1} onClick={more}>{found.data && found.data.count > items.length ? 'Xem cả ' + number(found.data.count) + ' kết quả' : 'Mở cửa sổ tìm vật tư'}</Button>
        <Typography variant="caption" color="text.secondary" sx={{ ml: 'auto', pr: 1, display: { xs: 'none', sm: 'block' } }}>↑ ↓ chọn, Enter dùng mã</Typography></Box>
    </Paper></Popper>;
}
