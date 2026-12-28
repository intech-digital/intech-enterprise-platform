import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Link as RouterLink, useLocation, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { Alert, Box, Breadcrumbs, Button, ButtonBase, Chip, Drawer, Link, MenuItem, Paper, Stack, TablePagination, TextField, Typography } from '@mui/material';
import { coreApi, type Company, type Unit } from '../core-api';
import { useSession } from '../session';
import { normalizeVietnamese } from '../sales/liveFilters';
import { PageHeader, Register } from '../procurement/shared';
import LoadingState from '../LoadingState';
import { AccountEditor, type EditorSection } from './AccountEditor';
import { accountUrl, errorText, legacyState, loginState, matchesModule, moduleEditorTabs, moduleRoles, roleLabel, stateLabels, userModules, type AccountOptions, type DirectoryUser } from './model';
import { useAccountDirectory, useAdminCatalog } from './AdminPages';

const options = (values: Record<string, string>) => Object.entries(values).map(([id, label]) => ({ id, label }));
const legacyLabels = { both: 'Hai nguồn', one: 'Một nguồn', none: 'Chưa ghi nhận liên kết' };
const pageSizes = [10, 25, 50];

export default function UsersPage() {
  const session = useSession().data;
  const actorId = session?.user.id;
  const [params, setParams] = useSearchParams();
  const { id: pathId } = useParams();
  const navigate = useNavigate();
  const canonical = useLocation().pathname.startsWith('/admin/users');
  const users = useAccountDirectory();
  const catalog = useAdminCatalog(session?.administration?.modules === true);
  const companies = useQuery({ queryKey: ['account-companies', actorId], queryFn: () => coreApi<Company[]>('/api/core/companies') });
  const units = useQuery({ queryKey: ['account-units', actorId], queryFn: () => coreApi<Unit[]>('/api/core/units') });
  const roleOptions = useQuery({ queryKey: ['account-options', actorId], queryFn: () => coreApi<AccountOptions>('/api/core/account-directory/options') });
  const [search, setSearch] = useState(params.get('username') ?? '');
  const [localFilters, setFilters] = useState<Record<string, string>>({});
  const [selection, select] = useState<{ id: string; section: EditorSection } | null>();
  const [advanced, setAdvanced] = useState(false);
  const [page, setPage] = useState(0);
  const [pageSize, setPageSize] = useState(25);
  const [message, setMessage] = useState('');
  const directory = users.data ?? [];
  const modules = catalog.data?.modules.map(row => ({ id: row.application.code, label: row.application.name })) ?? moduleEditorTabs;
  const moduleLabels: Record<string, string> = { ...Object.fromEntries(modules.map(module => [module.id, module.label])),
    both: 'Nhiều phân hệ', none: 'Chưa cấp phân hệ' };
  const filters: Record<string, string> = { ...localFilters, modules: params.get('module') ?? '', role: params.get('role') ?? '', moduleRole: params.get('moduleRole') ?? '' };
  const entrySection = params.get('section') ?? params.get('module');
  const moduleSection = moduleEditorTabs.find(module => module.id === entrySection)?.id;
  const deepLink = pathId ?? params.get('account');
  const section = entrySection === 'security' || entrySection === 'profile' ? entrySection : moduleSection ?? 'summary';
  const entry = deepLink ? { id: deepLink, section } as const : selection;
  const selectedUser = directory.find(user => user.id === entry?.id);
  const term = normalizeVietnamese(search.trim());
  const visible = directory.filter(user =>
    normalizeVietnamese([user.username, user.displayName, user.email, user.employeeCode, user.position, user.procurementRole, user.salesRole].join(' ')).includes(term)
    && (!(filters.company || filters.unit) || user.memberships.some(grant => (!filters.company || grant.companyId === filters.company)
      && (!filters.unit || grant.businessUnitId === filters.unit)) || (!filters.unit && user.affiliations?.some(row => row.companyId === filters.company)))
    && (!(filters.department || filters.positionId) || user.affiliations?.some(row => (!filters.company || row.companyId === filters.company)
      && (!filters.department || row.departmentId === filters.department) && (!filters.positionId || row.positionId === filters.positionId)))
    && (!filters.position || user.position === filters.position) && (!filters.role || user.role === filters.role)
    && (!filters.state || loginState(user) === filters.state) && matchesModule(user, filters.modules)
    && (!filters.moduleRole || moduleRoles(filters.modules, userModules(user)[filters.modules]).some(role => role.code === filters.moduleRole))
    && (!filters.sales || user.salesRole === filters.sales) && (!filters.procurement || user.procurementRole === filters.procurement)
    && (!filters.legacy || legacyState(user) === filters.legacy));
  const currentPage = Math.min(page, Math.max(0, Math.ceil(visible.length / pageSize) - 1));
  const groupChoices = [
    { key: 'modules', label: 'Phân hệ', values: options(moduleLabels) },
    { key: 'state', label: 'Trạng thái đăng nhập', values: options(stateLabels) },
  ];
  const directoryOptions = (values: (string | null)[], label = (value: string) => value) => [...new Set(values.filter((value): value is string => Boolean(value)))].sort()
    .map(id => ({ id, label: label(id) }));
  const affiliations = directory.flatMap(row => row.affiliations ?? []).filter(row => !filters.company || row.companyId === filters.company);
  const organizationChoices = (kind: 'department' | 'position') => [...new Map(affiliations.flatMap(row => {
    const id = kind === 'department' ? row.departmentId : row.positionId;
    return id ? [[id, row[kind] ?? id] as const] : [];
  })).entries()].map(([id, label]) => ({ id, label }));
  const advancedChoices = [
    { key: 'company', label: 'Công ty', values: (companies.data ?? []).map(row => ({ id: row.id, label: row.name })) },
    { key: 'unit', label: 'Đơn vị', values: (units.data ?? []).filter(row => !filters.company || row.companyId === filters.company).map(row => ({ id: row.id, label: row.name })) },
    { key: 'department', label: 'Phòng ban', values: organizationChoices('department') },
    { key: 'positionId', label: 'Chức vụ', values: organizationChoices('position') },
    { key: 'position', label: 'Chức vụ đã ghi trong hồ sơ', values: directoryOptions(directory.map(row => row.position)) },
    { key: 'role', label: 'Vai trò ERP', values: directoryOptions(directory.map(row => row.role), value => roleLabel(value)) },
    ...(modules.some(row => row.id === filters.modules) ? [{ key: 'moduleRole', label: 'Vai trò phân hệ',
      values: Array.from(new Map(directory.flatMap(row => moduleRoles(filters.modules, userModules(row)[filters.modules])).map(role => [role.code, role.name])))
        .map(([id, label]) => ({ id, label })) }] : []),
    { key: 'sales', label: 'Vai trò Kinh doanh', values: directoryOptions(directory.filter(row => row.sales).map(row => row.salesRole), value => roleLabel(value, true)) },
    { key: 'procurement', label: 'Vai trò Mua hàng', values: directoryOptions(directory.map(row => row.procurementRole)) },
    { key: 'legacy', label: 'Liên kết Legacy', values: options(legacyLabels) },
  ];
  const allChoices = [...groupChoices, ...advancedChoices];
  const applied = allChoices.filter(filter => filters[filter.key]);
  const setFilter = (key: string, value: string) => {
    setPage(0);
    const parameter = key === 'modules' ? 'module' : key;
    if (['module', 'moduleRole', 'role'].includes(parameter)) {
      setParams(previous => {
        if (value) previous.set(parameter, value);
        else previous.delete(parameter);
        if (parameter === 'module') previous.delete('moduleRole');
        return previous;
      }, { replace: true, preventScrollReset: true });
      return;
    }
    setFilters(previous => ({ ...previous, [key]: value, ...(key === 'company' ? { unit: '', department: '', positionId: '' } : {}) }));
  };
  const clearSearch = () => {
    setSearch('');
    setPage(0);
    if (params.has('username')) setParams(previous => { previous.delete('username'); return previous; }, { replace: true, preventScrollReset: true });
  };
  const clearAll = () => {
    setSearch(''); setFilters({}); setPage(0);
    setParams(previous => { for (const key of ['username', 'module', 'role', 'moduleRole']) previous.delete(key); return previous; }, { replace: true, preventScrollReset: true });
  };
  const updateSearch = (value: string) => { setSearch(value); setPage(0); };
  const close = () => {
    select(null);
    if (pathId) {
      const next = new URLSearchParams(params);
      next.delete('section');
      navigate('/admin/users?' + next, { replace: true, preventScrollReset: true });
      return;
    }
    if (deepLink) setParams(previous => { previous.delete('account'); previous.delete('section'); return previous; }, { replace: true, preventScrollReset: true });
  };
  const show = (id: string, section: EditorSection) => {
    setMessage('');
    if (canonical && id !== 'new') navigate(accountUrl(id, section, params), { preventScrollReset: true });
    else select({ id, section });
  };
  const cardChoices = [
    { id: 'all', label: 'Tổng tài khoản', count: directory.length, selected: !term && !applied.length, apply: clearAll },
    { id: 'active', label: 'Đang hoạt động', count: directory.filter(row => loginState(row) === 'active').length,
      selected: filters.state === 'active', apply: () => setFilter('state', filters.state === 'active' ? '' : 'active') },
    ...[...modules.map(module => module.id), 'both', 'none'].map(id => ({ id, label: moduleLabels[id],
      count: directory.filter(row => matchesModule(row, id)).length, selected: filters.modules === id,
      apply: () => setFilter('modules', filters.modules === id ? '' : id) })),
  ];
  const filter = ({ key, label, values }: typeof allChoices[number]) => <TextField key={key} select size="small" id={'account-filter-' + key}
    label={label} value={filters[key] ?? ''} onChange={event => setFilter(key, event.target.value)} sx={{ minWidth: 0 }}>
    <MenuItem value="">Tất cả</MenuItem>{values.map(value => <MenuItem key={value.id} value={value.id}>{value.label}</MenuItem>)}
  </TextField>;
  const orgError = companies.error ?? units.error ?? roleOptions.error;

  return <Stack gap={{ xs: 1.5, md: 2.25 }} sx={{ minWidth: 0 }}>
    <Breadcrumbs aria-label="Đường dẫn">
      <Link component={RouterLink} to="/" underline="hover">Trang chủ ERP</Link>
      <Link component={RouterLink} to="/admin" underline="hover">Quản trị ERP</Link>
      <Typography color="text.primary">Quản lý tài khoản</Typography>
    </Breadcrumbs>
    <PageHeader title="Quản lý tài khoản" actions={<Button variant="contained" onClick={() => show('new', 'profile')}>Tạo tài khoản</Button>}/>
    {users.isPending && <LoadingState label="Đang tải tài khoản"/>}
    {users.error && <Alert severity="error" action={<Button color="inherit" onClick={() => void users.refetch()}>Tải lại</Button>}>{errorText(users.error)}</Alert>}
    {message && <Alert severity="success" onClose={() => setMessage('')}>{message}</Alert>}
    {users.data && <>
      <Box component="section" aria-label="Thống kê tài khoản" sx={{ display: 'grid', gap: 1, gridTemplateColumns: { xs: 'repeat(2,minmax(0,1fr))', sm: 'repeat(3,minmax(0,1fr))', lg: 'repeat(6,minmax(0,1fr))' } }}>
        {cardChoices.map(card => <ButtonBase key={card.id} onClick={card.apply} aria-pressed={card.selected}
          aria-label={card.label + ' · ' + card.count} sx={{ minWidth: 0, textAlign: 'left', justifyContent: 'flex-start', p: { xs: 1.25, md: 1.75 },
            border: 1, borderColor: card.selected ? 'primary.main' : 'divider', borderRadius: 2, bgcolor: card.selected ? 'action.selected' : 'background.paper',
            '&:hover': { bgcolor: 'action.hover' }, '&.Mui-focusVisible': { outline: '2px solid', outlineColor: 'primary.main', outlineOffset: 2 } }}>
          <Stack gap={.25}>
            <Typography variant="body2" color="text.secondary">{card.label}</Typography>
            <Typography variant="h5" fontWeight={750} sx={{ fontVariantNumeric: 'tabular-nums' }}>{card.count.toLocaleString('vi-VN')}</Typography>
          </Stack>
        </ButtonBase>)}
      </Box>
    </>}
    <Paper component="section" aria-label="Danh sách và bộ lọc tài khoản" variant="outlined" sx={{ p: { xs: 1.25, md: 2 }, minWidth: 0 }}>
      <Box sx={{ display: 'grid', gap: 1, gridTemplateColumns: { xs: 'repeat(2,minmax(0,1fr))', md: 'minmax(180px,1.5fr) minmax(135px,1fr) minmax(160px,1fr) auto' },
        '& > :first-of-type': { gridColumn: { xs: '1 / -1', md: 'auto' } } }}>
        <TextField size="small" label="Tìm tài khoản" type="search" placeholder="Họ tên, tên đăng nhập, email hoặc mã nhân viên" value={search} onChange={event => updateSearch(event.target.value)}/>
        {groupChoices.map(filter)}
        <Button variant="outlined" onClick={() => setAdvanced(true)} aria-haspopup="dialog" sx={{ gridColumn: { xs: '1 / -1', md: 'auto' } }}>
          Bộ lọc nâng cao{advancedChoices.filter(choice => filters[choice.key]).length > 0 && ` (${advancedChoices.filter(choice => filters[choice.key]).length})`}
        </Button>
      </Box>
      {(applied.length > 0 || term) && <Stack direction="row" gap={.75} flexWrap="wrap" alignItems="center" mt={1.25} aria-label="Điều kiện đang áp dụng">
        {term && <Chip size="small" label={'Tìm: ' + search.trim()} onDelete={clearSearch}/>}
        {applied.map(choice => <Chip size="small" key={choice.key} label={choice.label + ' · ' + (choice.values.find(value => value.id === filters[choice.key])?.label ?? filters[choice.key])}
          onDelete={() => setFilter(choice.key, '')}/>)}
        <Button size="small" onClick={clearAll}>Xóa tất cả bộ lọc</Button>
      </Stack>}
      {users.data && <Stack gap={1} mt={2}>
        <Typography variant="body2" color="text.secondary" role="status">{visible.length} / {directory.length} tài khoản</Typography>
        {visible.length ? <Register sticky stickyFirst={false} title="Danh sách tài khoản" rows={visible.slice(currentPage * pageSize, (currentPage + 1) * pageSize)} rowKey={user => user.id}
          headings={['Nhân viên', 'Tổ chức', 'Vai trò ERP', 'Phân hệ và vai trò', 'Đăng nhập', 'Thao tác']}
          render={user => [<Stack key="employee" sx={{ minWidth: 145, overflowWrap: 'anywhere' }}>
            <Button size="small" sx={{ alignSelf: 'start', px: 0, textAlign: 'left' }} onClick={() => show(user.id, moduleSection ?? 'summary')}>{user.displayName}</Button>
            <Typography variant="caption" color="text.secondary">{user.username}{user.employeeCode && ` · ${user.employeeCode}`}</Typography>
          </Stack>, <OrganizationCell key="organization" user={user}/>, roleLabel(user.role),
          <Stack key="modules" gap={.55} sx={{ minWidth: 132 }}>
            {Object.entries(userModules(user)).map(([code, assignment]) => <Button key={code} size="small"
              onClick={() => show(user.id, moduleEditorTabs.find(module => module.id === code)?.id ?? 'summary')}
              sx={{ p: 0, alignSelf: 'start', textAlign: 'left' }}>{moduleLabels[code] ?? code} · {moduleRoles(code, assignment).map(role => role.name).join(', ') || 'Xem quyền'}</Button>)}
            {Object.keys(userModules(user)).length === 0 && <Typography variant="body2" color="text.secondary">Chưa cấp phân hệ</Typography>}
          </Stack>, <Chip key="status" size="small" variant="outlined" color={loginState(user) === 'active' ? 'success' : loginState(user) === 'locked' ? 'warning' : 'default'} label={stateLabels[loginState(user)]}/>,
          <Stack key="actions" direction="row" gap={.5}>
            <Button size="small" aria-label={'Xem ' + user.username} onClick={() => show(user.id, moduleSection ?? 'summary')}>Xem</Button>
            {user.canEdit && <Button size="small" aria-label={'Sửa ' + user.username} onClick={() => show(user.id, moduleSection ?? 'profile')}>Sửa</Button>}
          </Stack>]}/>
          : <Alert severity="info" action={(term || applied.length > 0) && <Button color="inherit" onClick={clearAll}>Xóa bộ lọc</Button>}>
            {directory.length ? 'Không có tài khoản phù hợp với bộ lọc.' : 'Chưa có tài khoản trong phạm vi quản lý.'}</Alert>}
        {visible.length > 0 && <TablePagination component="div" count={visible.length} page={currentPage} rowsPerPage={pageSize} rowsPerPageOptions={pageSizes}
          labelRowsPerPage="Số dòng" labelDisplayedRows={({ from, to, count }) => `${from}–${to} / ${count}`}
          getItemAriaLabel={type => type === 'next' ? 'Trang sau' : type === 'previous' ? 'Trang trước' : type}
          onPageChange={(_, value) => setPage(value)} onRowsPerPageChange={event => { setPageSize(Number(event.target.value)); setPage(0); }}
          sx={{ '& .MuiTablePagination-toolbar': { px: 0, flexWrap: 'wrap', minHeight: 48 }, '& .MuiTablePagination-spacer': { display: { xs: 'none', sm: 'block' } } }}/>}
      </Stack>}
    </Paper>
    <Drawer anchor="right" open={advanced} onClose={() => setAdvanced(false)} slotProps={{ paper: { role: 'dialog', 'aria-modal': true, 'aria-labelledby': 'account-advanced-title', sx: { width: 'min(100%, 400px)' } } }}>
      <Stack gap={2} p={2.5}>
        <Typography component="h2" variant="h6" id="account-advanced-title">Bộ lọc nâng cao</Typography>
        {(companies.error || units.error) && <Alert severity="warning">Chưa tải được danh mục tổ chức.</Alert>}
        {advancedChoices.map(filter)}
        <Stack direction="row" justifyContent="space-between" gap={1}><Button onClick={clearAll}>Xóa tất cả</Button><Button variant="contained" onClick={() => setAdvanced(false)}>Xong</Button></Stack>
      </Stack>
    </Drawer>
    {entry && <AccountEditor key={entry.id} id={entry.id} initialSection={entry.section} row={selectedUser} actorId={actorId}
      companies={companies.data ?? []} units={units.data ?? []} options={roleOptions.data} optionsError={orgError}
      wholeCompany={companyId => session?.user.role === 'director' || session?.memberships.some(row => row.companyId === companyId && row.businessUnitId === null) === true}
      retryOptions={() => { void companies.refetch(); void units.refetch(); void roleOptions.refetch(); }} onClose={close} onMessage={setMessage}/>}
  </Stack>;
}

function OrganizationCell({ user }: { user: DirectoryUser }) {
  return <Stack gap={.35} sx={{ minWidth: 150, overflowWrap: 'anywhere' }}>
    <Typography variant="body2" fontWeight={650}>{user.position || user.affiliations?.find(row => row.position)?.position || 'Chưa cập nhật chức vụ'}</Typography>
    {user.affiliations?.length ? <Typography variant="caption">{[...new Set(user.affiliations.flatMap(row => row.department ? [row.department] : []))].join(' · ')}</Typography> : null}
    {user.memberships.length ? <Typography variant="body2">{user.memberships[0].company ?? 'Chưa đối soát công ty'}{user.memberships[0].unit && ' · ' + user.memberships[0].unit}</Typography>
      : <Typography variant="caption" color="text.secondary">Chưa cấp phạm vi tổ chức</Typography>}
    {user.memberships.length > 1 && <Box component="details" sx={{ '& summary': { cursor: 'pointer', color: 'primary.main', fontSize: '0.82rem' } }}>
      <summary>{user.memberships.length - 1} phạm vi khác</summary>
      {user.memberships.slice(1).map(row => <Typography key={row.companyId + (row.businessUnitId ?? '')} variant="body2">{row.company ?? 'Chưa đối soát công ty'}{row.unit && ' · ' + row.unit}</Typography>)}
    </Box>}
  </Stack>;
}
