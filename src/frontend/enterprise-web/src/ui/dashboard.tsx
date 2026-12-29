import { useEffect, useId, useState, type ReactNode } from 'react';
import { Box, Button, ButtonBase, Chip, Collapse, IconButton, Link, Paper, Popover, Stack, SvgIcon, Table, TableBody, TableCell, TableHead, TableRow, Typography } from '@mui/material';
import { Link as RouterLink, useSearchParams } from 'react-router-dom';
import { WorkspaceIcon, type WorkspaceIconName } from '../WorkspaceIcon';
import { HorizontalBarChart, type Bar } from './charts';
import { DataTable, type Column } from './DataTable';
import { DetailDrawer } from './DetailDrawer';
import { EmptyState, ErrorState, StatusIndicator, TableSkeleton } from './feedback';
import { Card, LinkRow, PageHeader } from './layout';
import { useReportSection } from './preferences';
import { color, tones, type Tone } from './tokens';

/** Page order shared by every dashboard: heading, filters, key figures, charts and work, report centre. `busy` marks figures of the previous filter while new ones load. */
export function DashboardLayout({ header, filters, kpis, children, sections, busy }: {
  header: ReactNode; filters?: ReactNode; kpis?: ReactNode; children?: ReactNode; sections?: ReactNode; busy?: boolean;
}) {
  return <Stack gap={1.5}>
    {header}{filters}
    <Stack gap={1.5} inert={busy} aria-busy={busy || undefined} sx={{ minWidth: 0, opacity: busy ? .55 : 1, transition: 'opacity 140ms ease', '@media (prefers-reduced-motion: reduce)': { transition: 'none' } }}>
      {kpis}
      {children && <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1.5, alignItems: 'stretch' }}>{children}</Box>}
      {sections}
    </Stack>
  </Stack>;
}
/** A place on the 12-column grid. A row that is short of columns, because a figure needs a permission, is filled by the cards that are left. */
const place = (span: number) => {
  const sizes = { xs: 12, sm: span >= 5 ? 12 : 6, lg: span };
  const basis = (count: number) => `calc((100% + 12px) * ${count / 12} - 12.5px)`;
  return { minWidth: 0, flexGrow: sizes, flexShrink: 1, flexBasis: { xs: basis(sizes.xs), sm: basis(sizes.sm), lg: basis(sizes.lg) } };
};

export function DashboardHeader({ title, note, refresh, refreshing, actions }: { title: string; note?: ReactNode; refresh?: () => unknown; refreshing?: boolean; actions?: ReactNode }) {
  return <PageHeader title={title} actions={<>{actions}{refresh && <Button variant="outlined" loading={refreshing} onClick={() => { void refresh(); }}>Làm mới</Button>}</>}>{note}</PageHeader>;
}

export interface AppliedFilter { key: string; label: string; remove: () => void }

/** One bar for every filter of a dashboard: the three or four common ones in place, the others behind one button, and what applies now. */
export function DashboardFilterBar({ children, advanced, applied, reset }: { children: ReactNode; advanced?: ReactNode; applied: AppliedFilter[]; reset: () => void }) {
  return <Paper component="section" role="search" aria-label="Bộ lọc tổng quan" variant="outlined" className="no-print" sx={{ px: 1.25, py: 1, borderRadius: 2, minWidth: 0 }}>
    <Stack direction="row" flexWrap="wrap" alignItems="center" gap={1} sx={{
      // Every control in the bar has one height.
      '@media(min-width:701px)': { '& .MuiOutlinedInput-root, & .MuiButton-root:not(.erp-reset)': { height: 36, minHeight: 36, boxSizing: 'border-box' } },
      '& > .MuiTextField-root, & > .MuiAutocomplete-root': { flex: { xs: '1 1 140px', md: '0 1 auto' } } }}>
      {children}
      {advanced && <AdvancedFilterPanel>{advanced}</AdvancedFilterPanel>}
      {applied.length > 0 && <Stack direction="row" flexWrap="wrap" alignItems="center" gap={.75} role="group" aria-label="Điều kiện đang áp dụng">
        {applied.map(filter => <Chip key={filter.key} size="small" label={filter.label} onDelete={filter.remove}/>)}
        <Button className="erp-reset" size="small" onClick={reset}>Đặt lại bộ lọc</Button>
      </Stack>}
    </Stack>
  </Paper>;
}

export function AdvancedFilterPanel({ children, label = 'Bộ lọc nâng cao' }: { children: ReactNode; label?: string }) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  return <>
    <Button variant="outlined" color="inherit" aria-haspopup="dialog" aria-expanded={Boolean(anchor)} onClick={event => setAnchor(event.currentTarget)} sx={{ whiteSpace: 'nowrap' }}
      startIcon={<SvgIcon sx={{ width: 17, height: 17 }}><path d="M4 6h16M7 12h10m-7 6h4" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round"/></SvgIcon>}>{label}</Button>
    <Popover open={Boolean(anchor)} anchorEl={anchor} onClose={() => setAnchor(null)} anchorOrigin={{ vertical: 'bottom', horizontal: 'right' }} transformOrigin={{ vertical: -6, horizontal: 'right' }}
      slotProps={{ paper: { role: 'dialog', 'aria-label': label } }}>
      <Stack gap={2} sx={{ p: 2, width: 300, maxWidth: '90vw' }}>{children}
        <Button variant="contained" onClick={() => setAnchor(null)}>Xong</Button>
      </Stack>
    </Popover>
  </>;
}

const IconChip = ({ name, tone, size = 28 }: { name: WorkspaceIconName; tone?: Tone; size?: number }) => <Box component="span" aria-hidden sx={{ width: size, height: size, borderRadius: 1.25, display: 'grid', placeItems: 'center', flex: 'none',
  bgcolor: tone ? tones[tone].soft : color.brandSoft, color: tone ? tones[tone].text : color.brand }}><WorkspaceIcon name={name} size={size * .62}/></Box>;
const Meter = ({ value, tone }: { value: number; tone?: Tone }) => <Box component="span" aria-hidden sx={{ display: 'block', height: 5, borderRadius: 1, bgcolor: tone ? tones[tone].soft : color.brandSoft, overflow: 'hidden', mt: .75 }}>
  <Box component="span" sx={{ display: 'block', height: '100%', borderRadius: 1, width: Math.min(100, Math.max(0, value)) + '%', bgcolor: tone ? tones[tone].fill : color.brand }}/></Box>;

/** A headline figure. The whole card opens the list or report it was counted from. `progress` is a percentage of a real whole; `trend` is drawn only from recorded values. */
export function KpiCard({ label, value, unit, note, exact, tone, to, onClick, icon, wide, progress, trend }: {
  label: string; value: ReactNode; unit?: string; note?: ReactNode; exact?: string; tone?: Tone; to?: string; onClick?: () => void;
  icon: WorkspaceIconName; wide?: boolean; progress?: number | null; trend?: ReactNode;
}) {
  const interactive = to ? { component: RouterLink, to } : onClick ? { onClick } : { role: 'group', 'aria-label': label };
  const Tile = (to || onClick ? ButtonBase : Box) as typeof ButtonBase;
  // A long amount gets smaller type instead of breaking inside the number.
  const length = String(value).length;
  const size = length > 13 ? 18 : length > 9 ? 21 : wide ? 25 : 23;
  return <Tile {...interactive} sx={{ minWidth: 0, textAlign: 'left', display: 'flex', flexDirection: 'column', alignItems: 'stretch', justifyContent: 'flex-start', px: 1.5, py: 1.1, border: 1, borderColor: 'divider', borderRadius: 2, bgcolor: 'background.paper',
    flexGrow: { xs: 1, lg: wide ? 5 : 4 }, flexShrink: 1, flexBasis: { xs: 'calc(50% - 6px)', sm: '30%', lg: wide ? 185 : 148 }, transition: 'border-color 140ms ease, box-shadow 140ms ease', '@media (prefers-reduced-motion: reduce)': { transition: 'none' },
    ...((to || onClick) && { '&:hover': { borderColor: 'primary.main', boxShadow: '0 4px 14px rgba(15,23,42,.07)' }, '&:active': { bgcolor: 'action.hover' } }) }}>
    <Box component="span" sx={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: .75 }}>
      <Typography component="span" variant="body2" color="text.secondary" fontWeight={500} sx={{ minWidth: 0, lineHeight: 1.3 }}>{label}</Typography><IconChip name={icon} tone={tone}/></Box>
    <Box component="span" sx={{ display: 'flex', alignItems: 'flex-end', justifyContent: 'space-between', gap: 1 }}>
      <Typography component="span" title={exact} sx={{ flex: trend ? 'none' : undefined, maxWidth: '100%', fontSize: size, fontWeight: 700, lineHeight: 1.35, letterSpacing: '-.022em', overflowWrap: 'anywhere', color: tone === 'danger' ? tones.danger.text : 'text.primary' }}>
        {typeof value === 'number' ? value.toLocaleString('vi-VN') : value}{unit && <Typography component="span" variant="caption" color="text.secondary" sx={{ ml: .5, letterSpacing: 0 }}>{unit}</Typography>}</Typography>
      {trend && <Box component="span" sx={{ pb: .75, minWidth: 0, overflow: 'hidden', display: { xs: 'none', sm: 'flex' }, justifyContent: 'flex-end' }}>{trend}</Box>}</Box>
    {note && <Typography component="span" variant="caption" color="text.secondary">{note}</Typography>}
    {progress != null && <Meter value={progress} tone={tone}/>}
  </Tile>;
}
export const KpiGrid = ({ label, children }: { label: string; children: ReactNode }) => <Box component="section" aria-label={label} sx={{ display: 'flex', flexWrap: 'wrap', gap: 1.25 }}>{children}</Box>;

export interface ChartTable { head: string[]; rows: ReactNode[][] }
/** A chart with its title, its state and the same numbers as a table. `empty` explains missing data; a chart of zeros is still a chart. */
export function ChartCard({ title, note, action, children, span = 6, table, pending, error, retry, empty }: {
  title: string; note?: ReactNode; action?: ReactNode; children: ReactNode; span?: number; table?: ChartTable; pending?: boolean; error?: string; retry?: () => unknown; empty?: string | false;
}) {
  const [asTable, setAsTable] = useState(false);
  const ready = !pending && !error && !empty;
  const switchable = table && ready;
  return <Card dense title={title} sx={place(span)} action={(action || switchable) && <Stack direction="row" alignItems="center" gap={.5}>{action}
    {switchable && <IconButton size="small" aria-pressed={asTable} aria-label={(asTable ? 'Xem biểu đồ: ' : 'Xem bảng số liệu: ') + title} title={asTable ? 'Xem biểu đồ' : 'Xem bảng số liệu'} onClick={() => setAsTable(!asTable)}>
      <WorkspaceIcon name={asTable ? 'chart' : 'table'} size={17}/></IconButton>}</Stack>}>
    {note && ready && <Typography variant="caption" component="p" color="text.secondary" sx={{ m: 0, mb: .75 }}>{note}</Typography>}
    {error ? <ErrorState message={error} retry={retry}/> : pending ? <TableSkeleton rows={4} label={'Đang tải ' + title}/> : empty ? <EmptyState title={empty}/>
      : asTable && table ? <Box role="region" aria-label={'Bảng số liệu ' + title} tabIndex={0} sx={{ maxHeight: 230, overflow: 'auto' }}><Table size="small" stickyHeader>
        <TableHead><TableRow>{table.head.map((text, index) => <TableCell key={text} align={index ? 'right' : undefined}>{text}</TableCell>)}</TableRow></TableHead>
        <TableBody>{table.rows.map((row, line) => <TableRow key={line}>{row.map((cell, index) => <TableCell key={index} align={index ? 'right' : undefined} sx={{ fontVariantNumeric: 'tabular-nums' }}>{cell}</TableCell>)}</TableRow>)}</TableBody>
      </Table></Box> : children}
  </Card>;
}

/** Kinds of problem and how many records each one touches. One record can have several, so these are bars and never shares of a circle. Kinds with nothing to report are left out. */
export function AlertSummary({ title, note, alerts, span = 4, empty = 'Không có cảnh báo trong phạm vi đang xem.' }: { title: string; note?: ReactNode; alerts: Bar[]; span?: number; empty?: string }) {
  const present = alerts.filter(alert => alert.value > 0).sort((a, b) => b.value - a.value);
  return <ChartCard title={title} span={span} note={note} empty={!present.length && empty}><HorizontalBarChart label={title} bars={present}/></ChartCard>;
}

export interface WorkItem { key: string; title: ReactNode; detail?: ReactNode; badge?: ReactNode; tone?: Tone; to?: string; onClick?: () => void }

export function WorkQueue({ title = 'Việc cần xử lý', span = 4, items, action, pending, error, retry, empty = 'Không có việc tồn đọng trong phạm vi đang xem.' }: {
  title?: string; span?: number; items: WorkItem[]; action?: ReactNode; pending?: boolean; error?: string; retry?: () => unknown; empty?: string;
}) {
  return <Card dense flush title={title} action={action} sx={place(span)}>
    {error ? <Box sx={{ p: 1.5 }}><ErrorState message={error} retry={retry}/></Box> : pending ? <TableSkeleton rows={4}/>
      : !items.length ? <EmptyState title={empty}/>
        : <Stack component="ul" sx={{ listStyle: 'none', m: 0, p: 0, flex: 1, '& > li': { flex: '1 1 auto', display: 'grid', gridTemplateColumns: 'minmax(0,1fr)', maxHeight: 62 }, '& > li + li': { borderTop: 1, borderColor: 'divider' } }}>
          {items.map(item => <li key={item.key}><LinkRow dense to={item.to} onClick={item.onClick} inset={1.75}>
            <Box component="span" sx={{ flex: 1, minWidth: 0 }}>
              <Typography component="span" display="block" variant="body2" fontWeight={600} noWrap title={typeof item.title === 'string' ? item.title : undefined}>{item.title}</Typography>
              {item.detail && <Typography component="span" display="block" variant="caption" color="text.secondary" noWrap title={typeof item.detail === 'string' ? item.detail : undefined}>{item.detail}</Typography>}
            </Box>
            {item.badge != null && <StatusIndicator tone={item.tone ?? 'neutral'}>{item.badge}</StatusIndicator>}
          </LinkRow></li>)}
        </Stack>}
  </Card>;
}

export interface Report { id: string; title: string; icon: WorkspaceIconName; summary?: ReactNode; warning?: ReactNode; viewAll?: { to: string; label?: string }; narrow?: boolean; children: () => ReactNode }

/** The address names the open report, so Back returns to it after a record was opened from its table. */
export function useOpenReport() {
  const [params, setParams] = useSearchParams();
  const show = (id: string | null) => setParams(previous => { const next = new URLSearchParams(previous); if (id) next.set('report', id); else next.delete('report'); return next; }, { replace: !id, preventScrollReset: true });
  return [params.get('report'), show] as const;
}

export function ReportCard({ report, open }: { report: Report; open: () => void }) {
  return <ButtonBase aria-haspopup="dialog" onClick={open} sx={{ width: '100%', height: '100%', minHeight: 64, display: 'flex', justifyContent: 'flex-start', alignItems: 'center', gap: 1.25, px: 1.5, py: 1.1, textAlign: 'left', font: 'inherit', border: 1, borderColor: 'divider', borderRadius: 2, bgcolor: 'background.paper',
    transition: 'border-color 140ms ease, box-shadow 140ms ease', '@media (prefers-reduced-motion: reduce)': { transition: 'none' }, '&:hover': { borderColor: 'primary.main', boxShadow: '0 4px 14px rgba(15,23,42,.07)' }, '&:active': { bgcolor: 'action.hover' } }}>
    <IconChip name={report.icon} tone={report.warning ? 'warning' : undefined} size={36}/>
    <Box component="span" sx={{ flex: 1, minWidth: 0 }}>
      <Typography component="span" display="block" variant="body2" fontWeight={600} sx={{ lineHeight: 1.35 }}>{report.title}</Typography>
      {report.summary && <Typography component="span" display="block" variant="caption" color="text.secondary">{report.summary}</Typography>}
      {report.warning && <Typography component="span" display="block" variant="caption" fontWeight={600} sx={{ color: tones.warning.text }}>{report.warning}</Typography>}
    </Box>
    <Box component="span" aria-hidden sx={{ color: 'text.secondary', display: 'flex' }}><WorkspaceIcon name="chevron" size={16}/></Box>
  </ButtonBase>;
}

/** Detailed reports as cards. A report opens beside the dashboard; `children` runs only while it is open, so its queries wait too. */
export function ReportCenter({ reports }: { reports: Report[] }) {
  const heading = useId();
  const [current, show] = useOpenReport();
  // The drawer keeps its content while it slides out.
  const [last, setLast] = useState(current);
  if (current && current !== last) setLast(current);
  const report = reports.find(row => row.id === (current ?? last));
  return <Box component="section" aria-labelledby={heading}>
    <Typography id={heading} component="h2" variant="h6" sx={{ mb: 1 }}>Trung tâm báo cáo</Typography>
    <Box component="ul" sx={{ listStyle: 'none', m: 0, p: 0, display: 'grid', gap: 1.25, gridTemplateColumns: { xs: 'minmax(0,1fr)', sm: 'repeat(2,minmax(0,1fr))', lg: 'repeat(3,minmax(0,1fr))' } }}>
      {reports.map(row => <li key={row.id}><ReportCard report={row} open={() => show(row.id)}/></li>)}</Box>
    <DetailDrawer open={Boolean(current && report)} close={() => show(null)} title={report?.title ?? ''} subtitle={typeof report?.summary === 'string' ? report.summary : undefined} wide={report?.narrow} workspace={!report?.narrow}
      badge={report?.warning && <StatusIndicator tone="warning">{report.warning}</StatusIndicator>}
      footer={report?.viewAll && <Button variant="outlined" component={RouterLink} to={report.viewAll.to}>{report.viewAll.label ?? 'Xem tất cả'}</Button>}>
      {report && <Paper variant="outlined" sx={{ borderRadius: 2, minWidth: 0, overflow: 'clip' }}>{report.children()}</Paper>}
    </DetailDrawer>
  </Box>;
}

/** The same report in place, for a report page. `children` runs only while it is open, so its queries wait too. Open and closed states last for the browser session. */
export function ExpandableReportSection({ id, title, summary, warning, viewAll, defaultOpen = false, children }: Omit<Report, 'icon' | 'narrow'> & { defaultOpen?: boolean }) {
  const [open, setOpen] = useReportSection(id, defaultOpen);
  const heading = useId();
  return <Paper id={id} component="section" aria-labelledby={heading} variant="outlined" sx={{ borderRadius: 2, minWidth: 0, overflow: 'clip', scrollMarginTop: 72 }}>
    <Stack direction="row" alignItems="center" sx={{ minWidth: 0 }}>
      <Box component="h2" sx={{ m: 0, flex: 1, minWidth: 0, font: 'inherit' }}>
        <ButtonBase aria-expanded={open} aria-controls={open ? id + '-body' : undefined} onClick={() => setOpen(!open)} sx={{ width: '100%', minHeight: 44, px: 1.75, py: .75, gap: 1, justifyContent: 'flex-start', flexWrap: 'wrap', textAlign: 'left', fontFamily: 'inherit',
          '&:hover': { bgcolor: 'action.hover' }, '&.Mui-focusVisible': { outline: 2, outlineColor: 'primary.main', outlineOffset: -2 } }}>
          <SvgIcon aria-hidden sx={{ width: 18, height: 18, color: 'text.secondary', transform: open ? 'rotate(90deg)' : 'none', transition: 'transform 140ms ease', '@media (prefers-reduced-motion: reduce)': { transition: 'none' } }}>
            <path d="m9 6 6 6-6 6" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"/></SvgIcon>
          <Typography id={heading} component="span" variant="h6">{title}</Typography>
          {summary != null && <Typography component="span" variant="body2" color="text.secondary" sx={{ fontVariantNumeric: 'tabular-nums' }}>{summary}</Typography>}
          {warning && <StatusIndicator tone="warning">{warning}</StatusIndicator>}
        </ButtonBase>
      </Box>
      {viewAll && <Button size="small" component={RouterLink} to={viewAll.to} aria-label={(viewAll.label ?? 'Xem tất cả') + ': ' + title} sx={{ mx: 1, whiteSpace: 'nowrap' }}>{viewAll.label ?? 'Xem tất cả'}</Button>}
    </Stack>
    <Collapse in={open} timeout={140} mountOnEnter unmountOnExit><Box id={id + '-body'} sx={{ borderTop: 1, borderColor: 'divider', minWidth: 0 }}>{open && children()}</Box></Collapse>
  </Paper>;
}

/** A dashboard shows the first rows only; more come page by page, everything on the business page. */
export function CompactDataTable<T>({ label, rows, columns, rowKey, size = 10, empty, footer, storageKey }: {
  label: string; rows: T[]; columns: Column<T>[]; rowKey: (row: T) => string; size?: number; empty?: string; footer?: ReactNode; storageKey?: string;
}) {
  const [page, setPage] = useState(0);
  const last = Math.max(0, Math.ceil(rows.length / size) - 1);
  useEffect(() => { if (page > last) setPage(last); }, [page, last]);
  return <><DataTable label={label} rows={rows} columns={storageKey ? columns.map((column, index) => index ? column : { ...column, required: true }) : columns} rowKey={rowKey} storageKey={storageKey} stickyFirst empty={empty ? <EmptyState title={empty}/> : undefined}
    paging={rows.length > size ? { page, size, onPage: setPage } : undefined}/>
    {footer && <Box sx={{ px: 1.75, py: 1, borderTop: 1, borderColor: 'divider' }}>{footer}</Box>}</>;
}

/** One line with the full text on hover. */
export function ClipText({ children, width = 240 }: { children: string | null | undefined; width?: number }) {
  return <Box component="span" title={children ?? undefined} sx={{ display: 'block', maxWidth: width, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap',
    '@media(max-width:700px)': { maxWidth: 'none', whiteSpace: 'normal' } }}>{children || '—'}</Box>;
}

/** Opens the records behind a figure or a name. In a table the whole row follows it. */
export function DrillDownLink({ to, children, row = true, width = 260 }: { to: string; children: string; row?: boolean; width?: number }) {
  return <Link component={RouterLink} to={to} underline="hover" data-record-detail={row || undefined} fontWeight={600} sx={{ minWidth: 0, maxWidth: '100%', verticalAlign: 'middle' }}>
    {row ? <ClipText width={width}>{children}</ClipText> : children}</Link>;
}
