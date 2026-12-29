import { useEffect, useState, type MouseEvent, type ReactNode } from 'react';
import { Box, Button, Checkbox, FormControlLabel, Menu, Stack, Table, TableBody, TableCell, TableHead, TablePagination, TableRow, TableSortLabel, Typography } from '@mui/material';
import { EmptyState, TableSkeleton } from './feedback';
import { color } from './tokens';

export interface Column<T> {
  id: string; label: string; render: (row: T) => ReactNode;
  sort?: (row: T) => string | number | null | undefined;
  align?: 'right'; width?: number | string; minWidth?: number; required?: boolean; hidden?: boolean;
}
export interface Sort { id: string; desc: boolean }
type Paging = { page: number; size: number; total?: number; sizes?: number[]; onPage: (page: number) => void; onSize?: (size: number) => void };
type Preference = { dense?: boolean; hidden?: string[] };

const readPreference = (key?: string): Preference => {
  try { return key ? JSON.parse(window.localStorage.getItem('intech.erp.table.' + key) ?? '{}') as Preference : {}; } catch { return {}; }
};
const interactive = 'a,button,input,label,select,textarea,summary,[role="button"],[role="checkbox"]';

/** True while the table is wider than its container. A page-level sticky header is only possible when it is not. */
export function useOverflow() {
  // State, not a ref object: an empty list has no table, so measuring must restart when the table appears.
  const [box, ref] = useState<HTMLDivElement | null>(null);
  const [overflow, setOverflow] = useState(false);
  useEffect(() => {
    const table = box?.querySelector('table');
    if (!box || !table || typeof ResizeObserver === 'undefined') return;
    const measure = () => setOverflow(table.scrollWidth > box.clientWidth + 1);
    const observer = new ResizeObserver(measure);
    observer.observe(box); observer.observe(table);
    return () => observer.disconnect();
  }, [box]);
  return { ref, overflow };
}

/** Client-side when `paging.total` is absent; otherwise `rows` is already the requested page. */
export function DataTable<T>({ label, rows, columns, rowKey, onOpen, paging, sort, onSort, selection, loading, empty, storageKey, toolbar, summary }: {
  label: string; rows: T[]; columns: Column<T>[]; rowKey: (row: T) => string; onOpen?: (row: T) => void; paging?: Paging;
  sort?: Sort; onSort?: (sort: Sort) => void; loading?: boolean; empty?: ReactNode; storageKey?: string; toolbar?: ReactNode; summary?: ReactNode;
  selection?: { selected: ReadonlySet<string>; onChange: (selected: Set<string>) => void; can?: (row: T) => boolean; label: (row: T) => string };
}) {
  const [preference, setPreference] = useState(() => readPreference(storageKey));
  const [localSort, setLocalSort] = useState<Sort>();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const { ref, overflow } = useOverflow();
  const activeSort = sort ?? localSort;
  const hidden = new Set(preference.hidden ?? columns.filter(column => column.hidden).map(column => column.id));
  const shown = columns.filter(column => column.required || !hidden.has(column.id));
  const remember = (next: Preference) => {
    setPreference(next);
    try { if (storageKey) window.localStorage.setItem('intech.erp.table.' + storageKey, JSON.stringify(next)); } catch { /* the choice still applies to this visit */ }
  };
  const getter = paging?.total === undefined ? columns.find(column => column.id === activeSort?.id)?.sort : undefined;
  const ordered = getter ? [...rows].sort((a, b) => {
    const [x, y] = [getter(a), getter(b)];
    if (x == null || x === '') return y == null || y === '' ? 0 : 1;
    if (y == null || y === '') return -1;
    const order = typeof x === 'number' && typeof y === 'number' ? x - y : String(x).localeCompare(String(y), 'vi', { numeric: true });
    return activeSort?.desc ? -order : order;
  }) : rows;
  const total = paging?.total ?? rows.length;
  const page = paging ? Math.min(paging.page, Math.max(0, Math.ceil(total / paging.size) - 1)) : 0;
  const visible = paging && paging.total === undefined ? ordered.slice(page * paging.size, (page + 1) * paging.size) : ordered;
  const selectable = selection ? visible.filter(row => selection.can?.(row) ?? true).map(rowKey) : [];
  const chosen = selectable.filter(id => selection?.selected.has(id)).length;
  const pad = preference.dense ? '4px 12px' : undefined;
  const open = (event: MouseEvent, row: T) => {
    if (!onOpen || (event.target as HTMLElement).closest(interactive) || window.getSelection()?.toString()) return;
    onOpen(row);
  };
  const toggle = (id: string, checked: boolean) => {
    const next = new Set(selection?.selected);
    if (checked) next.add(id); else next.delete(id);
    selection?.onChange(next);
  };

  return <Box sx={{ minWidth: 0 }}>
    {(toolbar || summary || storageKey) && <Stack direction="row" alignItems="center" justifyContent="space-between" flexWrap="wrap" gap={1} sx={{ px: 2, py: 1 }}>
      <Stack direction="row" alignItems="center" gap={1} flexWrap="wrap"><Typography component="div" variant="body2" color="text.secondary" role="status">{summary}</Typography>{toolbar}</Stack>
      {storageKey && <>
        <Button size="small" color="inherit" aria-haspopup="menu" aria-expanded={Boolean(anchor)} onClick={event => setAnchor(event.currentTarget)}
          sx={{ color: 'text.secondary', display: { xs: 'none', md: 'inline-flex' } }}>Tùy chỉnh bảng</Button>
        <Menu open={Boolean(anchor)} anchorEl={anchor} onClose={() => setAnchor(null)} slotProps={{ list: { 'aria-label': 'Tùy chỉnh bảng' } }}>
          <Stack sx={{ px: 2, py: .5 }}>
            <FormControlLabel label="Dòng gọn" control={<Checkbox size="small" checked={preference.dense ?? false} onChange={event => remember({ ...preference, dense: event.target.checked })}/>}/>
            {columns.filter(column => !column.required).map(column => <FormControlLabel key={column.id} label={column.label} control={<Checkbox size="small" checked={!hidden.has(column.id)}
              onChange={event => { const next = new Set(hidden); if (event.target.checked) next.delete(column.id); else next.add(column.id); remember({ ...preference, hidden: [...next] }); }}/>}/>)}
          </Stack>
        </Menu>
      </>}
    </Stack>}
    <Box ref={ref} role="region" aria-label={label} tabIndex={overflow ? 0 : undefined} sx={{ overflowX: overflow ? 'auto' : 'visible', borderTop: toolbar || summary || storageKey ? 1 : 0, borderColor: 'divider' }}>
      <Table size="small" aria-label={label} aria-busy={loading || undefined} sx={{
        '& th': { whiteSpace: 'nowrap', ...(!overflow && { position: 'sticky', top: 'var(--erp-sticky-top, 0px)', zIndex: 2 }) },
        '& td': { verticalAlign: 'middle', overflowWrap: 'anywhere', padding: pad }, '& td .MuiButton-root': { whiteSpace: 'nowrap' }, '& tbody tr:last-of-type td': { borderBottom: paging ? undefined : 0 },
        '@media(max-width:700px)': {
          '& thead': { display: 'none' }, '& tbody tr': { display: 'block', py: 1, borderBottom: `1px solid ${color.line}` },
          '& td': { display: 'grid', gridTemplateColumns: '112px minmax(0,1fr)', gap: 1, border: 0, py: .5, textAlign: 'left' },
          '& td[data-label]::before': { content: 'attr(data-label)', color: color.textMuted, fontSize: 12 },
          '& td.erp-select': { display: 'block', width: 'auto' },
        } }}>
        <TableHead><TableRow>
          {selection && <TableCell padding="checkbox"><Checkbox size="small" disabled={!selectable.length} checked={selectable.length > 0 && chosen === selectable.length}
            indeterminate={chosen > 0 && chosen < selectable.length} slotProps={{ input: { 'aria-label': 'Chọn tất cả dòng đang hiển thị' } }}
            onChange={event => { const next = new Set(selection.selected); for (const id of selectable) if (event.target.checked) next.add(id); else next.delete(id); selection.onChange(next); }}/></TableCell>}
          {shown.map(column => <TableCell key={column.id} align={column.align} sx={{ width: column.width, minWidth: column.minWidth }}
            sortDirection={activeSort?.id === column.id ? activeSort.desc ? 'desc' : 'asc' : false}>
            {column.sort ? <TableSortLabel active={activeSort?.id === column.id} direction={activeSort?.id === column.id && activeSort.desc ? 'desc' : 'asc'}
              onClick={() => { const next = { id: column.id, desc: activeSort?.id === column.id && !activeSort.desc }; if (onSort) onSort(next); else setLocalSort(next); }}>{column.label}</TableSortLabel>
              : column.label}
          </TableCell>)}
        </TableRow></TableHead>
        <TableBody>{visible.map(row => { const id = rowKey(row); return <TableRow key={id} hover={Boolean(onOpen)} selected={selection?.selected.has(id)} onClick={event => open(event, row)}
          sx={{ cursor: onOpen ? 'pointer' : undefined }}>
          {selection && <TableCell className="erp-select" padding="checkbox"><Checkbox size="small" checked={selection.selected.has(id)} disabled={!(selection.can?.(row) ?? true)}
            slotProps={{ input: { 'aria-label': 'Chọn ' + selection.label(row) } }} onChange={event => toggle(id, event.target.checked)}/></TableCell>}
          {shown.map(column => <TableCell key={column.id} data-label={column.label} align={column.align} sx={column.align === 'right' ? { fontVariantNumeric: 'tabular-nums' } : undefined}>
            <Box sx={{ minWidth: 0 }}>{column.render(row) ?? '—'}</Box></TableCell>)}
        </TableRow>; })}</TableBody>
      </Table>
      {loading && !rows.length && <TableSkeleton/>}
      {!loading && !rows.length && (empty ?? <EmptyState title="Chưa có dữ liệu trong phạm vi này"/>)}
    </Box>
    {paging && total > 0 && <TablePagination component="div" count={total} page={page} rowsPerPage={paging.size} rowsPerPageOptions={paging.onSize ? paging.sizes ?? [10, 25, 50, 100] : []}
      labelRowsPerPage="Số dòng" labelDisplayedRows={({ from, to, count }) => `${from}–${to} / ${count}`}
      getItemAriaLabel={type => type === 'next' ? 'Trang sau' : type === 'previous' ? 'Trang trước' : type}
      onPageChange={(_, value) => paging.onPage(value)} onRowsPerPageChange={event => paging.onSize?.(Number(event.target.value))}
      sx={{ '& .MuiTablePagination-toolbar': { flexWrap: 'wrap', minHeight: 48 } }}/>}
  </Box>;
}
