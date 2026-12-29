import { useEffect, useLayoutEffect, useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Navigate, useNavigate, useSearchParams } from 'react-router-dom';
import { Alert, Box, Button, Link, Paper, Stack, Typography } from '@mui/material';
import { Link as RouterLink } from 'react-router-dom';
import { coreApi } from '../core-api';
import { useSession } from '../session';
import { normalizeVietnamese } from '../sales/liveFilters';
import LoadingState from '../LoadingState';
import { ConfirmDialog, DataTable, EmptyState, ErrorState, FilterBar, PageHeader, StatTile, StatusIndicator, TileGrid, useToast, type Column } from '../ui';
import { accountUrl, editorSection, errorText, legacyState, loginState, matchesModule, moduleEditorTabs, moduleRoles, roleLabel, stateLabels, userModules, type DirectoryUser } from './model';
import { loginTone } from './permissions';
import { ProjectRoleDialog } from './ProjectRoleDialog';
import { useAccountDirectory, useAdminCatalog, useOrganizations } from './queries';

const options = (values: Record<string, string>) => Object.entries(values).map(([id, label]) => ({ id, label }));
const legacyLabels = { both: 'Hai nguồn', one: 'Một nguồn', none: 'Chưa ghi nhận liên kết' };
const filterKeys = ['company', 'unit', 'department', 'positionId', 'role', 'module', 'moduleRole', 'state', 'legacy'];
const scrollKey = 'intech.erp.users.scroll';
type Bulk = 'sessions' | 'lock' | 'unlock';
const bulkText: Record<Bulk, { title: string; confirm: string; done: string }> = {
  sessions: { title: 'Thu hồi phiên đăng nhập', confirm: 'Thu hồi phiên', done: 'Đã thu hồi phiên của' },
  lock: { title: 'Khóa đăng nhập', confirm: 'Khóa đăng nhập', done: 'Đã khóa' },
  unlock: { title: 'Mở khóa đăng nhập', confirm: 'Mở khóa', done: 'Đã mở khóa' },
};

export default function UsersPage() {
  const [params] = useSearchParams();
  const linked = params.get('account');
  if (!linked) return <Directory/>;
  const rest = new URLSearchParams(params);
  rest.delete('account');
  return <Navigate to={accountUrl(linked, editorSection(params.get('section') ?? params.get('module')), rest)} replace/>;
}

function Directory() {
  const session = useSession().data;
  const actorId = session?.user.id;
  const navigate = useNavigate();
  const toast = useToast();
  const cache = useQueryClient();
  const [params, setParams] = useSearchParams();
  const users = useAccountDirectory();
  const catalog = useAdminCatalog(session?.administration?.modules === true);
  const { companies, units } = useOrganizations();
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [bulk, setBulk] = useState<Bulk>();
  const [assigning, setAssigning] = useState(false);
  const [failures, setFailures] = useState<string[]>([]);
  const directory = users.data ?? [];
  const modules = catalog.data?.modules.map(row => ({ id: row.application.code, label: row.application.name })) ?? moduleEditorTabs.map(row => ({ id: row.id as string, label: row.label as string }));
  const moduleLabels: Record<string, string> = { ...Object.fromEntries(modules.map(module => [module.id, module.label])), both: 'Nhiều phân hệ', none: 'Chưa cấp phân hệ' };
  const values = Object.fromEntries(filterKeys.map(key => [key, params.get(key) ?? '']));
  const search = params.get('username') ?? '';
  const sortId = params.get('sort') ?? 'name';
  const page = Math.max(0, Number(params.get('page') ?? 1) - 1 || 0);
  const size = [10, 25, 50, 100].includes(Number(params.get('size'))) ? Number(params.get('size')) : 25;
  const patch = (changes: Record<string, string>) => setParams(previous => {
    for (const [key, value] of Object.entries({ page: '', ...changes })) if (value) previous.set(key, value); else previous.delete(key);
    return previous;
  }, { replace: true, preventScrollReset: true });
  const setFilter = (key: string, value: string) => { setSelected(new Set()); patch({ [key]: value, ...(key === 'company' && { unit: '', department: '', positionId: '' }), ...(key === 'module' && { moduleRole: '' }) }); };
  const clearAll = () => { setSelected(new Set()); patch({ username: '', ...Object.fromEntries(filterKeys.map(key => [key, ''])) }); };

  // Opening an account leaves the list; coming back returns to the same row, filters and page.
  useLayoutEffect(() => {
    if (!users.data) return;
    const saved = window.sessionStorage.getItem(scrollKey);
    window.sessionStorage.removeItem(scrollKey);
    if (saved) window.scrollTo(0, Number(saved));
  }, [users.data]);
  useEffect(() => { if (failures.length) window.scrollTo(0, 0); }, [failures]);

  const term = normalizeVietnamese(search.trim());
  const visible = directory.filter(user =>
    normalizeVietnamese([user.username, user.displayName, user.email, user.employeeCode, user.position, user.procurementRole, ...(user.affiliations ?? []).flatMap(row => [row.department, row.position])].join(' ')).includes(term)
    && (!(values.company || values.unit) || user.memberships.some(grant => (!values.company || grant.companyId === values.company) && (!values.unit || grant.businessUnitId === values.unit))
      || (!values.unit && user.affiliations?.some(row => row.companyId === values.company)))
    && (!(values.department || values.positionId) || user.affiliations?.some(row => (!values.company || row.companyId === values.company)
      && (!values.department || row.departmentId === values.department) && (!values.positionId || row.positionId === values.positionId)))
    && (!values.role || user.role === values.role) && (!values.state || loginState(user) === values.state) && matchesModule(user, values.module)
    && (!values.moduleRole || moduleRoles(values.module, userModules(user)[values.module]).some(role => role.code === values.moduleRole))
    && (!values.legacy || legacyState(user) === values.legacy));
  const affiliations = directory.flatMap(row => row.affiliations ?? []).filter(row => !values.company || row.companyId === values.company);
  const distinct = (pairs: (readonly [string, string])[]) => [...new Map(pairs)].map(([id, label]) => ({ id, label })).sort((a, b) => a.label.localeCompare(b.label, 'vi'));
  const filters = [
    { key: 'company', label: 'Công ty', options: (companies.data ?? []).map(row => ({ id: row.id, label: row.name })) },
    { key: 'module', label: 'Phân hệ', options: options(moduleLabels) },
    { key: 'role', label: 'Vai trò ERP', options: distinct(directory.map(row => [row.role, roleLabel(row.role)] as const)) },
    { key: 'state', label: 'Trạng thái', options: options(stateLabels) },
    { key: 'unit', label: 'Đơn vị', advanced: true, options: (units.data ?? []).filter(row => !values.company || row.companyId === values.company).map(row => ({ id: row.id, label: row.name })) },
    { key: 'department', label: 'Phòng ban', advanced: true, options: distinct(affiliations.flatMap(row => row.departmentId ? [[row.departmentId, row.department ?? row.departmentId] as const] : [])) },
    { key: 'positionId', label: 'Chức vụ', advanced: true, options: distinct(affiliations.flatMap(row => row.positionId ? [[row.positionId, row.position ?? row.positionId] as const] : [])) },
    ...(modules.some(row => row.id === values.module) ? [{ key: 'moduleRole', label: 'Vai trò trong ' + moduleLabels[values.module], advanced: true,
      options: distinct(directory.flatMap(row => moduleRoles(values.module, userModules(row)[values.module])).map(role => [role.code, role.name] as const)) }] : []),
    { key: 'legacy', label: 'Liên kết Legacy', advanced: true, options: options(legacyLabels) },
  ];
  const open = (user: DirectoryUser) => {
    window.sessionStorage.setItem(scrollKey, String(window.scrollY));
    navigate(accountUrl(user.id, 'overview', params));
  };
  const chosen = directory.filter(user => selected.has(user.id));
  const editable = chosen.filter(user => user.canEdit);
  const targets = bulk === 'lock' ? editable.filter(user => user.active && !user.locked) : bulk === 'unlock' ? editable.filter(user => user.locked) : editable;
  const run = useMutation({ mutationFn: async (action: Bulk) => {
    const failed: string[] = [];
    for (const user of targets) {
      try {
        await coreApi('/api/core/users/' + user.id + (action === 'sessions' ? '/revoke-sessions' : '/login-lock'), 'POST', action === 'sessions' ? undefined : { locked: action === 'lock' }, user.version);
      } catch (error) { failed.push(user.displayName + ' · ' + errorText(error)); }
    }
    return { action, failed, done: targets.length - failed.length };
  }, onSuccess: async ({ action, failed, done }) => {
    setBulk(undefined); setSelected(new Set()); setFailures(failed);
    if (done) toast(bulkText[action].done + ' ' + done + ' tài khoản.');
    await cache.invalidateQueries({ queryKey: ['account-directory', actorId] });
  } });

  const columns: Column<DirectoryUser>[] = [
    { id: 'name', label: 'Nhân viên', required: true, minWidth: 190, sort: user => user.displayName, render: user => <>
      <Link component={RouterLink} to={accountUrl(user.id, 'overview', params)} fontWeight={650} onClick={() => window.sessionStorage.setItem(scrollKey, String(window.scrollY))}>{user.displayName}</Link>
      <Typography variant="caption" color="text.secondary" display="block">{user.username}{user.employeeCode && ' · ' + user.employeeCode}</Typography></> },
    { id: 'organization', label: 'Tổ chức', minWidth: 170, sort: user => user.memberships[0]?.company, render: user => <Organization user={user}/> },
    { id: 'department', label: 'Phòng ban', hidden: true, sort: user => user.affiliations?.find(row => row.department)?.department, render: user => [...new Set(user.affiliations?.flatMap(row => row.department ? [row.department] : []))].join(', ') || '—' },
    { id: 'role', label: 'Vai trò ERP', sort: user => roleLabel(user.role), render: user => roleLabel(user.role) },
    { id: 'modules', label: 'Phân hệ và vai trò', minWidth: 180, sort: user => Object.keys(userModules(user)).sort().join(), render: user => {
      const entries = Object.entries(userModules(user));
      return entries.length ? <Stack gap={.25}>{entries.map(([code, assignment]) => <Typography key={code} variant="body2">{moduleLabels[code] ?? code}
        <Typography component="span" variant="body2" color="text.secondary"> · {moduleRoles(code, assignment).map(role => role.name).join(', ') || 'Theo dự án'}</Typography></Typography>)}</Stack>
        : <Typography variant="body2" color="text.secondary">Chưa cấp</Typography>;
    } },
    { id: 'state', label: 'Trạng thái', sort: user => stateLabels[loginState(user)], render: user => <StatusIndicator tone={loginTone[loginState(user)]}>{stateLabels[loginState(user)]}</StatusIndicator> },
    { id: 'action', label: 'Thao tác', required: true, align: 'right', render: user => <Button size="small" component={RouterLink} to={accountUrl(user.id, user.canEdit ? 'access' : 'overview', params)}
      onClick={() => window.sessionStorage.setItem(scrollKey, String(window.scrollY))} aria-label={(user.canEdit ? 'Phân quyền ' : 'Xem ') + user.username}>{user.canEdit ? 'Phân quyền' : 'Xem'}</Button> },
  ];
  const tiles = [{ id: '', label: 'Tổng tài khoản', count: directory.length }, ...[...modules.map(module => module.id), 'both', 'none'].map(id => ({ id, label: moduleLabels[id], count: directory.filter(row => matchesModule(row, id)).length }))];

  return <Stack gap={2} sx={{ minWidth: 0 }}>
    <PageHeader title="Người dùng" actions={<Button variant="contained" component={RouterLink} to={'/admin/users/new?section=profile'}>Tạo tài khoản</Button>}>Một tài khoản dùng chung cho mọi phân hệ ERP.</PageHeader>
    {users.isPending && <LoadingState label="Đang tải tài khoản"/>}
    {users.error && <ErrorState message={errorText(users.error)} retry={() => users.refetch()}/>}
    {(companies.error || units.error) && <ErrorState message="Chưa tải được danh mục tổ chức để lọc." retry={() => { void companies.refetch(); void units.refetch(); }}/>}
    {failures.length > 0 && <Alert severity="warning" onClose={() => setFailures([])}><Typography fontWeight={650}>{failures.length} tài khoản chưa cập nhật được</Typography>
      {failures.map(row => <Typography key={row} variant="body2">{row}</Typography>)}</Alert>}
    {users.data && <>
      <TileGrid label="Thống kê tài khoản" min={140}>{tiles.map(tile => <StatTile key={tile.id} label={tile.label} value={tile.count} selected={tile.id ? values.module === tile.id : !term && !filterKeys.some(key => values[key])}
        onClick={() => tile.id ? setFilter('module', values.module === tile.id ? '' : tile.id) : clearAll()}/>)}</TileGrid>
      <Paper component="section" aria-label="Danh sách và bộ lọc tài khoản" variant="outlined" sx={{ borderRadius: 2, minWidth: 0 }}>
        <FilterBar search={{ label: 'Tìm tài khoản', placeholder: 'Họ tên, tên đăng nhập, email, mã nhân viên', value: search, onChange: value => patch({ username: value }) }}
          filters={filters} values={values} onChange={setFilter} onClear={clearAll}/>
        <DataTable label="Danh sách tài khoản" storageKey="users" rows={visible} columns={columns} rowKey={user => user.id} onOpen={open}
          summary={chosen.length ? 'Đã chọn ' + chosen.length + ' tài khoản' : visible.length + ' / ' + directory.length + ' tài khoản'}
          toolbar={chosen.length > 0 && <>
            {session?.user.role === 'director' && session.moduleAccess?.procurement && <Button size="small" variant="outlined" onClick={() => setAssigning(true)}>Cấp vai trò dự án</Button>}
            <Button size="small" variant="outlined" disabled={!editable.length} onClick={() => setBulk('sessions')}>Thu hồi phiên</Button>
            <Button size="small" variant="outlined" disabled={!editable.some(user => user.active && !user.locked)} onClick={() => setBulk('lock')}>Khóa đăng nhập</Button>
            <Button size="small" variant="outlined" disabled={!editable.some(user => user.locked)} onClick={() => setBulk('unlock')}>Mở khóa</Button>
            <Button size="small" onClick={() => setSelected(new Set())}>Bỏ chọn</Button>
          </>}
          sort={{ id: sortId, desc: params.get('desc') === '1' }} onSort={sort => patch({ sort: sort.id === 'name' && !sort.desc ? '' : sort.id, desc: sort.desc ? '1' : '' })}
          selection={{ selected, onChange: setSelected, label: user => user.displayName, can: user => user.id !== actorId }}
          paging={{ page, size, onPage: value => patch({ page: value ? String(value + 1) : '' }), onSize: value => patch({ size: value === 25 ? '' : String(value) }) }}
          empty={<EmptyState title={directory.length ? 'Không có tài khoản phù hợp' : 'Chưa có tài khoản trong phạm vi quản lý'} action={directory.length > 0 && <Button onClick={clearAll}>Xóa bộ lọc</Button>}/>}/>
      </Paper>
    </>}
    <ConfirmDialog open={Boolean(bulk)} title={bulk ? bulkText[bulk].title + ' cho ' + targets.length + ' tài khoản?' : ''} confirmLabel={bulk ? bulkText[bulk].confirm : ''} danger={bulk === 'lock'}
      busy={run.isPending} onClose={() => setBulk(undefined)} onConfirm={() => { if (bulk) run.mutate(bulk); }}>
      <Typography>{bulk === 'unlock' ? 'Các tài khoản này sẽ đăng nhập lại được.' : bulk === 'lock' ? 'Phiên hiện tại bị thu hồi và không thể đăng nhập cho đến khi được mở khóa.' : 'Người dùng cần đăng nhập lại trên mọi thiết bị.'}</Typography>
      <Box component="ul" sx={{ m: 0, pl: 2.5, maxHeight: 220, overflow: 'auto' }}>{targets.map(user => <li key={user.id}>{user.displayName}</li>)}</Box>
      {chosen.length > targets.length && <Typography variant="body2" color="text.secondary">Bỏ qua {chosen.length - targets.length} tài khoản không áp dụng được thao tác này.</Typography>}
    </ConfirmDialog>
    {assigning && <ProjectRoleDialog initialUsers={chosen.map(user => user.id)} onClose={done => { setAssigning(false); if (done) setSelected(new Set()); }}/>}
  </Stack>;
}

function Organization({ user }: { user: DirectoryUser }) {
  const position = user.position || user.affiliations?.find(row => row.position)?.position;
  const [first, ...rest] = user.memberships;
  return <>
    <Typography variant="body2">{first ? (first.company ?? 'Chưa đối soát công ty') + (first.unit ? ' · ' + first.unit : '') : user.role === 'director' ? 'Toàn hệ thống' : 'Chưa cấp phạm vi'}
      {rest.length > 0 && <Typography component="span" variant="body2" color="text.secondary" title={rest.map(row => [row.company, row.unit].filter(Boolean).join(' · ')).join('\n')}> và {rest.length} phạm vi khác</Typography>}</Typography>
    {position && <Typography variant="caption" color="text.secondary" display="block">{position}</Typography>}
  </>;
}
