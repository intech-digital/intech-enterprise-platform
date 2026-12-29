import { useEffect, useId, useState, type ReactNode } from 'react';
import { Box, Button, ButtonBase, Chip, Collapse, Link, Paper, Popover, Stack, SvgIcon, Typography } from '@mui/material';
import { Link as RouterLink } from 'react-router-dom';
import { DataTable, type Column } from './DataTable';
import { EmptyState, ErrorState, StatusIndicator, TableSkeleton } from './feedback';
import { Card, LinkRow, PageHeader, StatTile, TileGrid } from './layout';
import { setReportOpen, useReportSection } from './preferences';
import { tones, type Tone } from './tokens';

/** Page order shared by every dashboard: heading, filters, key figures, charts and work, collapsed reports. `busy` marks figures of the previous filter while new ones load. */
export function DashboardLayout({ header, filters, kpis, children, sections, busy }: {
  header: ReactNode; filters?: ReactNode; kpis?: ReactNode; children?: ReactNode; sections?: ReactNode; busy?: boolean;
}) {
  return <Stack gap={1.5}>
    {header}{filters}
    <Stack gap={1.5} inert={busy} aria-busy={busy || undefined} sx={{ minWidth: 0, opacity: busy ? .55 : 1, transition: 'opacity 140ms ease', '@media (prefers-reduced-motion: reduce)': { transition: 'none' } }}>
      {kpis}
      {children && <Box sx={{ display: 'grid', gap: 1.5, alignItems: 'stretch', gridTemplateColumns: { xs: 'minmax(0,1fr)', sm: 'repeat(2,minmax(0,1fr))' },
        '&:has(> :nth-of-type(3))': { gridTemplateColumns: { xs: 'minmax(0,1fr)', sm: 'repeat(2,minmax(0,1fr))', lg: 'repeat(3,minmax(0,1fr))' } },
        '& > :nth-of-type(3):last-of-type': { gridColumn: { sm: '1 / -1', lg: 'auto' } } }}>{children}</Box>}
      {sections && <Stack component="section" aria-label="Báo cáo chi tiết" gap={1}>{sections}</Stack>}
    </Stack>
  </Stack>;
}

export function DashboardHeader({ title, note, refresh, refreshing, actions }: { title: string; note?: ReactNode; refresh?: () => unknown; refreshing?: boolean; actions?: ReactNode }) {
  return <PageHeader title={title} actions={<>{actions}{refresh && <Button variant="outlined" loading={refreshing} onClick={() => { void refresh(); }}>Làm mới</Button>}</>}>{note}</PageHeader>;
}

export interface AppliedFilter { key: string; label: string; remove: () => void }

/** One bar for every filter of a dashboard: the three or four common ones in place, the others behind one button, and what applies now. */
export function DashboardFilterBar({ children, advanced, applied, reset }: { children: ReactNode; advanced?: ReactNode; applied: AppliedFilter[]; reset: () => void }) {
  return <Paper component="section" role="search" aria-label="Bộ lọc tổng quan" variant="outlined" className="no-print" sx={{ px: 1.25, py: 1, borderRadius: 2, minWidth: 0 }}>
    <Stack direction="row" flexWrap="wrap" alignItems="center" gap={1} sx={{ '& > .MuiTextField-root, & > .MuiAutocomplete-root': { flex: { xs: '1 1 140px', md: '0 1 auto' } } }}>
      {children}
      {advanced && <AdvancedFilterPanel>{advanced}</AdvancedFilterPanel>}
    </Stack>
    {applied.length > 0 && <Stack direction="row" flexWrap="wrap" alignItems="center" gap={.75} role="group" aria-label="Điều kiện đang áp dụng" sx={{ mt: 1 }}>
      {applied.map(filter => <Chip key={filter.key} size="small" label={filter.label} onDelete={filter.remove}/>)}
      <Button size="small" onClick={reset}>Đặt lại bộ lọc</Button>
    </Stack>}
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

/** A headline figure. The whole card opens the list or report it was counted from. */
export function KpiCard({ label, value, unit, note, exact, tone, to, onClick }: {
  label: string; value: ReactNode; unit?: string; note?: ReactNode; exact?: string; tone?: Tone; to?: string; onClick?: () => void;
}) {
  return <StatTile dense label={label} unit={unit} hint={note} exact={exact} tone={tone} to={to} onClick={onClick}
    value={typeof value === 'number' ? value.toLocaleString('vi-VN') : value}/>;
}
export const KpiGrid = ({ label, columns, children }: { label: string; columns: number; children: ReactNode }) => <TileGrid label={label} columns={columns}>{children}</TileGrid>;

export function ChartCard({ title, note, action, children, flush }: { title: string; note?: ReactNode; action?: ReactNode; children: ReactNode; flush?: boolean }) {
  return <Card dense title={title} action={action} flush={flush}>
    {note && <Typography variant="caption" component="p" color="text.secondary" sx={{ m: 0, mb: .75, ...(flush && { px: 1.75, pt: 1 }) }}>{note}</Typography>}{children}
  </Card>;
}

export interface Bar { key: string; label: string; value: number; text: ReactNode; detail?: ReactNode; title?: string; tone?: Tone; to?: string; onClick?: () => void }

/** Horizontal bars on one shared scale. Each line opens its own list. */
export function BarList({ label, bars }: { label: string; bars: Bar[] }) {
  const max = Math.max(1, ...bars.map(bar => bar.value));
  return <Stack component="ul" aria-label={label} sx={{ listStyle: 'none', m: 0, p: 0, mx: -1, display: 'grid', gridTemplateColumns: 'minmax(0,1.25fr) minmax(24px,1fr) auto', columnGap: 1.25, '& > li': { gridColumn: '1 / -1', display: 'grid', gridTemplateColumns: 'subgrid' } }}>
    {bars.map(bar => {
      const interactive = bar.to ? { component: RouterLink, to: bar.to } : bar.onClick ? { onClick: bar.onClick } : { component: 'div' };
      const Line = (bar.to || bar.onClick ? ButtonBase : Box) as typeof ButtonBase;
      return <li key={bar.key}><Line {...interactive} title={bar.title} sx={{ width: '100%', gridColumn: '1 / -1', display: 'grid', gridTemplateColumns: 'subgrid', alignItems: 'center', textAlign: 'left',
        px: 1, py: .4, minHeight: { xs: 40, md: 29 }, borderRadius: 1, ...((bar.to || bar.onClick) && { '&:hover': { bgcolor: 'action.hover' }, '&:active': { bgcolor: 'action.selected' } }) }}>
        <Typography component="span" variant="body2" sx={{ lineHeight: 1.3 }}>{bar.label}
          {bar.detail && <Typography component="span" variant="caption" color="text.secondary"> · {bar.detail}</Typography>}</Typography>
        <Box component="span" aria-hidden sx={{ height: 8, borderRadius: 1, bgcolor: 'action.hover', overflow: 'hidden' }}>
          <Box component="span" sx={{ display: 'block', height: '100%', borderRadius: 1, width: bar.value / max * 100 + '%', bgcolor: bar.tone ? tones[bar.tone].fill : 'primary.main' }}/></Box>
        <Typography component="span" variant="body2" fontWeight={600} sx={{ minWidth: 28, textAlign: 'right', fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}>{bar.text}</Typography>
      </Line></li>;
    })}
  </Stack>;
}

/** Kinds of problem and how many records each one touches. Kinds with nothing to report are left out. */
export function AlertSummary({ title, note, alerts, empty = 'Không có cảnh báo trong phạm vi đang xem.' }: { title: string; note?: ReactNode; alerts: Bar[]; empty?: string }) {
  const present = alerts.filter(alert => alert.value > 0).sort((a, b) => b.value - a.value);
  return <ChartCard title={title} note={present.length ? note : undefined}>
    {present.length ? <BarList label={title} bars={present}/> : <Typography variant="body2" color="text.secondary">{empty}</Typography>}
  </ChartCard>;
}

export interface WorkItem { key: string; title: ReactNode; detail?: ReactNode; badge?: ReactNode; tone?: Tone; to?: string; onClick?: () => void }

export function WorkQueue({ title = 'Việc cần xử lý', items, action, pending, error, retry, empty = 'Không có việc tồn đọng trong phạm vi đang xem.' }: {
  title?: string; items: WorkItem[]; action?: ReactNode; pending?: boolean; error?: string; retry?: () => unknown; empty?: string;
}) {
  return <Card dense flush title={title} action={action}>
    {error ? <Box sx={{ p: 1.5 }}><ErrorState message={error} retry={retry}/></Box> : pending ? <TableSkeleton rows={4}/>
      : !items.length ? <EmptyState title={empty}/>
        : <Stack component="ul" sx={{ listStyle: 'none', m: 0, p: 0, '& > li + li': { borderTop: 1, borderColor: 'divider' } }}>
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

/** Brings a report into view, opened, with the focus on its heading. */
export function openReport(id: string) {
  setReportOpen(id, true);
  window.requestAnimationFrame(() => {
    const section = document.getElementById(id);
    section?.querySelector('button')?.focus({ preventScroll: true });
    section?.scrollIntoView({ block: 'start', behavior: window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth' });
  });
}

/** A detailed report, closed until asked for. `children` runs only while it is open, so its queries wait too. Open and closed states last for the browser session. */
export function ExpandableReportSection({ id, title, count, warning, viewAll, defaultOpen = false, children }: {
  id: string; title: string; count?: ReactNode; warning?: ReactNode; viewAll?: { to: string; label?: string }; defaultOpen?: boolean; children: () => ReactNode;
}) {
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
          {count != null && <Typography component="span" variant="body2" color="text.secondary" sx={{ fontVariantNumeric: 'tabular-nums' }}>{count}</Typography>}
          {warning && <StatusIndicator tone="warning">{warning}</StatusIndicator>}
        </ButtonBase>
      </Box>
      {viewAll && <Button size="small" component={RouterLink} to={viewAll.to} aria-label={(viewAll.label ?? 'Xem tất cả') + ': ' + title} sx={{ mx: 1, whiteSpace: 'nowrap' }}>{viewAll.label ?? 'Xem tất cả'}</Button>}
    </Stack>
    <Collapse in={open} timeout={140} mountOnEnter unmountOnExit><Box id={id + '-body'} sx={{ borderTop: 1, borderColor: 'divider', minWidth: 0 }}>{open && children()}</Box></Collapse>
  </Paper>;
}

/** A dashboard shows the first rows only; more come page by page, everything on the business page. */
export function CompactDataTable<T>({ label, rows, columns, rowKey, size = 8, empty, footer }: {
  label: string; rows: T[]; columns: Column<T>[]; rowKey: (row: T) => string; size?: number; empty?: string; footer?: ReactNode;
}) {
  const [page, setPage] = useState(0);
  const last = Math.max(0, Math.ceil(rows.length / size) - 1);
  useEffect(() => { if (page > last) setPage(last); }, [page, last]);
  return <><DataTable label={label} rows={rows} columns={columns} rowKey={rowKey} stickyFirst empty={empty ? <EmptyState title={empty}/> : undefined}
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
