import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Chip, MenuItem, Paper, Stack, TextField, Typography } from '@mui/material';
import { Link as RouterLink } from 'react-router-dom';
import { coreApi, type ErpApplication } from '../core-api';
import { PageHeader, Register, Section } from '../procurement/shared';
import LoadingState from '../LoadingState';
import { useSession } from '../session';
import { WorkspaceIcon } from '../WorkspaceIcon';
import { visibleAdminPages } from './admin-navigation';
import { ProcurementRoleDefinitions } from './ScopedRoles';
import { accountUrl, errorText, loginState, moduleRoles, userModules, roleLabel, stateLabels, type DirectoryUser } from './model';

type Definition = { code: string; name: string };
type RegisteredModule = { application: ErpApplication; active: boolean; roles: Definition[]; permissions: Definition[]; scopes: string[] };
type Catalog = { coreRoles: Definition[]; modules: RegisteredModule[] };

export function useAdminCatalog(enabled = true) {
  const actor = useSession().data?.user.id;
  return useQuery({ queryKey: ['admin-catalog', actor], queryFn: () => coreApi<Catalog>('/api/core/administration/modules'), enabled });
}

export function useAccountDirectory() {
  const actor = useSession().data?.user.id;
  return useQuery({ queryKey: ['account-directory', actor], queryFn: () => coreApi<DirectoryUser[]>('/api/core/account-directory') });
}

export function AdminHome() {
  const pages = visibleAdminPages(useSession().data?.administration);
  return <Stack gap={2}>
    <PageHeader title="Quản trị ERP"/>
    <Stack direction="row" flexWrap="wrap" gap={1.5}>
      {pages.map(page => <Paper key={page.path} variant="outlined" sx={{ flex: '1 1 230px' }}>
        <Button component={RouterLink} to={page.path} startIcon={<WorkspaceIcon name={page.icon}/>} fullWidth sx={{ justifyContent: 'flex-start', p: 2 }}>{page.label}</Button>
      </Paper>)}
    </Stack>
  </Stack>;
}

export function AdminModules() {
  const catalog = useAdminCatalog();
  return <Stack gap={2}>
    <PageHeader title="Quản lý module"/>
    {catalog.isPending && <LoadingState label="Đang tải module"/>}
    {catalog.error && <Alert severity="error">{errorText(catalog.error)}</Alert>}
    {catalog.data && <Register title="Module ERP" rows={catalog.data.modules} rowKey={row => row.application.code}
      headings={['Phân hệ', 'Trạng thái', 'Phạm vi dữ liệu', 'Tài khoản']}
      render={row => [<Stack key="name"><Typography fontWeight={650}>{row.application.name}</Typography>
        <Typography variant="caption" color="text.secondary">{row.application.code}</Typography></Stack>,
      <Chip key="active" size="small" label={row.active ? 'Đang hoạt động' : 'Đang tắt'} color={row.active ? 'success' : 'default'} variant="outlined"/>,
      row.scopes.join(' · '), <Button key="users" component={RouterLink} to={'/admin/users?' + new URLSearchParams({ module: row.application.code })}>Xem người dùng</Button>]}/>}
  </Stack>;
}

export function AdminRoles() {
  const catalog = useAdminCatalog();
  const users = useAccountDirectory();
  const [module, setModule] = useState('erp');
  const [search, setSearch] = useState('');
  const registry = catalog.data?.modules.find(row => row.application.code === module);
  const directory = users.data ?? [];
  const accountRoles = (user: DirectoryUser) => module === 'erp' ? [{ code: user.role, name: roleLabel(user.role) }] : moduleRoles(module, userModules(user)[module]);
  const definitions = module === 'erp' ? (catalog.data?.coreRoles ?? []) : (registry?.roles ?? []);
  const roleNames = new Map(definitions.map(row => [row.code, row.name]));
  for (const user of directory) for (const role of accountRoles(user))
    if (!roleNames.has(role.code)) roleNames.set(role.code, role.name);
  const term = search.trim().toLocaleLowerCase('vi');
  const roles = [...roleNames].filter(([code, name]) => (code + ' ' + name).toLocaleLowerCase('vi').includes(term));
  const permissions = (registry?.permissions ?? []).filter(row => (row.code + ' ' + row.name).toLocaleLowerCase('vi').includes(term));
  const error = catalog.error ?? users.error;
  return <Stack gap={2}>
    <PageHeader title="Vai trò & phân quyền"/>
    <Stack direction={{ xs: 'column', sm: 'row' }} gap={1.5}>
      <TextField label="Phân hệ" select size="small" value={module} onChange={event => setModule(event.target.value)} sx={{ minWidth: 200 }}>
        <MenuItem value="erp">ERP Core</MenuItem>
        {catalog.data?.modules.map(row => <MenuItem key={row.application.code} value={row.application.code}>{row.application.name}</MenuItem>)}
      </TextField>
      <TextField label="Tìm vai trò hoặc quyền" size="small" value={search} onChange={event => setSearch(event.target.value)}/>
    </Stack>
    {(catalog.isPending || users.isPending) && <LoadingState label="Đang tải vai trò"/>}
    {error && <Alert severity="error">{errorText(error)}</Alert>}
    {catalog.data && users.data && <>
      <Section title="Vai trò trong phạm vi quản lý">
        {roles.length ? <Register title="Vai trò" rows={roles} rowKey={row => row[0]} headings={['Vai trò', 'Tài khoản']}
          render={([code, name]) => {
            const assigned = directory.filter(user => accountRoles(user).some(role => role.code === code));
            const filter: Record<string, string> = module === 'erp' ? { role: code } : { module, moduleRole: code };
            return [name, <Button key="users" component={RouterLink} to={'/admin/users?' + new URLSearchParams(filter)}>Xem {assigned.length} tài khoản</Button>];
          }}/> : <Typography color="text.secondary">Không tìm thấy vai trò phù hợp.</Typography>}
      </Section>
      {registry && registry.permissions.length > 0 && <Section title="Danh mục quyền nghiệp vụ">
        <Typography variant="body2" color="text.secondary">Xem quyền hiệu lực và phạm vi đã cấp tại chi tiết từng tài khoản.</Typography>
        <Register title="Quyền nghiệp vụ" rows={permissions} rowKey={row => row.code} headings={['Mã quyền', 'Chức năng']} render={row => [row.code, row.name]}/>
      </Section>}
      {registry?.active && module === 'procurement' && <ProcurementRoleDefinitions permissions={registry.permissions}/>}
    </>}
  </Stack>;
}

export function AdminSecurity() {
  const users = useAccountDirectory();
  const issues = (users.data ?? []).filter(user => loginState(user) !== 'active');
  return <Stack gap={2}>
    <PageHeader title="Bảo mật tài khoản"/>
    {users.isPending && <LoadingState label="Đang tải trạng thái tài khoản"/>}
    {users.error && <Alert severity="error">{errorText(users.error)}</Alert>}
    {users.data && (issues.length ? <Register title="Tài khoản cần kiểm tra" rows={issues} rowKey={row => row.id}
      headings={['Tài khoản', 'Trạng thái đăng nhập', 'Thao tác']}
      render={row => [row.displayName, stateLabels[loginState(row)],
        <Button key="view" component={RouterLink} to={accountUrl(row.id, 'security')}>Xem bảo mật</Button>]}/>
      : <Alert severity="info">Các tài khoản trong phạm vi đều đang hoạt động.</Alert>)}
    <Button component={RouterLink} to="/admin/users" sx={{ alignSelf: 'start' }}>Xem toàn bộ người dùng</Button>
  </Stack>;
}
