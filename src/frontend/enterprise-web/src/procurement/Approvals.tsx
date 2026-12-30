import { useEffect, useRef, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import {
  Alert, Box, Button, Chip, Collapse, List, ListItem, ListItemButton, Paper, Stack, Tab, Tabs, TextField,
  ToggleButton, ToggleButtonGroup, Typography, useMediaQuery, type Theme,
} from '@mui/material';
import { useIsMutating } from '@tanstack/react-query';
import ApprovalDetail from './ApprovalDetail';
import {
  approvalDate, approvalTitle, emptyFilters, filterAndSort, names, projectLabel, supplierLabel, useApprovalCounts, useApprovalHistory, waitLabel, workflowLabel,
  type ApprovalRecord, type Filters, type InboxTab, type SortField, type ViewMode,
} from './approvalInbox';
import { permits, useProcurement, type Page, type Project } from './api';
import { approvalReadActions, approvalSignActions } from './navigation';
import { projectTypes, type WorkspaceScope } from './scope';
import { Pagination, Pending, Pick, ProcurementIcon, Status, choice, money, number } from './shared';
import { isFromDashboard, useKept } from '../ui';
import { srOnly } from '../ui/tokens';
import { useProcurementContext } from './Workspace';

const tabs: Record<InboxTab, string> = {
  pending: 'Chờ tôi duyệt', submitted: 'Hồ sơ của tôi', active: 'Đang trình duyệt',
  approved: 'Đã duyệt', returned: 'Trả lại/Từ chối', scope: 'Tất cả hồ sơ', processed: 'Đã xử lý',
};
const sortOptions: Record<SortField, string> = {
  waiting: 'Thời gian chờ', submitted: 'Ngày trình', amount: 'Giá trị', project: 'Dự án',
  company: 'Công ty', workflow: 'Loại hồ sơ', author: 'Người trình', supplier: 'Nhà cung cấp',
};
const pageSize = 25;
const inboxPath = '/approval-inbox';
const scopeKeys = ['project', 'company', 'unit', 'projectType'] as const;
type ScopeKey = typeof scopeKeys[number];

function ApprovalFilters({ scope, allProjects, filters, authors, suppliers, setFilter, setScope, clear, sort, desc, setSort,
  toggleDirection, hasFilters, busy }: {
  scope: WorkspaceScope; allProjects: Project[]; filters: Filters; authors: string[]; suppliers: string[];
  setFilter: (key: keyof Filters, value: string) => void; setScope: (key: ScopeKey, value: string) => void; clear: () => void;
  sort: SortField; desc: boolean; setSort: (key: SortField) => void; toggleDirection: () => void; hasFilters: boolean; busy: boolean;
}) {
  const [expanded, setExpanded] = useState(false);
  const companies = [...new Map(allProjects.map(row => [
    row.companyId, choice(row.companyId, row.company ?? 'Công ty'),
  ])).values()];
  const units = [...new Map(allProjects.filter(row => row.businessUnitId && (!scope.company || row.companyId === scope.company))
    .map(row => [row.businessUnitId!, choice(row.businessUnitId!, row.unit ?? 'Đơn vị')])).values()];
  const moreFilters = [scope.company, scope.unit, scope.projectType,
    filters.author, filters.from, filters.to, filters.minAmount, filters.maxAmount, filters.minWait].filter(Boolean).length;
  const invalidDays = Boolean(filters.from && filters.to && filters.from > filters.to);
  const invalidAmount = Boolean(filters.minAmount && filters.maxAmount && Number(filters.minAmount) > Number(filters.maxAmount));
  const controlStyle = { minWidth: 0, '& .MuiInputBase-root': { width: '100%' } };
  return <Stack component="section" aria-label="Bộ lọc hồ sơ ký duyệt" gap={expanded ? 1 : 0} sx={{ p: 1.25 }}>
    <Box sx={{ display: 'grid', gap: 1, gridTemplateColumns: {
      xs: 'repeat(2, minmax(0, 1fr))', sm: 'repeat(3, minmax(0, 1fr))', md: 'minmax(12rem, 1.5fr) repeat(4, minmax(0, 1fr)) auto',
    }, '& > *': controlStyle }}>
      <TextField type="search" size="small" label="Tìm hồ sơ" placeholder="Mã hồ sơ, NCC, dự án, người trình…" value={filters.search}
        onChange={e => setFilter('search', e.target.value)} disabled={busy} sx={{ gridColumn: { xs: '1 / -1', sm: 'auto' } }}/>
      <Pick label="Dự án" all="Tất cả dự án" choices={scope.projects} value={scope.projects.some(row => row.id === scope.projectId) ? scope.projectId : ''}
        set={value => setScope('project', value)} disabled={busy}/>
      <Pick label="Loại hồ sơ" all="Tất cả loại hồ sơ" choices={Object.entries(names).map(([id, name]) => choice(id, name))}
        value={filters.workflow} set={value => setFilter('workflow', value)} disabled={busy}/>
      <Pick label="Nhà cung cấp" all="Tất cả NCC" choices={suppliers.map(name => choice(name, name))}
        value={suppliers.includes(filters.supplier) ? filters.supplier : ''} set={value => setFilter('supplier', value)} disabled={busy}/>
      <Stack direction="row" gap={.5}>
        <Box sx={{ flex: 1, minWidth: 0, '& > *': { width: '100%', minWidth: 0 } }}>
          <Pick label="Sắp xếp" value={sort} set={value => setSort((value || 'submitted') as SortField)}
            choices={Object.entries(sortOptions).map(([id, name]) => choice(id, name))} disabled={busy}/>
        </Box>
        <Button variant="outlined" aria-label={desc ? 'Đang giảm dần, đổi sang tăng dần' : 'Đang tăng dần, đổi sang giảm dần'}
          onClick={toggleDirection} disabled={busy} sx={{ minWidth: 40, px: .5 }}>
          <ProcurementIcon path={desc ? 'M12 5v14m-5-5 5 5 5-5' : 'M12 19V5m-5 5 5-5 5 5'}/>
        </Button>
      </Stack>
      <Stack direction="row" gap={.5} alignItems="center" sx={{ gridColumn: { xs: '1 / -1', sm: 'auto' } }}>
      <Button variant="outlined" size="small" onClick={() => setExpanded(!expanded)} aria-expanded={expanded} aria-controls="approval-more-filters"
        startIcon={<ProcurementIcon path="M4 6h16M7 12h10m-7 6h4"/>}>Bộ lọc{moreFilters ? ' (' + moreFilters + ')' : ''}</Button>
      {hasFilters && <Button size="small" onClick={clear} disabled={busy}>Xóa bộ lọc</Button>}
      </Stack>
    </Box>
    <Collapse id="approval-more-filters" in={expanded} unmountOnExit>
      <Box sx={{ display: 'grid', gap: 1, pt: .5, gridTemplateColumns: 'repeat(auto-fit, minmax(min(100%, 11rem), 1fr))',
        '& > *': controlStyle }}>
        <Pick label="Công ty" all="Tất cả công ty" choices={companies} value={companies.some(row => row.id === scope.company) ? scope.company : ''}
          set={value => setScope('company', value)} disabled={busy}/>
        <Pick label="Đơn vị" all="Tất cả đơn vị" choices={units} value={units.some(row => row.id === scope.unit) ? scope.unit : ''}
          set={value => setScope('unit', value)} disabled={busy}/>
        <Pick label="Loại dự án" all="Tất cả loại dự án" choices={projectTypes} value={projectTypes.some(row => row.id === scope.projectType) ? scope.projectType : ''}
          set={value => setScope('projectType', value)} disabled={busy}/>
        <Pick label="Người trình" all="Tất cả người trình" choices={authors.map(name => choice(name, name))}
          value={authors.includes(filters.author) ? filters.author : ''} set={value => setFilter('author', value)} disabled={busy}/>
        <TextField type="date" size="small" label="Trình từ ngày" value={filters.from} onChange={e => setFilter('from', e.target.value)}
          error={invalidDays} disabled={busy} slotProps={{ inputLabel: { shrink: true } }}/>
        <TextField type="date" size="small" label="Trình đến ngày" value={filters.to} onChange={e => setFilter('to', e.target.value)}
          error={invalidDays} disabled={busy} slotProps={{ inputLabel: { shrink: true } }}/>
        <TextField type="number" size="small" label="Giá trị từ (₫)" value={filters.minAmount} onChange={e => setFilter('minAmount', e.target.value)}
          error={invalidAmount} disabled={busy} slotProps={{ htmlInput: { min: 0 } }}/>
        <TextField type="number" size="small" label="Giá trị đến (₫)" value={filters.maxAmount} onChange={e => setFilter('maxAmount', e.target.value)}
          error={invalidAmount} disabled={busy} slotProps={{ htmlInput: { min: 0 } }}/>
        <TextField type="number" size="small" label="Chờ từ (giờ)" value={filters.minWait} onChange={e => setFilter('minWait', e.target.value)}
          disabled={busy} slotProps={{ htmlInput: { min: 0 } }}/>
      </Box>
      {invalidDays && <Typography variant="body2" color="error">Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.</Typography>}
      {invalidAmount && <Typography variant="body2" color="error">Giá trị tối thiểu phải nhỏ hơn hoặc bằng giá trị tối đa.</Typography>}
    </Collapse>
  </Stack>;
}

function RecordList({ rows, mode, projects, groupScope, selected, select, now, busy }: {
  rows: ApprovalRecord[]; mode: ViewMode; projects: Map<string, Project>; selected: string | undefined;
  groupScope?: Set<string>; select: (id: string) => void; now: number; busy: boolean;
}) {
  const groups = new Map<string, ApprovalRecord[]>();
  if (mode === 'project') {
    for (const row of rows) {
      for (const project of row.projectIds.length ? row.projectIds : ['']) {
        if (groupScope && !groupScope.has(project)) continue;
        const group = groups.get(project);
        if (group) group.push(row); else groups.set(project, [row]);
      }
    }
  }
  const list = (records: ApprovalRecord[]) => <List disablePadding>
    {records.map(row => <ListItem key={row.roundId} disablePadding divider>
      <ListItemButton component="button" type="button" selected={row.roundId === selected} aria-pressed={row.roundId === selected}
        onClick={() => select(row.roundId)} disabled={busy}
        sx={{ py: .75, px: 1.25, minHeight: 70, width: '100%', textAlign: 'left',
          '&.Mui-selected, &.Mui-selected:hover': { bgcolor: 'primary.light' } }}>
        <Box component="span" sx={srOnly}>Xem bước ký · </Box>
        <Stack sx={{ width: '100%', minWidth: 0 }}>
          <Stack direction="row" alignItems="center" justifyContent="space-between" gap={.5}>
            <Typography noWrap title={approvalTitle(row)} variant="body2" fontWeight={750}>{approvalTitle(row)}</Typography>
            {row.status ? <Status value={row.status}/>
              : row.totalAmount != null && <Typography variant="body2" fontWeight={600} sx={{ whiteSpace: 'nowrap', fontVariantNumeric: 'tabular-nums' }}>{money(row.totalAmount)}</Typography>}
          </Stack>
          {supplierLabel(row) && <Stack direction="row" gap={.75} justifyContent="space-between" alignItems="baseline">
            <Typography variant="body2" noWrap title={[supplierLabel(row), row.subject].filter(Boolean).join(' · ')} fontWeight={600} color={row.supplierSummary ? 'primary.main' : 'text.secondary'}>
              {supplierLabel(row)}{row.subject && <Typography component="span" variant="caption" color="text.secondary"> · {row.subject}</Typography>}</Typography>
            {row.status && row.totalAmount != null && <Typography variant="caption" sx={{ whiteSpace: 'nowrap', fontVariantNumeric: 'tabular-nums' }}>{money(row.totalAmount)}</Typography>}
          </Stack>}
          <Typography variant="caption" noWrap color="text.secondary">
            {row.projectIds.map(id => projects.get(id)?.name).filter(Boolean).join(' · ') || '—'} · {workflowLabel(row.workflow)}
          </Typography>
          <Stack direction="row" gap={.5} justifyContent="space-between">
            <Typography variant="caption" noWrap color="text.secondary">{row.submittedByName || approvalDate(row.submittedAt)}</Typography>
            <Typography variant="caption" sx={{ whiteSpace: 'nowrap' }} color={row.urgent ? 'error.main' : 'text.secondary'}>
              {row.urgent && 'Gấp · '}{row.waitingSince ? 'Chờ ' + waitLabel(row, now).toLocaleLowerCase('vi') : row.submittedByName && approvalDate(row.submittedAt)}
            </Typography>
          </Stack>
        </Stack>
      </ListItemButton>
    </ListItem>)}
  </List>;
  if (mode === 'record') return list(rows);
  return <>{[...groups].map(([id, records]) => {
    const project = projects.get(id);
    return <Box key={id} component="section" aria-label={project ? projectLabel(project) : 'Dự án'}>
      <Typography component="h3" variant="subtitle2" fontWeight={750}
        sx={{ px: 1.5, py: 1, bgcolor: 'action.hover', overflowWrap: 'anywhere' }}>
        {project ? projectLabel(project) : 'Dự án'}
      </Typography>
      {list(records)}
    </Box>;
  })}</>;
}

export default function Approvals() {
  const scope = useProcurementContext();
  const [params, setParams] = useSearchParams();
  const [mode, setMode] = useKept<ViewMode>('approvals.mode', 'record');
  const [collapsed, setCollapsed] = useKept('approvals.collapsed', false);
  const [width, setWidth] = useKept('approvals.width', 27);
  const panel = useRef<HTMLDivElement>(null);
  const [filters, setFilters] = useKept('approvals.filters', emptyFilters, isFromDashboard(params) ? emptyFilters : undefined);
  const [sort, setSort] = useState<SortField>('waiting');
  const [desc, setDesc] = useState(true);
  const [offset, setOffset] = useState(0);
  const [now, setNow] = useState(() => Date.now());
  const [success, setSuccess] = useState<{ roundId: string; title: string; approve: boolean; next: string | undefined } | null>(null);
  const busy = useIsMutating({ mutationKey: ['procurement', 'command'] }) > 0;
  const desktop = useMediaQuery((theme: Theme) => theme.breakpoints.up('lg'));
  const titleRef = useRef<HTMLHeadingElement>(null);
  const masterTitle = useRef<HTMLHeadingElement>(null);
  const returnToMaster = useRef(false);
  const listScroll = useRef<HTMLDivElement>(null);
  const allProjects = scope.workspace.projects.filter(row => row.grants.length > 0);
  const projects = new Map(allProjects.map(row => [row.id, row]));
  const canReadHistory = allProjects.some(row => approvalReadActions.some(action => permits(row, action)));
  const canSign = allProjects.some(row => approvalSignActions.some(action => permits(row, action, true)));
  const defaultTab = canReadHistory && !canSign ? 'scope' : 'pending';
  const requestedTab = params.get('approvalTab');
  const tab = requestedTab === 'pending' ? 'pending'
    : canReadHistory && requestedTab && Object.hasOwn(tabs, requestedTab) ? requestedTab as InboxTab : defaultTab;
  const selected = params.get('round');

  const pending = useProcurement<Page<ApprovalRecord>>(inboxPath);
  const history = useApprovalHistory(tab, canReadHistory);
  const summary = useApprovalCounts(canReadHistory);
  const counts: Partial<Record<InboxTab, number>> = {
    ...summary.data,
    pending: pending.data?.count,
    ...(history.data && tab !== 'pending' && { [tab]: history.data.count }),
  };
  const result = tab === 'pending' ? pending : history;
  const items = result.data?.items ?? [];
  const rows = filterAndSort(items, projects, scope, filters, sort, desc, now);
  const currentIndex = rows.findIndex(row => row.roundId === selected);
  const active = result.isSuccess ? rows[currentIndex] : undefined;
  const activeId = active?.roundId;
  const page = currentIndex >= 0 ? Math.floor(currentIndex / pageSize) * pageSize
    : Math.min(offset, Math.max(0, Math.floor((rows.length - 1) / pageSize) * pageSize));
  const mobileDetail = Boolean(active && !desktop);
  const authors = [...new Set(items.flatMap(row => row.submittedByName ?? []))].sort((a, b) => a.localeCompare(b, 'vi'));
  const suppliers = [...new Set(items.flatMap(row => row.supplierSummary ?? []))].sort((a, b) => a.localeCompare(b, 'vi'));
  const hasFilters = scopeKeys.some(key => params.has(key)) || Object.values(filters).some(Boolean);
  const groupScope = scopeKeys.some(key => params.has(key)) ? new Set(scope.projects
    .filter(project => !scope.projectId || project.id === scope.projectId).map(project => project.id)) : undefined;
  const nextTask = success && result.isSuccess &&
    (rows.find(row => row.roundId === success.next) ?? rows.find(row => row.roundId !== success.roundId));

  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 60_000);
    return () => window.clearInterval(timer);
  }, []);
  useEffect(() => {
    if (activeId && !desktop) titleRef.current?.focus();
    if (!activeId && returnToMaster.current) {
      returnToMaster.current = false;
      masterTitle.current?.focus();
    }
  }, [activeId, desktop, selected]);
  useEffect(() => { if (listScroll.current) listScroll.current.scrollTop = 0; }, [page, tab, mode]);

  function setRound(round: string, replace = true) {
    const next = new URLSearchParams(params);
    if (round) next.set('round', round); else next.delete('round');
    setParams(next, { replace, preventScrollReset: true });
  }
  function closeDetail() {
    if (active) returnToMaster.current = true;
    setRound('');
  }
  function selectRound(id: string) {
    setSuccess(null);
    setRound(id, desktop);
  }
  function changeTab(value: InboxTab) {
    const next = new URLSearchParams(params);
    if (value === defaultTab) next.delete('approvalTab'); else next.set('approvalTab', value);
    next.delete('round');
    setSuccess(null);
    setFilters(current => ({ ...current, author: '', supplier: '' }));
    setOffset(0);
    setSort(value === 'pending' ? 'waiting' : 'submitted');
    setDesc(true);
    setParams(next, { replace: true, preventScrollReset: true });
  }
  function setScope(key: ScopeKey, value: string) {
    const next = new URLSearchParams(params);
    if (value) next.set(key, value); else next.delete(key);
    if (key === 'company') next.delete('unit');
    if (key !== 'project') next.delete('project');
    next.delete('round');
    setOffset(0);
    setParams(next, { replace: true, preventScrollReset: true });
  }
  function clearFilters() {
    const next = new URLSearchParams(params);
    scopeKeys.forEach(key => next.delete(key));
    setFilters(emptyFilters);
    setOffset(0);
    setParams(next, { replace: true, preventScrollReset: true });
  }
  function onSigned(approve: boolean) {
    if (!active) return;
    setSuccess({ roundId: active.roundId, title: [approvalTitle(active), active.supplierSummary].filter(Boolean).join(' · '), approve, next: rows[currentIndex + 1]?.roundId });
    closeDetail();
  }

  return <Stack gap={1.25} sx={{ flex: 1, minWidth: 0, minHeight: { lg: '34rem' } }}>
    <Stack direction="row" alignItems="center" gap={1} sx={{ display: { xs: mobileDetail ? 'none' : 'flex', lg: 'flex' } }}>
      <Typography component="h1" variant="h5" fontWeight={750}>Ký duyệt</Typography>
      <Button size="small" onClick={() => setCollapsed(!collapsed)} aria-expanded={!collapsed}
        sx={{ display: { xs: 'none', lg: 'inline-flex' } }}>{collapsed ? 'Mở hộp thư' : 'Thu gọn hộp thư'}</Button>
    </Stack>
    {summary.error && <Pending error={summary.error} retry={() => void summary.refetch()}/>}
    {success && <Alert severity="success" role="status" action={nextTask &&
      <Button color="inherit" size="small" onClick={() => selectRound(nextTask.roundId)}>Hồ sơ tiếp theo</Button>}>
      {success.approve ? 'Đã ký duyệt ' : 'Đã từ chối '}{success.title}.
    </Alert>}
    <Paper variant="outlined" sx={{ display: { xs: mobileDetail ? 'none' : 'block', lg: 'block' }, flexShrink: 0, minWidth: 0 }}>
      <Tabs value={tab} onChange={(_, value: InboxTab) => changeTab(value)} aria-label="Hồ sơ ký duyệt" variant="scrollable" scrollButtons="auto"
        sx={{ px: .75, borderBottom: 1, borderColor: 'divider' }}>
        {(Object.keys(tabs) as InboxTab[]).filter(key => key === 'pending' || canReadHistory).map(key =>
          <Tab key={key} value={key} id={'approval-tab-' + key} aria-controls="approval-panel" disabled={busy}
            label={<Stack direction="row" alignItems="center" gap={.75}>{tabs[key]}
              <Chip component="span" size="small" color={key === tab ? 'primary' : 'default'}
                label={counts[key] == null ? '—' : number(counts[key])} sx={{ height: 20, fontSize: 11 }}/>
            </Stack>}/>)}
      </Tabs>
      <ApprovalFilters scope={scope} allProjects={allProjects} authors={authors} suppliers={suppliers} filters={filters} setScope={setScope} clear={clearFilters}
        setFilter={(key, value) => { setFilters(current => ({ ...current, [key]: value })); setOffset(0); }}
        sort={sort} desc={desc} setSort={value => {
          setSort(value); setDesc(['waiting', 'submitted', 'amount'].includes(value)); setOffset(0);
        }} toggleDirection={() => { setDesc(value => !value); setOffset(0); }} hasFilters={hasFilters} busy={busy}/>
    </Paper>
    <Box ref={panel} id="approval-panel" role={mobileDetail ? undefined : 'tabpanel'} aria-labelledby={mobileDetail ? undefined : 'approval-tab-' + tab}
      sx={{ display: 'grid', flex: 1, minWidth: 0, minHeight: { lg: '22rem' }, gap: 1.25,
        gridTemplateColumns: { xs: 'minmax(0, 1fr)', lg: collapsed ? 'minmax(0, 1fr)' : 'minmax(270px, ' + width + '%) minmax(0, 1fr)' },
        gridTemplateRows: { lg: 'minmax(0, 1fr)' } }}>
      <Paper component="section" aria-labelledby="approval-master-title" variant="outlined"
        sx={{ display: { xs: mobileDetail ? 'none' : 'flex', lg: collapsed ? 'none' : 'flex' }, position: 'relative', flexDirection: 'column', minWidth: 0, minHeight: 0 }}>
        <Box role="separator" aria-label="Chiều rộng hộp thư" aria-orientation="vertical" tabIndex={0}
          aria-valuemin={22} aria-valuemax={45} aria-valuenow={width}
          onKeyDown={event => {
            if (event.key === 'ArrowLeft' || event.key === 'ArrowRight') {
              event.preventDefault();
              setWidth(value => Math.min(45, Math.max(22, value + (event.key === 'ArrowLeft' ? -1 : 1))));
            }
          }}
          onPointerDown={event => event.currentTarget.setPointerCapture(event.pointerId)}
          onPointerMove={event => {
            if (!event.currentTarget.hasPointerCapture(event.pointerId) || !panel.current) return;
            const bounds = panel.current.getBoundingClientRect();
            setWidth(Math.min(45, Math.max(22, Math.round(100 * (event.clientX - bounds.left) / bounds.width))));
          }}
          sx={{ display: { xs: 'none', lg: 'block' }, position: 'absolute', zIndex: 1, right: -10, top: 0, bottom: 0,
            width: 10, cursor: 'col-resize', touchAction: 'none', '&:hover, &:focus-visible': { bgcolor: 'primary.light' } }}/>
        <Stack gap={.5} sx={{ p: 1, borderBottom: 1, borderColor: 'divider' }}>
          <Stack direction="row" gap={.75} flexWrap="wrap" alignItems="center" justifyContent="space-between">
            <Typography component="h2" id="approval-master-title" variant="subtitle1" fontWeight={800} tabIndex={-1} ref={masterTitle}>
              Hộp thư ký duyệt
            </Typography>
            <Typography variant="caption" color="text.secondary" role="status">
              {result.data ? number(rows.length) + ' hồ sơ' : ''}
            </Typography>
          </Stack>
          <ToggleButtonGroup exclusive size="small" value={mode} disabled={busy} onChange={(_, value: ViewMode | null) => {
            if (value) setMode(value);
          }} aria-label="Cách hiển thị hồ sơ" sx={{ alignSelf: 'flex-start', '& button': { py: .4, fontSize: 12 } }}>
            <ToggleButton value="record">Theo hồ sơ</ToggleButton>
            <ToggleButton value="project">Theo dự án</ToggleButton>
          </ToggleButtonGroup>
        </Stack>
        <Box ref={listScroll} sx={{ flex: 1, minHeight: 0, overflowY: { lg: 'auto' }, overscrollBehaviorY: { lg: 'contain' } }}>
          {(result.isPending || result.isError) && <Box sx={{ p: 1.25 }}>
            <Pending loading={result.isPending} error={result.error} retry={() => void result.refetch()}/>
          </Box>}
          {result.isSuccess && (rows.length ? <RecordList rows={rows.slice(page, page + pageSize)} mode={mode}
            projects={projects} groupScope={groupScope} selected={activeId} select={selectRound} now={now} busy={busy}/> :
            <Box sx={{ p: 1.25 }}><Alert severity="info" variant="outlined">
              {hasFilters ? 'Không có hồ sơ phù hợp với bộ lọc.' : tab === 'pending' ? 'Hiện không có hồ sơ nào đến lượt bạn ký.'
              : 'Chưa có hồ sơ trong nhóm này.'}
            </Alert></Box>)}
        </Box>
        {rows.length > pageSize && <Box sx={{ p: .75, borderTop: 1, borderColor: 'divider', pointerEvents: busy ? 'none' : undefined }}>
          <Pagination offset={page} count={rows.length} size={pageSize} change={value => { if (!busy) { setRound(''); setOffset(value); } }}/>
        </Box>}
      </Paper>
      {(active || !mobileDetail) && <Paper component="section" variant="outlined" aria-labelledby={active ? 'approval-detail-title' : undefined}
        aria-label={active ? undefined : 'Chi tiết hồ sơ'} sx={{ display: { xs: active ? 'flex' : 'none', lg: 'flex' },
          flexDirection: 'column', minWidth: 0, minHeight: 0 }}>
        {active ? <ApprovalDetail key={tab + ':' + active.roundId} task={active} tab={tab} now={now} close={closeDetail}
          projects={active.projectIds.flatMap(id => { const project = projects.get(id); return project ? [project] : []; })}
          onSigned={onSigned} titleRef={titleRef}/> :
          <Stack justifyContent="center" alignItems="center" gap={1} sx={{ p: 3, height: '100%', textAlign: 'center' }}>
            <ProcurementIcon path="M7 3h7l4 4v14H7zM14 3v5h4M10 12h5m-5 4h5"/>
            <Typography component="h2" variant="h6">Chi tiết hồ sơ</Typography>
            <Typography variant="body2" color="text.secondary">Chọn một hồ sơ trong danh sách để xem chi tiết.</Typography>
          </Stack>}
      </Paper>}
    </Box>
    {result.isSuccess && selected && !active && !busy && <Alert severity="info" action={<Button size="small" color="inherit" onClick={closeDetail}>Bỏ chọn</Button>}>
      {items.some(item => item.roundId === selected) ? 'Hồ sơ đang nằm ngoài kết quả lọc.'
        : 'Vòng ký đã thay đổi hoặc không còn trong phạm vi hiện tại.'}
    </Alert>}
  </Stack>;
}
