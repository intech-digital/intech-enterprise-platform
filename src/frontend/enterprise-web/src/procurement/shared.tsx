import { isValidElement, useEffect, useId, useLayoutEffect, useRef, useState, type FormEvent, type ReactNode } from 'react';
import { Alert, Box, Button, Divider, Drawer, GlobalStyles, IconButton, Link, MenuItem, Paper, Stack, SvgIcon, Table, TableBody, TableCell, TableContainer, TableHead, TableRow, TableSortLabel, TextField, Typography, type TextFieldProps } from '@mui/material';
import { Link as RouterLink, useLocation } from 'react-router-dom';
import { useIsMutating, useMutation, useQueryClient } from '@tanstack/react-query';
import LoadingState from '../LoadingState';
import { EmptyState, StatusIndicator } from '../ui/feedback';
import { useOverflow, type Sort } from '../ui/DataTable';
import { InTableToolsSlot, readHidden, TableTools, TableToolsSlot, writeHidden } from '../ui/TableTools';
import { srOnly, type Tone } from '../ui/tokens';
import { openRecordDetails, recordDetailsStyle } from '../recordDetails';
import { command, download, ProcurementError, type Choice, type Outcome, type Request } from './api';

export { PageHeader } from '../ui/layout';

/** `repeated` hides the heading bar when the page title already says the same; the section keeps its accessible name. */
export function Section({ title, children, anchor, repeated }: { title: string; children: ReactNode; anchor?: string; repeated?: boolean }) {
  const id = useId();
  const [tools, setTools] = useState<HTMLElement | null>(null);
  return <Paper component="section" id={anchor} tabIndex={anchor ? -1 : undefined} aria-labelledby={id} variant="outlined"
    sx={{ borderRadius: 2, position: 'relative', overflow: 'clip', minWidth: 0, scrollMarginTop: 16 }}>
    <Stack direction="row" alignItems="center" justifyContent="space-between" gap={1} sx={repeated ? { position: 'absolute', top: 14, right: 16, zIndex: 1 } : { px: { xs: 1.75, md: 2 }, py: .75, minHeight: 44 }}>
      <Typography id={id} component="h2" variant="h6" sx={repeated ? srOnly : undefined}>{title}</Typography>
      <Box ref={setTools} className="no-print" sx={{ flex: 'none', '&:empty': { display: 'none' } }}/>
    </Stack>
    {!repeated && <Divider/>}<TableToolsSlot value={tools}><Stack gap={1.5} sx={{ p: { xs: 1.5, md: 2 } }}>{children}</Stack></TableToolsSlot>
    {anchor && <SectionNavigation anchor={anchor}/>}
  </Paper>;
}

function SectionNavigation({ anchor }: { anchor: string }) {
  const { hash, key } = useLocation();
  useEffect(() => {
    if (hash !== '#' + anchor) return;
    const section = document.getElementById(anchor);
    section?.focus({ preventScroll: true });
    section?.scrollIntoView({ block: 'start' });
  }, [anchor, hash, key]);
  return null;
}
export function ProcurementIcon({ path }: { path: string }) {
  return <SvgIcon fontSize="small"><path d={path} fill="none" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round"/></SvgIcon>;
}

export function DetailButton({ children, onClick, rowAction = true }: { children: ReactNode; onClick: () => void; rowAction?: boolean }) {
  return <Button data-record-detail={rowAction || undefined} size="small" onClick={onClick} aria-haspopup="dialog" sx={{ textAlign: 'left', justifyContent: 'flex-start', px: 0, minWidth: 0 }}
    endIcon={<ProcurementIcon path="m9 6 6 6-6 6"/>}>{children}</Button>;
}

export function FormGrid({ children }: { children: ReactNode }) {
  return <Box sx={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(min(100%, 16rem), 1fr))',
    gap: 2, width: '100%', maxWidth: '48rem', '& > *': { minWidth: 0 } }}>{children}</Box>;
}

export function RecordFacts({ fields }: { fields: [string, ReactNode][] }) {
  return <Box component="dl" sx={{ m: 0, display: 'grid', columnGap: 3, rowGap: 1.25,
    gridTemplateColumns: { xs: 'repeat(2, minmax(0, 1fr))', sm: 'repeat(auto-fill, minmax(min(100%, 11rem), 1fr))' } }}>
    {fields.map(([label, value]) => <Box key={label} sx={{ minWidth: 0 }}>
      <Typography component="dt" variant="body2" color="text.secondary">{label}</Typography>
      <Typography component="dd" sx={{ m: 0, mt: .25, fontWeight: 600, overflowWrap: 'anywhere' }}>{value ?? '—'}</Typography>
    </Box>)}
  </Box>;
}

export function DetailDrawer({ title, subtitle, badge, open, close, wide, workspace, printable, footer, navigation, children }: {
  title: string; subtitle?: string; badge?: ReactNode; open: boolean; close: () => void; wide?: boolean; workspace?: boolean; printable?: boolean;
  footer?: ReactNode; navigation?: ReactNode; children: ReactNode;
}) {
  const id = useId();
  return <Drawer anchor="right" open={open} onClose={close} slotProps={{ backdrop: { sx: { bgcolor: 'rgba(15, 23, 42, .34)' } },
    root: { className: printable ? 'procurement-print-drawer' : undefined }, paper: {
    role: 'dialog', 'aria-modal': true, 'aria-labelledby': id, sx: { width: { xs: '100%', sm: navigation || workspace ? '100%' : wide ? 860 : 620,
        md: workspace ? 1360 : navigation ? 1040 : wide ? 860 : 620 },
      '--erp-sticky-top': navigation ? '0px' : subtitle ? '71px' : '59px', maxWidth: { sm: navigation ? '100vw' : '92vw', md: '94vw' }, bgcolor: 'background.default', ...(navigation && { overflow: 'hidden' }) },
  } }}>
    {printable && open && <GlobalStyles styles={{ '@media print': {
      'body': { overflow: 'visible !important' },
      'body > :not(.procurement-print-drawer)': { display: 'none !important' },
      '.procurement-print-drawer, .procurement-print-drawer .MuiDrawer-paper': {
        position: 'static', width: '100%', maxWidth: 'none', overflow: 'visible', boxShadow: 'none', background: 'white',
      },
      '.procurement-print-drawer .MuiBackdrop-root, .procurement-print-drawer .no-print, .procurement-print-drawer button': { display: 'none' },
    } }}/>}
    <Stack component="header" direction="row" gap={1} justifyContent="space-between" alignItems="flex-start"
      sx={{ position: 'sticky', top: 0, zIndex: 4, px: { xs: 2, md: 3 }, py: 1.5, bgcolor: 'background.paper', borderBottom: 1, borderColor: 'divider' }}>
      <Box>
        <Stack direction="row" alignItems="center" gap={1} flexWrap="wrap">
          <Typography component="h2" id={id} variant="h6" fontWeight={800} sx={{ overflowWrap: 'anywhere' }}>{title}</Typography>{badge}
        </Stack>
        {subtitle && <Typography variant="body2" color="text.secondary">{subtitle}</Typography>}
      </Box>
      <IconButton aria-label="Đóng chi tiết" onClick={close}><ProcurementIcon path="M6 6l12 12M18 6 6 18"/></IconButton>
    </Stack>
    {navigation ? <Box sx={{ display: 'grid', gridTemplateColumns: { xs: 'minmax(0,1fr)', md: '214px minmax(0,1fr)' },
      gridTemplateRows: { xs: 'auto minmax(0,1fr)', md: 'minmax(0,1fr)' }, flex: 1, minHeight: 0 }}>
      <Box sx={{ overflow: 'auto', bgcolor: 'background.paper', borderColor: 'divider', borderBottom: { xs: 1, md: 0 },
        borderRight: { md: 1 } }}>{navigation}</Box>
      <Stack gap={2} sx={{ overflow: 'auto', p: { xs: 2, md: 3 }, minWidth: 0, minHeight: 0 }}>{children}</Stack>
    </Box> : <Stack gap={2} sx={{ px: { xs: 2, md: 3 }, py: 2, minWidth: 0 }}>{children}</Stack>}
    {footer && <Stack component="footer" className="no-print" direction="row" flexWrap="wrap" gap={1.5} justifyContent="flex-end"
      sx={{ position: 'sticky', bottom: 0, mt: 'auto', px: { xs: 2, md: 3 }, py: 1.5, bgcolor: 'background.paper', borderTop: 1, borderColor: 'divider' }}>
      {footer}
    </Stack>}
  </Drawer>;
}

export function Pending({ loading, error, retry }: { loading?: boolean; error?: Error | null; retry?: () => void }) {
  if (loading) return <LoadingState compact label="Đang tải dữ liệu mua hàng"/>;
  if (!error) return null;
  return <Alert severity="error" action={error instanceof ProcurementError && error.status === 401
    ? <Button component={RouterLink} to="/login" color="inherit">Đăng nhập lại</Button>
    : retry && <Button color="inherit" onClick={retry}>Tải lại</Button>}>{error.message}</Alert>;
}

const isAmount = (cell: ReactNode) => typeof cell === 'number' || typeof cell === 'string' && /^-?[\d.]+(?:,\d+)?(?:\s?(?:₫|%))?$/.test(cell) && !/^(?:0\d|\d{7,}$)/.test(cell);
const isCode = (cell: ReactNode) => typeof cell === 'string' && /^[\p{Lu}\d]+(?:[-/.][\p{Lu}\d]+)+$/u.test(cell) && cell.length <= 24;

/** The words a cell shows, for ordering and for keeping codes on one line. */
function cellText(cell: ReactNode): string {
  if (cell == null || typeof cell === 'boolean') return '';
  if (typeof cell === 'string' || typeof cell === 'number') return String(cell);
  if (Array.isArray(cell)) return cell.map(cellText).join(' ');
  if (!isValidElement<{ value?: unknown; children?: ReactNode }>(cell)) return '';
  return cell.type === Status ? statusLabel(cell.props.value as string) : cellText(cell.props.children);
}
function sortValue(cell: ReactNode): string | number {
  const text = cellText(cell);
  if (text === '—') return '';
  if (typeof cell === 'number') return cell;
  if (isAmount(text)) return Number(text.replace(/[^\d,-]/g, '').replace(',', '.'));
  return text.replace(/^(\d{2})\/(\d{2})\/(\d{4})$/, '$3-$2-$1');
}

/** `sortable` is only for tables that hold every row; a paged list is ordered by the server. */
export function Register<T>({ title, rows: source, headings: allHeadings, render: renderAll, rowKey, sticky, stickyFirst = true, compact, editable, sortable }: {
  title: string; rows: T[]; headings: string[]; render: (row: T, index: number) => ReactNode[]; rowKey: (row: T) => string;
  sticky?: boolean; stickyFirst?: boolean; compact?: boolean; editable?: { widths: (number | undefined)[]; minWidth: number }; sortable?: boolean;
}) {
  const { ref, overflow } = useOverflow();
  const [sort, setSort] = useState<Sort>();
  const [hidden, setHidden] = useState(() => new Set(readHidden('register.' + title)));
  const customizable = !editable && allHeadings.length >= 7;
  const kept = allHeadings.map((_, index) => index).filter(index => !customizable || index === 0 || !hidden.has(allHeadings[index]));
  const headings = kept.map(index => allHeadings[index]);
  const sortColumn = sortable && sort ? allHeadings.indexOf(sort.id) : -1;
  const all = source.map((row, index) => ({ row, cells: renderAll(row, index) }));
  if (sortColumn >= 0) all.sort((a, b) => {
    const [x, y] = [sortValue(a.cells[sortColumn]), sortValue(b.cells[sortColumn])];
    if (x === '' || y === '') return x === y ? 0 : x === '' ? 1 : -1;
    return (sort?.desc ? -1 : 1) * (typeof x === 'number' && typeof y === 'number' ? x - y : String(x).localeCompare(String(y), 'vi', { numeric: true }));
  });
  const rows = all.map(item => item.row);
  // Without horizontal overflow the page scrolls and the header sticks to it; otherwise keep one bounded scroll area.
  const free = !overflow && !editable;
  const cells = all.map(item => kept.map(index => item.cells[index]));
  // Amounts and counts line up on the right when every filled cell of the column is a number.
  const numeric = headings.map((_, index) => !editable && index > 0 && cells.some(row => isAmount(row[index])) && cells.every(row => row[index] == null || row[index] === '—' || isAmount(row[index])));
  if (!rows.length) return <Box ref={ref} sx={{ border: 1, borderColor: 'divider', borderRadius: 1.5 }}><EmptyState title="Chưa có dữ liệu trong phạm vi này."/></Box>;
  const firstColumn = sticky && stickyFirst ? { position: 'sticky', left: 0, zIndex: 1, bgcolor: 'background.paper', borderRight: 1, borderColor: 'divider' } : {};
  return <><InTableToolsSlot>{customizable && <TableTools label={title} columns={allHeadings.slice(1).filter(Boolean).map(label => ({ id: label, label }))} hidden={hidden}
    onHidden={next => { setHidden(new Set(next)); writeHidden('register.' + title, next); }}/>}</InTableToolsSlot>
  <TableContainer ref={ref} sx={{ border: free ? 0 : 1, borderColor: 'divider', borderRadius: free ? 0 : 1.5, maxHeight: sticky && !free ? '70vh' : undefined, minWidth: 0,
    ...(free && { overflow: 'visible', '& .MuiTableCell-stickyHeader': { top: 'var(--erp-sticky-top, 0px)' } }),
    '@media print': { maxHeight: 'none', overflow: 'visible', '& .MuiTableCell-stickyHeader, & th:first-of-type, & td:first-of-type': { position: 'static' } },
  }} tabIndex={0} role="region" aria-label={title}>
    <Table stickyHeader={sticky} size="small" aria-label={title}
      sx={editable ? { minWidth: editable.minWidth, tableLayout: 'fixed' } : undefined}>
      {editable && <colgroup>{editable.widths.map((width, index) => <col key={index} style={{ width }}/>)}</colgroup>}
      <TableHead><TableRow>
      {headings.map((label, index) => <TableCell key={index} align={numeric[index] ? 'right' : undefined} sx={{ whiteSpace: 'nowrap', ...(index === 0 && sticky ? { ...firstColumn, zIndex: 3 } : {}) }}
        sortDirection={sortable && sort?.id === label ? sort.desc ? 'desc' : 'asc' : undefined}>
        {sortable && label ? <TableSortLabel active={sort?.id === label} direction={sort?.id === label && sort.desc ? 'desc' : 'asc'}
          onClick={() => setSort({ id: label, desc: sort?.id === label && !sort.desc })}>{label}</TableSortLabel> : label}</TableCell>)}
    </TableRow></TableHead><TableBody>{rows.map((row, rowIndex) => <TableRow key={rowKey(row)}
      onClick={editable ? undefined : openRecordDetails} sx={editable ? undefined : recordDetailsStyle}>
      {cells[rowIndex].map((cell, index) => <TableCell key={index} align={numeric[index] ? 'right' : undefined} sx={{ ...(compact && { py: 'min(var(--erp-cell-y), 5px)' }), verticalAlign: 'middle',
        // Long text keeps a readable width; the table scrolls instead of squeezing it into one word per line.
        ...(!editable && index > 0 && cellText(cell).length > 24 && { minWidth: cellText(cell).length > 60 ? 260 : 170 }),
        ...(!editable && { '& > .MuiButton-root, & .MuiChip-root': { whiteSpace: 'nowrap' } }),
        '& > .MuiFormControl-root': { minWidth: editable ? 0 : '9rem', width: editable ? '100%' : undefined, my: compact ? 0 : .5 },
        ...(editable && { '& .MuiInputBase-root': { minHeight: 40 }, '& .MuiFormHelperText-root': { mx: 0 } }),
        ...(!editable && (isCode(cell) || index === 0 && isCode(cellText(cell)) || typeof cell === 'string' && cell.length <= 18) && { whiteSpace: 'nowrap' }),
        ...(numeric[index] && { fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }),
        ...(index === 0 ? firstColumn : {}) }}>
        {typeof cell === 'number' ? number(cell) : cell ?? '—'}
      </TableCell>)}
    </TableRow>)}</TableBody></Table>
  </TableContainer></>;
}

export function Pagination({ offset, count, change, size = 25 }: { offset: number; count: number; change: (value: number) => void; size?: number }) {
  if (count <= size) return null;
  return <Stack direction="row" justifyContent="flex-end" alignItems="center" gap={.5}>
    <Typography variant="body2" color="text.secondary" sx={{ mr: .5, fontVariantNumeric: 'tabular-nums' }}>{offset + 1}–{Math.min(offset + size, count)} / {count}</Typography>
    <Button size="small" disabled={!offset} onClick={() => change(Math.max(0, offset - size))}>Trang trước</Button>
    <Button size="small" disabled={offset + size >= count} onClick={() => change(offset + size)}>Trang sau</Button>
  </Stack>;
}

export function Pick({ label, value, set, choices, all, disabled, required, helperText, error, inCell }: {
  label: string; value: string; set: (id: string) => void; choices: Choice[]; all?: string; disabled?: boolean; required?: boolean;
  helperText?: string; error?: boolean; inCell?: boolean;
}) {
  return <TextField select size="small" label={inCell ? undefined : label} value={value} onChange={e => set(e.target.value)}
    disabled={disabled} required={required} helperText={helperText} error={error} fullWidth={inCell}
    sx={{ minWidth: inCell ? 0 : { xs: 0, sm: 'min(100%, 12rem)' }, maxWidth: '100%', '& .MuiSelect-select': { minHeight: '1.5em' } }}
    slotProps={{ input: inCell ? { notched: false } : undefined, select: {
      ...(inCell && { SelectDisplayProps: { 'aria-label': label } }), MenuProps: { slotProps: { paper: { sx: { maxHeight: 'min(24rem, 65vh)',
      '& .MuiMenuItem-root': { whiteSpace: 'normal', minHeight: 40 } } } } } } }}>
    <MenuItem value="">{all ?? 'Chọn…'}</MenuItem>
    {choices.map(item => <MenuItem key={item.id} value={item.id}>{item.code && item.code !== item.name ? item.code + ' · ' : ''}{item.name}</MenuItem>)}
  </TextField>;
}

const statuses: Record<string, string> = {
  draft: 'Nháp', pending: 'Chờ duyệt', pricing: 'Chờ áp giá', approved: 'Đã duyệt', rejected: 'Từ chối',
  revoked: 'Đã thu hồi', archived: 'Đã lưu trữ', closed: 'Đã đóng', unresolved: 'Cần đối soát', late: 'Trễ',
  risk: 'Có rủi ro', done: 'Hoàn thành', empty: 'Chưa có dòng', open: 'Đang thực hiện', overdue: 'Quá hạn',
  soon: 'Sắp đến hạn', paid: 'Đã trả đủ', posted: 'Đã ghi chi', out: 'Hết hàng', low: 'Sắp hết', ok: 'Đủ tồn', none: 'Chưa có tồn',
};
export const statusLabel = (value: string | null | undefined) => value ? statuses[value] ?? value : '—';
export function Status({ value }: { value?: string | null }) {
  const tone: Tone = value === 'Đến lượt ký' ? 'warning' : value === 'approved' || value === 'done' || value === 'paid' || value === 'posted' ? 'success'
    : value === 'late' || value === 'overdue' || value === 'rejected' || value === 'out' ? 'danger'
      : value === 'pending' || value === 'pricing' || value === 'risk' || value === 'low' || value === 'soon' ? 'warning' : value === 'open' ? 'info' : 'neutral';
  return <StatusIndicator tone={tone}>{statusLabel(value)}</StatusIndicator>;
}

const vietnameseNumber = new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 8 });
export const number = (value?: number | null) => value == null ? '—' : vietnameseNumber.format(value);
export const money = (value?: number | null) => value == null ? '—' : number(value) + '\u00a0₫';
export const date = (value?: string | null) => !value ? '—' : value.slice(0, 10).split('-').reverse().join('/');
export const procLink = (to: string, text: ReactNode, rowAction = false) =>
  <Link data-record-detail={rowAction || undefined} component={RouterLink} to={to} underline="hover" sx={{ '@media(max-width:700px)': { display: 'inline-block', py: 1 } }}>{text}</Link>;
export const choice = (id: string, name: string): Choice => ({ id, name });

export function readDecimalInput(text: string): string | undefined {
  if (!/^-?[\d. ]*(?:,\d*)?$/.test(text)) return undefined;
  return text.replace(/[. ]/g, '').replace(',', '.');
}

export function showDecimalInput(value: string | number): string {
  if (typeof value === 'number') return vietnameseNumber.format(value);
  if (/^-?\d+(?:\.\d+)?e[+-]?\d+$/i.test(value))
    return new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 20 }).format(Number(value));
  const [integer, fraction] = value.split('.');
  const grouped = integer.replace(/\B(?=(\d{3})+(?!\d))/g, '.');
  return fraction === undefined ? grouped : grouped + ',' + fraction;
}

type DecimalFieldProps = Omit<TextFieldProps, 'type' | 'value' | 'onChange' | 'slotProps'> & {
  value: string | number; change: (value: string) => void; min?: number; max?: number; whole?: boolean; inputLabel?: string;
  gridCell?: { row: number; column: number };
};

export function DecimalField({ value, change, min, max, whole, inputLabel, gridCell, ...props }: DecimalFieldProps) {
  const input = useRef<HTMLInputElement>(null);
  const caret = useRef<number | null>(null);
  const display = showDecimalInput(value);
  const [edit, setEdit] = useState(0);
  const numeric = Number(value);
  const invalid = value !== '' && (!Number.isFinite(numeric) || min !== undefined && numeric < min
    || max !== undefined && numeric > max || whole && !Number.isInteger(numeric));

  useLayoutEffect(() => {
    const field = input.current;
    if (!field) return;
    field.setCustomValidity(invalid ? 'Kiểm tra lại giá trị số.' : '');
    if (caret.current === null) return;
    let position = 0;
    let significant = 0;
    while (position < display.length && significant < caret.current) {
      if (display[position] !== '.') significant++;
      position++;
    }
    field.setSelectionRange(position, position);
    caret.current = null;
  }, [display, edit, invalid]);

  return <TextField {...props} inputRef={input} value={display} slotProps={{ input: inputLabel ? { notched: false } : undefined,
    htmlInput: { inputMode: whole ? 'numeric' : 'decimal', 'aria-label': inputLabel,
      'data-quote-row': gridCell?.row, 'data-quote-column': gridCell?.column } }}
    onPaste={event => {
      const field = input.current;
      if (!field) return;
      const pasted = event.clipboardData.getData('text').trim();
      if (/^-?(?:\d+|\d{1,3}(?:\.\d{3})+)(?:,\d+)?$/.test(pasted)) return;
      event.preventDefault();
      if (!/^-?\d+\.\d+$/.test(pasted)) return;
      const start = field.selectionStart ?? display.length;
      const end = field.selectionEnd ?? start;
      const part = pasted.replace('.', ',');
      const parsed = readDecimalInput(display.slice(0, start) + part + display.slice(end));
      if (parsed === undefined) return;
      caret.current = (display.slice(0, start) + part).replaceAll('.', '').length;
      change(parsed);
      setEdit(previous => previous + 1);
    }}
    onChange={event => {
      const field = event.target as HTMLInputElement;
      const parsed = readDecimalInput(field.value);
      if (parsed === undefined) return;
      caret.current = field.value.slice(0, field.selectionStart ?? field.value.length).replace(/[. ]/g, '').length;
      change(parsed);
      setEdit(previous => previous + 1);
    }}/>;
}

const fillFormHeight = {
  display: 'flex', flexDirection: 'column', flex: '1 1 0', minHeight: 0,
  '@media print': { display: 'block' },
} as const;

export function CommandForm({ label, request, children, disabled, confirm, inline, onDone, formId, fillHeight }: {
  label: string; request: () => Request; children?: ReactNode; disabled?: boolean; confirm?: string; inline?: boolean;
  onDone?: (result: Outcome) => void; formId?: string; fillHeight?: boolean;
}) {
  const cache = useQueryClient();
  const saving = useIsMutating({ mutationKey: ['procurement', 'command'] }) > 0;
  const intent = useRef<{ request: Request; key: string } | null>(null);
  const [asked, setAsked] = useState(false);
  const result = useMutation({
    mutationKey: ['procurement', 'command'],
    mutationFn: ({ request: payload, key }: { request: Request; key: string }) => command(payload, key),
    onSuccess: async outcome => {
      intent.current = null;
      await cache.invalidateQueries({ queryKey: ['procurement'] });
      onDone?.(outcome);
    },
  });

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (cache.isMutating({ mutationKey: ['procurement', 'command'] }) > 0 || disabled) return;
    if (confirm && !asked) { setAsked(true); return; }
    const payload = request();
    const previous = intent.current;
    const sameBody = payload.body instanceof File ? payload.body === previous?.request.body : JSON.stringify(payload.body) === JSON.stringify(previous?.request.body);
    if (!previous || payload.path !== previous.request.path || payload.method !== previous.request.method || !sameBody)
      intent.current = { request: payload, key: crypto.randomUUID() };
    setAsked(false);
    result.mutate(intent.current!);
  }

  return <Box component="form" id={formId} onSubmit={submit} aria-busy={saving} sx={{ minWidth: 0, ...(fillHeight && fillFormHeight) }}>
    <Stack gap={fillHeight ? .75 : 2} sx={fillHeight ? fillFormHeight : undefined}>
      {children && (inline ? <FormGrid>{children}</FormGrid>
        : <Stack gap={fillHeight ? .75 : 2} sx={fillHeight ? fillFormHeight : undefined}>{children}</Stack>)}
      {asked && <Alert severity="warning" action={<Button color="inherit" onClick={() => setAsked(false)}>Hủy</Button>}>{confirm}</Alert>}
      {!formId && <Button variant="contained" type="submit" disabled={disabled || saving} sx={{ alignSelf: 'flex-start' }}>
        {result.isPending ? 'Đang xử lý…' : asked ? 'Xác nhận ' + label.toLowerCase() : label}
      </Button>}
      <Pending error={result.error} retry={result.error instanceof ProcurementError && [409, 412].includes(result.error.status)
        ? () => { void cache.invalidateQueries({ queryKey: ['procurement'] }); result.reset(); } : undefined}/>
      {result.isSuccess && <Alert severity="success" role="status">Đã lưu{result.data.state ? ' · ' + statusLabel(result.data.state) : ''}.</Alert>}
    </Stack>
  </Box>;
}

export function ExportButton({ path, name, disabled, children }: { path: string; name: string; disabled?: boolean; children?: ReactNode }) {
  const result = useMutation({ mutationFn: () => download(path, name) });
  return <Stack alignItems="flex-start" spacing={.5}><Button variant="outlined" disabled={disabled || result.isPending} onClick={() => result.mutate()}>{children ?? 'Xuất Excel'}</Button><Pending error={result.error}/></Stack>;
}
