import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link as RouterLink, Navigate, useNavigate, useSearchParams } from 'react-router-dom';
import { Alert, Button, Checkbox, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel, MenuItem, Paper, Stack, Table, TableBody, TableCell, TableHead, TableRow, Tabs, Tab, TextField, Typography, Chip } from '@mui/material';
import { coreApi, clearCsrf, CoreError, type User, type Company, type Unit, type Grant, type Audit } from './core-api';
import { openRecordDetails, recordDetailsStyle } from './recordDetails';
import { normalizeVietnamese } from './sales/liveFilters';
import LoadingState from './LoadingState';
import { DetailButton, DetailDrawer, FormGrid, PageHeader, RecordFacts, Register, Section } from './procurement/shared';
import { useProcurementContext } from './procurement/Workspace';

export { CoreGuard, SessionLinks, useSession } from './session';
import { useSession } from './session';
const errorText = (e: Error | null) => e instanceof CoreError ? e.message : 'Không thể xử lý yêu cầu. Vui lòng thử lại.';
const roleLabels: Record<string, string> = { viewer: 'Người dùng ERP', sale: 'Nhân viên kinh doanh', manager: 'Quản lý', admin: 'Quản trị', director: 'Giám đốc' };
const salesRoleLabels: Record<string, string> = { ...roleLabels, viewer: 'Chỉ đọc Kinh doanh' };
type Profile = { employeeCode: string | null; email: string | null; phone: string | null; position: string | null };
type SalesGrant = { enabled: boolean; role: string; scopes: Grant[] };
type DirectoryUser = User & { locked: boolean; hasCredential: boolean; canEdit: boolean; position: string | null;
  sales: boolean; procurement: boolean; salesRole: string | null; procurementRole: string | null;
  linkedSales: boolean; linkedProcurement: boolean; memberships: (Grant & { company: string | null; unit: string | null })[] };
type AccountDetails = { user: User; memberships: Grant[]; profile: Profile | null; sales: SalesGrant | null;
  canEdit: boolean; canManageSales: boolean; procurementRole: string | null; links: { normalizedUsername: string; source: string }[];
  events: { action: string; at: string; actor: string | null; details: string | null }[] };
const emptyProfile: Profile = { employeeCode: null, email: null, phone: null, position: null };
const emptySales: SalesGrant = { enabled: false, role: 'viewer', scopes: [] };
const moduleKey = (user: DirectoryUser) => user.sales ? (user.procurement ? 'both' : 'sales') : (user.procurement ? 'procurement' : 'none');
const moduleLabels: Record<string, string> = { both: 'Cả hai phân hệ', sales: 'Kinh doanh', procurement: 'Mua hàng', none: 'Chưa cấp phân hệ' };
const loginState = (user: DirectoryUser) => !user.active ? 'inactive' : user.locked ? 'locked'
  : !user.hasCredential ? 'unprovisioned' : user.mustChangePassword ? 'reset' : 'active';
const stateLabels: Record<string, string> = { inactive: 'Ngừng hoạt động', locked: 'Tạm khóa', unprovisioned: 'Chưa có mật khẩu ERP',
  reset: 'Cần đổi mật khẩu', active: 'Hoạt động' };
export function LoginPage() {
  const [username, setUsername] = useState(''); const [password, setPassword] = useState(''); const cache = useQueryClient(); const navigate = useNavigate();
  const login = useMutation({ mutationFn: () => coreApi<User>('/api/auth/login', 'POST', { username, password }), onSuccess: async u => { setPassword(''); clearCsrf(); await cache.cancelQueries(); cache.clear(); await cache.fetchQuery({ queryKey: ['session'], queryFn: () => coreApi('/api/auth/me') }); navigate(u.mustChangePassword ? '/password' : '/', { replace: true }); } });
  return <Paper variant="outlined" sx={{ p: { xs: 2.5, sm: 4 }, mt: { xs: 2, sm: 4 }, maxWidth: 440, mx: 'auto' }}><Stack component="form" spacing={3} onSubmit={(e: FormEvent) => { e.preventDefault(); login.mutate(); }}><Typography component="h1" variant="h4">Đăng nhập</Typography><Typography color="text.secondary">Sử dụng tài khoản INTECH của bạn để truy cập ERP.</Typography>
    <TextField label="Tên đăng nhập" autoComplete="username" required value={username} onChange={e => setUsername(e.target.value)} inputProps={{ maxLength: 80 }}/><TextField label="Mật khẩu" type="password" autoComplete="current-password" required value={password} onChange={e => setPassword(e.target.value)} inputProps={{ maxLength: 128 }}/>
    {login.isError && <Alert severity="error">{errorText(login.error)}</Alert>}<Button variant="contained" type="submit" loading={login.isPending}>Đăng nhập</Button></Stack></Paper>;
}
export function ProfilePage() {
  const s = useSession(); const u = s.data?.user;
  return <Stack spacing={3}><Typography component="h1" variant="h4">Hồ sơ của tôi</Typography>{u && <Paper variant="outlined" sx={{ p: 3 }}><Typography variant="h6">{u.displayName}</Typography><Typography color="text.secondary">{u.username}</Typography><Chip label={roleLabels[u.role] ?? u.role} sx={{ mt: 2 }}/><Typography sx={{ mt: 2 }}>{u.role === 'director' ? 'Phạm vi: Toàn hệ thống' : `Phạm vi được cấp: ${s.data?.memberships.length ?? 0}`}</Typography><Button component={RouterLink} to="/password">Đổi mật khẩu</Button></Paper>}</Stack>;
}
export function PasswordPage({ procurement = false }: { procurement?: boolean } = {}) {
  const s = useSession(); const [oldPassword, setOld] = useState(''); const [password, setNew] = useState(''); const cache = useQueryClient(); const navigate = useNavigate();
  const [confirmation, confirm] = useState('');
  const mismatch = procurement && confirmation !== password;
  const change = useMutation({ mutationFn: () => coreApi('/api/auth/password', 'POST', { oldPassword, password }), onSuccess: () => { setOld(''); setNew(''); clearCsrf(); cache.clear(); navigate('/login'); } });
  if (s.isPending) return <LoadingState label="Đang tải phiên"/>;
  if (!s.data) return <Navigate to="/login" replace/>;
  return <Paper variant="outlined" sx={{ p: 3, maxWidth: 520, ...(procurement && { mx: 'auto', width: '100%' }) }}>
    <Stack component="form" spacing={2.5} onSubmit={event => { event.preventDefault(); if (!mismatch && !change.isPending) change.mutate(); }}>
      <Typography variant="h4" component="h1">Đổi mật khẩu</Typography>
      {s.data.user.mustChangePassword && <Alert severity="warning">Bạn cần đổi mật khẩu ban đầu trước khi tiếp tục.</Alert>}
      <TextField required label="Mật khẩu hiện tại" type="password" autoComplete="current-password" value={oldPassword} onChange={e => setOld(e.target.value)}/>
      <TextField required label="Mật khẩu mới" type="password" autoComplete="new-password" helperText="Từ 12 đến 128 ký tự. Sau khi đổi, đăng nhập lại."
        slotProps={{ htmlInput: { minLength: 12, maxLength: 128 } }} value={password} onChange={e => setNew(e.target.value)}/>
      {procurement && <TextField required label="Nhập lại mật khẩu mới" type="password" autoComplete="new-password"
        error={Boolean(confirmation && mismatch)} helperText={confirmation && mismatch ? 'Hai mật khẩu mới phải giống nhau.' : undefined}
        value={confirmation} onChange={event => confirm(event.target.value)} slotProps={{ htmlInput: { maxLength: 128 } }}/>}
      {change.isError && <Alert severity="error">{errorText(change.error)}</Alert>}
      <Button type="submit" variant="contained" loading={change.isPending} disabled={mismatch}>Lưu mật khẩu mới</Button>
      {procurement && !s.data.user.mustChangePassword && <Button component={RouterLink} to="/procurement">Hủy</Button>}
    </Stack>
  </Paper>;
}

export function UsersPage() {
  const cache = useQueryClient();
  const session = useSession();
  const [params] = useSearchParams();
  const actorId = session.data?.user.id;
  const director = session.data?.user.role === 'director';
  const users = useQuery({ queryKey: ['account-directory', actorId], queryFn: () => coreApi<DirectoryUser[]>('/api/core/account-directory') });
  const companies = useQuery({ queryKey: ['account-companies', actorId], queryFn: () => coreApi<Company[]>('/api/core/companies') });
  const units = useQuery({ queryKey: ['account-units', actorId], queryFn: () => coreApi<Unit[]>('/api/core/units') });
  const [search, setSearch] = useState(params.get('username') ?? '');
  const [filters, setFilters] = useState<Record<string, string>>({});
  const [editing, setEditing] = useState<AccountDetails | 'new' | null>(null);
  const [tab, setTab] = useState('profile');
  const [username, setUsername] = useState('');
  const [displayName, setName] = useState('');
  const [profile, setProfile] = useState<Profile>(emptyProfile);
  const [role, setRole] = useState('viewer');
  const [active, setActive] = useState(true);
  const [grants, setGrants] = useState<Grant[]>([]);
  const [sales, setSales] = useState<SalesGrant>(emptySales);
  const [initialPassword, setPassword] = useState('');
  const [detailError, setDetailError] = useState('');
  const [result, setResult] = useState('');
  const [loading, setLoading] = useState('');
  const account = editing && editing !== 'new' ? editing : null;
  const readOnly = editing !== 'new' && !account?.canEdit;
  const option = (values: Record<string, string>) => Object.entries(values).map(([id, label]) => ({ id, label }));
  const procurementRoles = [...new Set(users.data?.map(user => user.procurementRole).filter((value): value is string => Boolean(value)))];
  const directory = users.data ?? [];
  const visibleUsers = directory.filter(user =>
    normalizeVietnamese([user.username, user.displayName, user.position, user.procurementRole, user.salesRole].join(' ')).includes(normalizeVietnamese(search.trim()))
    && (!filters.company || user.memberships.some(grant => grant.companyId === filters.company && (!filters.unit || grant.businessUnitId === filters.unit)))
    && (!filters.company && filters.unit ? user.memberships.some(grant => grant.businessUnitId === filters.unit) : true)
    && (!filters.position || user.position === filters.position)
    && (!filters.role || user.role === filters.role) && (!filters.state || loginState(user) === filters.state)
    && (!filters.modules || moduleKey(user) === filters.modules)
    && (!filters.sales || user.salesRole === filters.sales)
    && (!filters.procurement || user.procurementRole === filters.procurement)
    && (!filters.legacy || (user.linkedSales && user.linkedProcurement ? 'both' : user.linkedSales || user.linkedProcurement ? 'one' : 'none') === filters.legacy));
  const filterChoices = [
    { key: 'company', label: 'Công ty', values: companies.data?.map(row => ({ id: row.id, label: row.name })) ?? [] },
    { key: 'unit', label: 'Đơn vị', values: (units.data ?? []).filter(row => !filters.company || row.companyId === filters.company).map(row => ({ id: row.id, label: row.name })) },
    { key: 'position', label: 'Chức vụ', values: [...new Set(directory.map(row => row.position).filter(Boolean))].map(value => ({ id: value!, label: value! })) },
    { key: 'role', label: 'Vai trò ERP', values: option(roleLabels) },
    { key: 'modules', label: 'Phân hệ', values: option(moduleLabels) },
    { key: 'sales', label: 'Vai trò Kinh doanh', values: option(salesRoleLabels) },
    { key: 'procurement', label: 'Vai trò Mua hàng', values: procurementRoles.map(value => ({ id: value, label: value })) },
    { key: 'state', label: 'Trạng thái đăng nhập', values: option(stateLabels) },
    { key: 'legacy', label: 'Liên kết Legacy', values: option({ both: 'Hai nguồn', one: 'Một nguồn', none: 'Chưa ghi nhận liên kết' }) },
  ];
  function apply(detail: AccountDetails | 'new') {
    setEditing(detail);
    setUsername(detail === 'new' ? '' : detail.user.username);
    setName(detail === 'new' ? '' : detail.user.displayName);
    setRole(detail === 'new' ? 'viewer' : detail.user.role);
    setActive(detail === 'new' || detail.user.active);
    setProfile(detail === 'new' ? emptyProfile : detail.profile ?? emptyProfile);
    setGrants(detail === 'new' ? [] : detail.memberships);
    setSales(detail === 'new' ? emptySales : detail.sales ?? emptySales);
  }
  async function open(user: DirectoryUser | 'new') {
    setDetailError(''); setResult(''); setTab('profile'); setPassword(''); save.reset();
    if (user === 'new') { apply('new'); return; }
    setLoading(user.id);
    try { apply(await coreApi<AccountDetails>('/api/core/users/' + user.id + '/account-details')); }
    catch (error) { setDetailError(errorText(error as Error)); }
    finally { setLoading(''); }
  }
  const save = useMutation({
    mutationFn: (action: 'account' | 'sales' | 'password' | 'sessions') => {
      const root = '/api/core/users' + (account ? '/' + account.user.id : '');
      if (action === 'sales') return coreApi(root + '/sales-access', 'PUT', sales, account?.user.version);
      if (action === 'password') return coreApi(root + '/reset-password', 'POST', { password: initialPassword }, account?.user.version);
      if (action === 'sessions') return coreApi(root + '/revoke-sessions', 'POST', undefined, account?.user.version);
      return coreApi(root, account ? 'PUT' : 'POST', { username, displayName, role, active, memberships: grants,
        profile, initialPassword: account ? null : initialPassword }, account?.user.version);
    },
    onSuccess: async (_, action) => {
      setPassword('');
      await cache.invalidateQueries({ queryKey: ['account-directory', actorId] });
      await cache.invalidateQueries({ queryKey: ['procurement'] });
      if (!account) { setEditing(null); setResult('Đã tạo tài khoản.'); return; }
      try {
        apply(await coreApi<AccountDetails>('/api/core/users/' + account.user.id + '/account-details'));
        setResult(action === 'sessions' || action === 'password' ? 'Đã thu hồi các phiên hiện tại của tài khoản.' : 'Đã lưu thay đổi.');
      } catch (error) {
        setEditing(null); setDetailError(errorText(error as Error));
      }
    },
  });
  const close = () => { if (!save.isPending) { setEditing(null); setPassword(''); } };
  const changeProfile = (key: keyof Profile, value: string) => setProfile(previous => ({ ...previous, [key]: value }));
  return <Stack spacing={2}>
    <PageHeader title="Quản lý tài khoản" actions={<Button variant="contained" disabled={Boolean(loading)}
      onClick={() => void open('new')}>Tạo tài khoản</Button>}/>
    {users.isPending && <LoadingState label="Đang tải tài khoản"/>}
    {(users.isError || detailError) && <Alert severity="error">{detailError || errorText(users.error)}</Alert>}
    {result && !editing && <Alert severity="success">{result}</Alert>}
    {users.data && <Stack direction="row" flexWrap="wrap" gap={1}>
      {Object.entries(moduleLabels).map(([key, label]) => <Chip key={key} size="small" variant="outlined"
        label={label + ' · ' + directory.filter(user => moduleKey(user) === key).length}/>)}
      <Chip size="small" variant="outlined" label={'Đăng nhập được · ' + directory.filter(user => loginState(user) === 'active').length}/>
    </Stack>}
    <Paper variant="outlined" sx={{ p: 2 }}>
      <Stack direction={{ xs: 'column', sm: 'row' }} flexWrap="wrap" gap={1} mb={2}>
        <TextField label="Tìm tài khoản" type="search" value={search} onChange={event => setSearch(event.target.value)} sx={{ width: { sm: 265 } }}/>
        {filterChoices.map(filter => <TextField key={filter.key} select label={filter.label} value={filters[filter.key] ?? ''} sx={{ minWidth: 150 }}
          onChange={event => setFilters(previous => ({ ...previous, [filter.key]: event.target.value, ...(filter.key === 'company' ? { unit: '' } : {}) }))}>
          <MenuItem value="">Tất cả</MenuItem>{filter.values.map(value => <MenuItem key={value.id} value={value.id}>{value.label}</MenuItem>)}
        </TextField>)}
      </Stack>
      {users.data && <Register sticky title="Danh sách tài khoản" rows={visibleUsers} rowKey={user => user.id}
        headings={['Họ tên / tài khoản', 'Công ty và đơn vị', 'Chức vụ', 'Vai trò ERP', 'Phân hệ', 'Vai trò Kinh doanh', 'Vai trò Mua hàng', 'Đăng nhập', 'Legacy', 'Thao tác']}
        render={user => [<Stack key="user"><Typography fontWeight={650}>{user.displayName}</Typography>
          <Typography variant="caption" color="text.secondary">{user.username}</Typography></Stack>,
          <Stack key="scope">{user.memberships.map(item => <Typography variant="body2" key={item.companyId + (item.businessUnitId ?? '')}>
            {[item.company, item.unit].filter(Boolean).join(' · ')}</Typography>)}</Stack>,
          user.position, roleLabels[user.role] ?? user.role, moduleLabels[moduleKey(user)],
          user.sales && user.salesRole ? salesRoleLabels[user.salesRole] ?? user.salesRole : '—',
          user.procurementRole ?? (user.procurement ? 'Theo quyền dự án' : '—'), stateLabels[loginState(user)],
          [user.linkedSales ? 'Kinh doanh' : null, user.linkedProcurement ? 'Mua hàng' : null].filter(Boolean).join(' · ') || '—',
          <Button key="actions" disabled={Boolean(loading)} onClick={() => void open(user)}
            aria-label={(user.canEdit ? 'Sửa ' : 'Xem ') + user.username}>{user.canEdit ? 'Sửa' : 'Xem'}</Button>]}/>}
    </Paper>
    <Dialog open={editing !== null} onClose={close} fullWidth maxWidth="md">
      <DialogTitle>{editing === 'new' ? 'Tạo tài khoản' : account?.user.displayName ?? 'Tài khoản ERP'}</DialogTitle>
      <DialogContent dividers>
        <Tabs value={tab} onChange={(_, value: string) => { setTab(value); setPassword(''); save.reset(); setResult(''); }}
          variant="scrollable" scrollButtons="auto" aria-label="Quản trị tài khoản">
          <Tab value="profile" label="Thông tin chung"/><Tab value="core" label="Quyền ERP"/>
          {account && <Tab value="sales" label="Kinh doanh"/>}{account && <Tab value="procurement" label="Mua hàng"/>}
          {account && <Tab value="links" label="Liên kết Legacy"/>}{account && <Tab value="history" label="Lịch sử"/>}
        </Tabs>
        <Stack gap={2} pt={2}>
          {result && <Alert severity="success">{result}</Alert>}
          {save.isError && <Alert severity="error">{errorText(save.error)}</Alert>}
          {tab === 'profile' && <FormGrid>
            <TextField label="Tên đăng nhập" value={username} disabled={readOnly} onChange={event => setUsername(event.target.value)} required/>
            <TextField label="Họ tên hiển thị" value={displayName} disabled={readOnly} onChange={event => setName(event.target.value)} required/>
            {([{ key: 'employeeCode', label: 'Mã nhân viên' }, { key: 'email', label: 'Email' }, { key: 'phone', label: 'Số điện thoại' },
              { key: 'position', label: 'Chức vụ' }] as const).map(field => <TextField key={field.key} label={field.label} disabled={readOnly}
              value={profile[field.key] ?? ''} onChange={event => changeProfile(field.key, event.target.value)}/>)}
          </FormGrid>}
          {tab === 'core' && <>
            <FormGrid>
              <TextField select label="Vai trò ERP" value={role} disabled={readOnly} onChange={event => setRole(event.target.value)}>
                {['viewer', 'sale', 'manager', ...(director || readOnly ? ['admin', 'director'] : [])].map(value => <MenuItem key={value} value={value}>{roleLabels[value]}</MenuItem>)}
              </TextField>
              <FormControlLabel label="Tài khoản hoạt động" control={<Checkbox checked={active} disabled={readOnly}
                onChange={event => setActive(event.target.checked)}/>}/>
            </FormGrid>
            <AccountScopeEditor key="core" title="Phạm vi tổ chức ERP" grants={grants} set={setGrants}
              companies={companies.data ?? []} units={units.data ?? []} disabled={readOnly}/>
            {!readOnly && <TextField label={editing === 'new' ? 'Mật khẩu ban đầu' : 'Mật khẩu đặt lại'}
              type="password" autoComplete="new-password" value={initialPassword} onChange={event => setPassword(event.target.value)}
              helperText="Ít nhất 12 ký tự. Người dùng sẽ đổi mật khẩu khi đăng nhập."/>}
            {account?.canEdit && <Stack direction="row" flexWrap="wrap" gap={1}>
              <Button disabled={save.isPending || initialPassword.length < 12} onClick={() => save.mutate('password')}>Đặt lại mật khẩu</Button>
              <Button color="warning" disabled={save.isPending} onClick={() => save.mutate('sessions')}>Thu hồi phiên đăng nhập</Button>
            </Stack>}
          </>}
          {tab === 'sales' && account && <>
            {!account.sales && <Alert severity="info">Tài khoản chưa có cấu hình quyền Kinh doanh riêng.</Alert>}
            <FormGrid>
              <FormControlLabel label="Cho phép truy cập Kinh doanh" control={<Checkbox checked={sales.enabled} disabled={!account.canManageSales}
                onChange={event => setSales({ ...sales, enabled: event.target.checked })}/>}/>
              <TextField select label="Vai trò nghiệp vụ Kinh doanh" value={sales.role} disabled={!account.canManageSales}
                onChange={event => setSales({ ...sales, role: event.target.value })}>
                {['viewer', 'sale', 'manager', 'admin'].map(value => <MenuItem key={value} value={value}>{salesRoleLabels[value]}</MenuItem>)}
              </TextField>
            </FormGrid>
            <AccountScopeEditor key="sales" title="Phạm vi khách hàng và cơ hội" grants={sales.scopes} set={scopes => setSales({ ...sales, scopes })}
              companies={companies.data ?? []} units={units.data ?? []} disabled={!account.canManageSales}/>
          </>}
          {tab === 'procurement' && account && <>
            <RecordFacts fields={[[ 'Vai trò Mua hàng', account.procurementRole ?? 'Theo quyền dự án đã cấp' ]]}/>
            <Button component={RouterLink} to="/procurement/projects?view=access" sx={{ alignSelf: 'flex-start' }}>Mở phân quyền dự án</Button>
          </>}
          {tab === 'links' && account && <Register title="Liên kết tên đăng nhập Legacy" rows={account.links}
            rowKey={row => row.source + row.normalizedUsername} headings={['Nguồn', 'Tên đăng nhập liên kết']}
            render={row => [row.source === 'sales' ? 'Kinh doanh' : 'Mua hàng', row.normalizedUsername]}/>}
          {tab === 'history' && account && <Register title="Lịch sử quản trị" rows={account.events} rowKey={row => row.at + row.action}
            headings={['Thời gian', 'Người thực hiện', 'Thay đổi']}
            render={row => [new Date(row.at).toLocaleString('vi-VN'), row.actor, ({
              user_created: 'Tạo tài khoản', user_updated: 'Cập nhật tài khoản', password_reset: 'Đặt lại mật khẩu',
              password_changed: 'Đổi mật khẩu', sessions_revoked: 'Thu hồi phiên', 'identity.sales_access_updated': 'Đổi quyền Kinh doanh',
            } as Record<string, string>)[row.action] ?? row.action]}/>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={close} disabled={save.isPending}>Đóng</Button>
        {tab === 'sales' && account?.canManageSales &&
          <Button variant="contained" disabled={save.isPending || sales.enabled && !sales.scopes.length} onClick={() => save.mutate('sales')}>Lưu quyền Kinh doanh</Button>}
        {!readOnly && ['profile', 'core'].includes(tab) &&
          <Button variant="contained" disabled={save.isPending || !username.trim() || !displayName.trim()
            || (editing === 'new' && initialPassword.length < 12)}
            onClick={() => save.mutate('account')}>Lưu tài khoản</Button>}
      </DialogActions>
    </Dialog>
  </Stack>;
}

function AccountScopeEditor({ title, grants, set, companies, units, disabled }: {
  title: string; grants: Grant[]; set: (value: Grant[]) => void; companies: Company[]; units: Unit[]; disabled: boolean;
}) {
  const [company, select] = useState('');
  const [unit, setUnit] = useState('');
  const pending = { companyId: company, businessUnitId: unit || null };
  return <Stack gap={1}>
    <Typography variant="subtitle2">{title}</Typography>
    {grants.map(grant => <Stack key={grant.companyId + (grant.businessUnitId ?? '')} direction="row" alignItems="center" gap={1}>
      <Typography sx={{ flex: 1 }}>{companies.find(row => row.id === grant.companyId)?.name ?? 'Công ty ngoài phạm vi'}
        {' · '}{grant.businessUnitId ? units.find(row => row.id === grant.businessUnitId)?.name ?? 'Đơn vị ngoài phạm vi' : 'Toàn công ty'}</Typography>
      {!disabled && <Button onClick={() => set(grants.filter(row => row !== grant))}>Gỡ</Button>}
    </Stack>)}
    {!disabled && <FormGrid>
      <TextField select label="Công ty cấp quyền" value={company} onChange={event => { select(event.target.value); setUnit(''); }}>
        <MenuItem value="">Chọn công ty</MenuItem>{companies.filter(row => row.active).map(row => <MenuItem key={row.id} value={row.id}>{row.name}</MenuItem>)}
      </TextField>
      <TextField select label="Phạm vi đơn vị" value={unit} disabled={!company} onChange={event => setUnit(event.target.value)}>
        <MenuItem value="">Toàn công ty</MenuItem>{units.filter(row => row.active && row.companyId === company)
          .map(row => <MenuItem key={row.id} value={row.id}>{row.name}</MenuItem>)}
      </TextField>
      <Button disabled={!company || grants.some(row => row.companyId === company && row.businessUnitId === pending.businessUnitId)}
        onClick={() => set([...grants, pending])}>Thêm phạm vi</Button>
    </FormGrid>}
  </Stack>;
}

function ProjectCount({ company, unit }: { company: string; unit?: string }) {
  const { workspace } = useProcurementContext();
  return workspace.projects.filter(project => project.companyId === company && (!unit || project.businessUnitId === unit)).length;
}

export function OrganizationPage({ procurement = false }: { procurement?: boolean } = {}) {
  const cache = useQueryClient(); const session = useSession(); const companies = useQuery({ queryKey: ['companies'], queryFn: () => coreApi<Company[]>('/api/core/companies') }); const units = useQuery({ queryKey: ['units'], queryFn: () => coreApi<Unit[]>('/api/core/units') });
  const [editing, setEditing] = useState<Company | Unit | 'new-company' | 'new-unit' | null>(null); const [kind, setKind] = useState<'companies' | 'units'>('companies'); const [code, setCode] = useState(''); const [name, setName] = useState(''); const [companyId, setCompany] = useState(''); const [line, setLine] = useState(''); const [location, setLocation] = useState(''); const [active, setActive] = useState(true);
  const open = (k: 'companies' | 'units', value?: Company | Unit) => { save.reset(); setKind(k); setEditing(value ?? (k === 'companies' ? 'new-company' : 'new-unit')); setCode(value?.code ?? ''); setName(value?.name ?? ''); setActive(value?.active ?? true); setCompany(value && 'companyId' in value ? value.companyId : ''); setLine(value && 'line' in value ? value.line : ''); setLocation(value && 'location' in value ? value.location : ''); };
  const save = useMutation({ mutationFn: () => { const existing = typeof editing === 'object' && editing !== null ? editing : null; return coreApi('/api/core/' + kind + (existing ? '/' + existing.id : ''), existing ? 'PUT' : 'POST', kind === 'companies' ? { code, name, active } : { companyId, code, name, line, location, active }, existing?.version); }, onSuccess: async () => { setEditing(null); await cache.invalidateQueries({ queryKey: ['companies'] }); await cache.invalidateQueries({ queryKey: ['units'] }); } });
  const [tab, setTab] = useState<'companies' | 'units'>('companies');
  const [search, setSearch] = useState('');
  const [status, setStatus] = useState('');
  const [parent, setParent] = useState('');
  const [viewing, view] = useState<Company | Unit>();
  if (procurement) {
    const parents = new Map(companies.data?.map(row => [row.id, row]));
    const companyName = (id: string) => {
      const row = parents.get(id);
      return row ? row.code + ' · ' + row.name : 'Ngoài phạm vi hiển thị';
    };
    const matches = (row: Company | Unit, related = '') => (status === '' || row.active === (status === 'active'))
      && normalizeVietnamese([row.code, row.name, related].join(' ')).includes(normalizeVietnamese(search.trim()));
    const companyRows = (companies.data ?? []).filter(row => matches(row));
    const unitRows = (units.data ?? []).filter(row => (!parent || row.companyId === parent) && matches(row, companyName(row.companyId)));
    const activeLabel = (row: Company | Unit) => row.active ? 'Đang hoạt động' : 'Ngừng hoạt động';
    const openActions = (row: Company | Unit) => <DetailButton onClick={() => view(row)}>{row.name}</DetailButton>;
    const selectedUnit = viewing && 'companyId' in viewing ? viewing : undefined;
    const selectedCompany = viewing && !selectedUnit ? viewing : undefined;
    return <Stack gap={2}>
      <PageHeader title="Công ty và đơn vị kinh doanh" actions={tab === 'units' || session.data?.user.role === 'director' ?
        <Button variant="contained" onClick={() => open(tab)}>{tab === 'companies' ? 'Thêm công ty' : 'Thêm đơn vị'}</Button> : undefined}/>
      <Section title="Cơ cấu tổ chức">
        <Tabs value={tab} onChange={(_, value: 'companies' | 'units') => setTab(value)} aria-label="Danh mục tổ chức">
          <Tab value="companies" label="Công ty"/><Tab value="units" label="Đơn vị kinh doanh"/>
        </Tabs>
        <Stack direction={{ xs: 'column', sm: 'row' }} flexWrap="wrap" gap={2}>
          <TextField size="small" label="Tìm theo mã hoặc tên" value={search} onChange={event => setSearch(event.target.value)}/>
          <TextField size="small" select label="Trạng thái tổ chức" sx={{ minWidth: { sm: '12rem' } }} value={status} onChange={event => setStatus(event.target.value)}>
            <MenuItem value="">Tất cả</MenuItem><MenuItem value="active">Đang hoạt động</MenuItem><MenuItem value="inactive">Ngừng hoạt động</MenuItem>
          </TextField>
          {tab === 'units' && <TextField size="small" select label="Công ty chủ quản" sx={{ minWidth: { sm: '14rem' }, maxWidth: '100%' }} value={parent} onChange={event => setParent(event.target.value)}>
            <MenuItem value="">Tất cả công ty</MenuItem>
            {companies.data?.map(row => <MenuItem key={row.id} value={row.id}>{row.name}</MenuItem>)}
          </TextField>}
        </Stack>
        {(companies.isPending || units.isPending) && <LoadingState label="Đang tải công ty và đơn vị"/>}
        {(companies.isError || units.isError) && <Alert severity="error">{errorText(companies.error || units.error)}</Alert>}
        {companies.isSuccess && units.isSuccess && (tab === 'companies'
          ? <Register title="Công ty" rows={companyRows} rowKey={row => row.id} headings={['Mã công ty', 'Công ty', 'Đơn vị trong phạm vi', 'Dự án được xem', 'Trạng thái']}
            render={row => [row.code, openActions(row), units.data.filter(unit => unit.companyId === row.id).length, <ProjectCount company={row.id}/>, activeLabel(row)]}/>
          : <Register title="Đơn vị kinh doanh" rows={unitRows} rowKey={row => row.id} headings={['Mã đơn vị', 'Đơn vị kinh doanh', 'Công ty chủ quản', 'Ngành hàng', 'Địa điểm', 'Dự án được xem', 'Trạng thái']}
            render={row => [row.code, openActions(row), companyName(row.companyId), row.line, row.location, <ProjectCount company={row.companyId} unit={row.id}/>, activeLabel(row)]}/>)}
      </Section>
      <DetailDrawer title={viewing?.name ?? 'Thông tin tổ chức'} subtitle={viewing?.code} open={Boolean(viewing)} close={() => view(undefined)}
        footer={viewing && ('companyId' in viewing || session.data?.user.role === 'director') && <Button variant="contained" onClick={() => {
          open('companyId' in viewing ? 'units' : 'companies', viewing); view(undefined);
        }}>Chỉnh sửa</Button>}>
        {selectedCompany && <>
          <Section title="Thông tin công ty">
            <RecordFacts fields={[
              ['Tên công ty', selectedCompany.name], ['Mã công ty', selectedCompany.code],
              ['Trạng thái', activeLabel(selectedCompany)], ['Dự án được xem', <ProjectCount company={selectedCompany.id}/>],
            ]}/>
          </Section>
          <Section title="Đơn vị kinh doanh trong phạm vi">
            <Register title="Đơn vị kinh doanh của công ty"
              rows={(units.data ?? []).filter(unit => unit.companyId === selectedCompany.id)} rowKey={row => row.id}
              headings={['Mã đơn vị', 'Tên đơn vị', 'Trạng thái']}
              render={row => [row.code, openActions(row), activeLabel(row)]}/>
          </Section>
        </>}
        {selectedUnit && <Section title="Thông tin đơn vị kinh doanh">
          <RecordFacts fields={[
            ['Tên đơn vị', selectedUnit.name], ['Mã đơn vị', selectedUnit.code],
            ['Công ty chủ quản', companyName(selectedUnit.companyId)], ['Trạng thái', activeLabel(selectedUnit)],
            ['Ngành hàng', selectedUnit.line || null], ['Địa điểm', selectedUnit.location || null],
            ['Dự án được xem', <ProjectCount company={selectedUnit.companyId} unit={selectedUnit.id}/>],
          ]}/>
        </Section>}
      </DetailDrawer>
      <DetailDrawer title={typeof editing === 'string' ? (kind === 'companies' ? 'Thêm công ty' : 'Thêm đơn vị')
        : (kind === 'companies' ? 'Chỉnh sửa công ty' : 'Chỉnh sửa đơn vị')} open={Boolean(editing)} close={() => setEditing(null)}
        footer={<><Button onClick={() => setEditing(null)}>Hủy</Button><Button variant="contained"
          disabled={!code.trim() || !name.trim() || save.isPending || (kind === 'units' && !companyId)}
          onClick={() => save.mutate()}>Lưu thay đổi</Button></>}>
        <FormGrid>
          <TextField required size="small" label="Tên" value={name} onChange={event => setName(event.target.value)}/>
          <TextField required size="small" label="Mã" value={code} onChange={event => setCode(event.target.value)}/>
        </FormGrid>
        {kind === 'units' && <>
          <TextField required size="small" select label="Công ty chủ quản" value={companyId} disabled={typeof editing === 'object'} onChange={event => setCompany(event.target.value)}>
            <MenuItem value="">Chọn công ty</MenuItem>
            {companies.data?.filter(row => row.active || row.id === companyId).map(row => <MenuItem key={row.id} value={row.id}>{row.name}</MenuItem>)}
          </TextField>
          <FormGrid>
            <TextField size="small" label="Ngành hàng" value={line} onChange={event => setLine(event.target.value)}/>
            <TextField size="small" label="Địa điểm" value={location} onChange={event => setLocation(event.target.value)}/>
          </FormGrid>
        </>}
        <FormControlLabel label="Đang hoạt động" control={<Checkbox checked={active} onChange={event => setActive(event.target.checked)}/>}/>
        {save.isError && <Alert severity="error">{errorText(save.error)}</Alert>}
      </DetailDrawer>
    </Stack>;
  }
  return <Stack spacing={3}><Typography component="h1" variant="h4">{procurement ? "Công ty" : "Công ty & đơn vị"}</Typography>{(companies.isPending || units.isPending) && <LoadingState label="Đang tải công ty và đơn vị"/>}{(companies.isError || units.isError) && <Alert severity="error">{errorText(companies.error || units.error)}</Alert>}<Stack direction="row" spacing={2}>{session.data?.user.role === 'director' && <Button variant="contained" onClick={() => open('companies')}>Thêm công ty</Button>}<Button variant="outlined" onClick={() => open('units')}>Thêm đơn vị</Button></Stack>
    <Typography component="h2" variant="h6">Công ty</Typography>{companies.data?.map(c => <Paper variant="outlined" key={c.id} onClick={openRecordDetails} sx={{ ...recordDetailsStyle, p: 2, display: 'flex', justifyContent: 'space-between', gap: 2 }}><Typography>{c.code} · {c.name}{!c.active ? ' · Ngừng hoạt động' : ''}</Typography><Button data-record-detail aria-label={'Sửa công ty ' + c.code} onClick={() => open('companies', c)}>Sửa</Button></Paper>)}
    <Typography component="h2" variant="h6">Đơn vị kinh doanh</Typography>{units.data?.map(u => <Paper variant="outlined" key={u.id} onClick={openRecordDetails} sx={{ ...recordDetailsStyle, p: 2, display: 'flex', justifyContent: 'space-between' }}><Typography>{u.code} · {u.name} · {u.line} / {u.location}</Typography><Button data-record-detail onClick={() => open('units', u)}>Sửa</Button></Paper>)}
    <Dialog open={editing !== null} onClose={() => setEditing(null)} fullWidth maxWidth="sm"><DialogTitle>{kind === 'companies' ? 'Thông tin công ty' : 'Thông tin đơn vị'}</DialogTitle><DialogContent><Stack spacing={2} sx={{ pt: 1 }}>{kind === 'units' && <TextField select id="organization-company" slotProps={{inputLabel:{id:"organization-company-label"},select:{SelectDisplayProps:{"aria-labelledby":"organization-company-label"}}}} label="Công ty" value={companyId} disabled={typeof editing === 'object'} onChange={e => setCompany(e.target.value)}><MenuItem value="">Chọn công ty</MenuItem>{companies.data?.filter(c => c.active).map(c => <MenuItem key={c.id} value={c.id}>{c.name}</MenuItem>)}</TextField>}<TextField required label="Mã" value={code} onChange={e => setCode(e.target.value)}/><TextField required label="Tên" value={name} onChange={e => setName(e.target.value)}/>{kind === 'units' && <><TextField label="Ngành hàng" value={line} onChange={e => setLine(e.target.value)}/><TextField label="Địa điểm" value={location} onChange={e => setLocation(e.target.value)}/></>}<FormControlLabel label="Đang hoạt động" control={<Checkbox checked={active} onChange={e => setActive(e.target.checked)}/>}/>{save.isError && <Alert severity="error">{errorText(save.error)}</Alert>}</Stack></DialogContent><DialogActions><Button onClick={() => setEditing(null)}>Hủy</Button><Button variant="contained" onClick={() => save.mutate()} disabled={!code || !name || save.isPending || (kind === 'units' && !companyId)}>Lưu thay đổi</Button></DialogActions></Dialog>
  </Stack>;
}
export function AuditPage() {
  const audit = useQuery({ queryKey: ['audit'], queryFn: () => coreApi<Audit[]>('/api/core/audit') });
  return <Stack spacing={3}><Typography component="h1" variant="h4">Nhật ký kiểm toán</Typography>{audit.isPending && <LoadingState label="Đang tải nhật ký"/>}<Alert severity="info">Lịch sử chỉ đọc. Tối đa 200 sự kiện mới nhất trong phạm vi được phép.</Alert>{audit.isError && <Alert severity="error">{errorText(audit.error)}</Alert>}<Paper variant="outlined" sx={{ overflowX: 'auto' }}><Table><TableHead><TableRow><TableCell>Thời điểm</TableCell><TableCell>Hành động</TableCell><TableCell>Tài nguyên</TableCell><TableCell>Kết quả</TableCell></TableRow></TableHead><TableBody>{audit.data?.map(a => <TableRow key={a.id}><TableCell>{new Date(a.at).toLocaleString('vi-VN')}</TableCell><TableCell>{a.action}</TableCell><TableCell>{a.resourceType}</TableCell><TableCell>{a.outcome}</TableCell></TableRow>)}</TableBody></Table></Paper></Stack>;
}
