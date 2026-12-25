import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link as RouterLink, Navigate, useNavigate } from 'react-router-dom';
import { Alert, Box, Button, Checkbox, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel, MenuItem, Paper, Stack, Table, TableBody, TableCell, TableHead, TableRow, Tabs, Tab, TextField, Typography, Chip } from '@mui/material';
import { coreApi, clearCsrf, CoreError, type Session, type User, type Company, type Unit, type Grant, type Audit } from './core-api';
import { openRecordDetails, recordDetailsStyle } from './recordDetails';
import { normalizeVietnamese } from './sales/liveFilters';
import LoadingState from './LoadingState';
import { DetailButton, DetailDrawer, FormGrid, PageHeader, RecordFacts, Register, Section } from './procurement/shared';
import { useProcurementContext } from './procurement/Workspace';

export { CoreGuard, SessionLinks, useSession } from './session';
import { useSession } from './session';
const errorText = (e: Error | null) => e instanceof CoreError ? e.message : 'Không thể xử lý yêu cầu. Vui lòng thử lại.';
const roleLabels: Record<string, string> = { viewer: 'Chỉ xem', sale: 'Nhân viên kinh doanh', manager: 'Quản lý', admin: 'Quản trị', director: 'Giám đốc' };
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

const procurementDialog = { '& .MuiDialog-container': { justifyContent: 'flex-end' },
  '& .MuiDialog-paper': { m: 0, borderRadius: 0, width: { xs: '100%', sm: 620 }, maxWidth: '100%', height: '100%', maxHeight: '100%' } } as const;

export function UsersPage({ procurement = false }: { procurement?: boolean } = {}) {
  const cache = useQueryClient(); const session = useSession();
  const users = useQuery({ queryKey: ['users'], queryFn: () => coreApi<User[]>('/api/core/users') });
  const companies = useQuery({ queryKey: ['companies'], queryFn: () => coreApi<Company[]>('/api/core/companies') });
  const units = useQuery({ queryKey: ['units'], queryFn: () => coreApi<Unit[]>('/api/core/units') });
  const [search, setSearch] = useState('');
  const [roleFilter, setRoleFilter] = useState('');
  const [stateFilter, setStateFilter] = useState('');
  const term = normalizeVietnamese(search);
  const visibleUsers = users.data?.filter(u => normalizeVietnamese(u.username + ' ' + u.displayName).includes(term) &&
    (!roleFilter || u.role === roleFilter) && (!stateFilter || u.active === (stateFilter === 'active')));
  const [editing, setEditing] = useState<User | 'new' | null>(null); const [username, setUsername] = useState(''); const [displayName, setName] = useState(''); const [role, setRole] = useState('viewer'); const [active, setActive] = useState(true); const [grants, setGrants] = useState<Grant[]>([]); const [companyId, setCompany] = useState(''); const [bu, setBu] = useState(''); const [initialPassword, setPassword] = useState(''); const [detailError, setDetailError] = useState('');
  const open = async (u: User | 'new') => {
    setDetailError(''); save.reset(); reset.reset(); setUsername(u === 'new' ? '' : u.username); setName(u === 'new' ? '' : u.displayName); setRole(u === 'new' ? 'viewer' : u.role); setActive(u === 'new' ? true : u.active); setPassword(''); setCompany(''); setBu('');
    try { setGrants(u === 'new' ? [] : (await coreApi<Session>('/api/core/users/' + u.id)).memberships); setEditing(u); } catch (e) { setDetailError(errorText(e as Error)); }
  };
  const save = useMutation({ mutationFn: () => coreApi('/api/core/users' + (editing !== null && editing !== 'new' ? '/' + editing.id : ''), editing === 'new' ? 'POST' : 'PUT', { username, displayName, role, active, memberships: grants, initialPassword: editing === 'new' ? initialPassword : null }, editing !== null && editing !== 'new' ? editing.version : undefined), onSuccess: async () => { setEditing(null); setPassword(''); await cache.invalidateQueries({ queryKey: ['users'] }); } });
  const reset = useMutation({ mutationFn: () => coreApi('/api/core/users/' + (editing !== null && editing !== 'new' ? editing.id : '') + '/reset-password', 'POST', { password: initialPassword }, editing !== null && editing !== 'new' ? editing.version : undefined), onSuccess: async () => { setEditing(null); setPassword(''); await cache.invalidateQueries({ queryKey: ['users'] }); } });
  return <Stack spacing={3}><Box sx={{ display: 'flex', justifyContent: 'space-between', gap: 2 }}><Typography component="h1" variant="h4">{procurement ? "Tài khoản nhân viên" : "Quản lý tài khoản"}</Typography><Button variant="contained" onClick={() => { void open('new'); }}>Tạo tài khoản</Button></Box>{users.isPending && <LoadingState label="Đang tải tài khoản"/>}{(users.isError || detailError) && <Alert severity="error">{detailError || errorText(users.error)}</Alert>}
    {procurement && users.data && <Stack direction="row" flexWrap="wrap" gap={1}>
      <Chip variant="outlined" label={users.data.length + ' tài khoản trong phạm vi'}/>
      <Chip variant="outlined" label={users.data.filter(row => row.active).length + ' đang hoạt động'}/>
      <Chip variant="outlined" label={users.data.filter(row => !row.active).length + ' đã khóa'}/>
      <Chip variant="outlined" label={users.data.filter(row => row.mustChangePassword).length + ' cần đổi mật khẩu'}/>
    </Stack>}
    <Paper variant="outlined" sx={{ p: 2, overflowX: 'auto' }}>
      <Stack direction={{ xs: 'column', sm: 'row' }} flexWrap="wrap" gap={procurement ? 2 : 1} mb={2}>
        <TextField label="Tìm tài khoản" placeholder="Họ tên hoặc tên đăng nhập" type="search" value={search}
          onChange={e => setSearch(e.target.value)} sx={{ width: { sm: 270 } }}/>
        <TextField select label="Lọc vai trò" value={roleFilter} onChange={e => setRoleFilter(e.target.value)} sx={{ minWidth: 160 }}>
          <MenuItem value="">Tất cả vai trò</MenuItem>{Object.entries(roleLabels).map(([id, label]) => <MenuItem key={id} value={id}>{label}</MenuItem>)}
        </TextField>
        <TextField select label="Lọc trạng thái" value={stateFilter} onChange={e => setStateFilter(e.target.value)} sx={{ minWidth: 150 }}>
          <MenuItem value="">Tất cả trạng thái</MenuItem><MenuItem value="active">Hoạt động</MenuItem><MenuItem value="locked">Đã khóa</MenuItem>
        </TextField>
      </Stack>
      {visibleUsers?.length === 0 ? <Typography color="text.secondary" py={2}>Không có tài khoản phù hợp.</Typography> :
        <Table aria-label="Danh sách tài khoản"><TableHead><TableRow>{['Tài khoản', 'Họ tên', 'Vai trò', 'Trạng thái', 'Thao tác'].map(x => <TableCell key={x}>{x}</TableCell>)}</TableRow></TableHead><TableBody>{visibleUsers?.map(u => <TableRow key={u.id} onClick={openRecordDetails} sx={recordDetailsStyle}><TableCell>{u.username}</TableCell><TableCell>{u.displayName}</TableCell><TableCell>{roleLabels[u.role] ?? u.role}</TableCell><TableCell><Chip size="small" label={u.active ? 'Hoạt động' : 'Đã khóa'} color={u.active ? 'success' : 'default'} variant="outlined"/>{u.mustChangePassword && <Typography variant="caption" display="block">Cần đổi mật khẩu</Typography>}</TableCell><TableCell><Button data-record-detail disabled={u.id === session.data?.user.id} onClick={() => { void open(u); }} aria-label={'Sửa ' + u.username}>Sửa</Button></TableCell></TableRow>)}</TableBody></Table>}
    </Paper>
    <Dialog open={editing !== null} onClose={() => setEditing(null)} fullWidth maxWidth="sm" sx={procurement ? procurementDialog : undefined}><DialogTitle>{editing === 'new' ? 'Tạo tài khoản' : 'Chỉnh sửa tài khoản'}</DialogTitle><DialogContent><Stack spacing={2} sx={{ pt: 1 }}>
      <TextField label="Tên đăng nhập" value={username} onChange={e => setUsername(e.target.value)} required/><TextField label="Họ tên hiển thị" value={displayName} onChange={e => setName(e.target.value)} required/>
      <TextField select label="Vai trò" value={role} onChange={e => setRole(e.target.value)}>{['viewer', 'sale', 'manager', 'admin', ...(session.data?.user.role === 'director' ? ['director'] : [])].map(r => <MenuItem key={r} value={r}>{roleLabels[r]}</MenuItem>)}</TextField><FormControlLabel label="Tài khoản hoạt động" control={<Checkbox checked={active} onChange={e => setActive(e.target.checked)}/>}/>
      <Box><Typography variant="subtitle2">Phạm vi truy cập</Typography><Typography color="text.secondary" variant="body2">Chọn công ty và đơn vị mà tài khoản được phép làm việc.</Typography></Box>{grants.map((g, i) => <Stack key={g.companyId + g.businessUnitId} direction="row" alignItems="center"><Typography sx={{ flex: 1 }}>{companies.data?.find(c => c.id === g.companyId)?.name} · {g.businessUnitId ? units.data?.find(u => u.id === g.businessUnitId)?.name : 'Toàn công ty'}</Typography><Button onClick={() => setGrants(grants.filter((_, j) => j !== i))}>Gỡ</Button></Stack>)}
      <TextField select label="Công ty cấp quyền" value={companyId} onChange={e => { setCompany(e.target.value); setBu(''); }}><MenuItem value="">Chọn công ty</MenuItem>{companies.data?.filter(c => c.active).map(c => <MenuItem key={c.id} value={c.id}>{c.name}</MenuItem>)}</TextField>
      <TextField select label="Phạm vi đơn vị" value={bu} onChange={e => setBu(e.target.value)}><MenuItem value="">Toàn công ty</MenuItem>{units.data?.filter(u => u.companyId === companyId && u.active).map(u => <MenuItem key={u.id} value={u.id}>{u.name}</MenuItem>)}</TextField><Button disabled={!companyId} onClick={() => { const g = { companyId, businessUnitId: bu || null }; if (!grants.some(x => x.companyId === g.companyId && x.businessUnitId === g.businessUnitId)) setGrants([...grants, g]); }}>Thêm phạm vi</Button>
      <TextField label={editing === 'new' ? 'Mật khẩu ban đầu' : 'Mật khẩu đặt lại'} helperText="Ít nhất 12 ký tự. Người nhận sẽ đổi mật khẩu ở lần đăng nhập tiếp theo." type="password" autoComplete="new-password" value={initialPassword} onChange={e => setPassword(e.target.value)}/>{(save.isError || reset.isError) && <Alert severity="error">{errorText(save.error || reset.error)}</Alert>}
    </Stack></DialogContent><DialogActions><Button onClick={() => { setEditing(null); setPassword(''); }}>Hủy</Button>{editing !== 'new' && <Button disabled={initialPassword.length < 12 || reset.isPending} onClick={() => reset.mutate()}>Đặt lại mật khẩu</Button>}<Button variant="contained" disabled={save.isPending || !username || !displayName || (editing === 'new' && initialPassword.length < 12)} onClick={() => save.mutate()}>Lưu tài khoản</Button></DialogActions></Dialog>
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
