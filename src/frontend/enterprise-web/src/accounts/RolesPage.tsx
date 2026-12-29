import { useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Link as RouterLink, useSearchParams } from 'react-router-dom';
import { Alert, Box, Button, Checkbox, FormControlLabel, Link, Stack, Switch, TextField, Typography } from '@mui/material';
import { coreApi } from '../core-api';
import { DetailDrawer, FormGrid } from '../procurement/shared';
import { normalizeVietnamese } from '../sales/liveFilters';
import { useSession } from '../session';
import LoadingState from '../LoadingState';
import { Card, ConfirmDialog, DataTable, EmptyState, ErrorState, PageHeader, RouteTabs, StatusIndicator, useToast, type Column } from '../ui';
import { errorText, moduleRoles, roleLabel, userModules } from './model';
import { coreDescriptions, coreRights, groupPermissions, salesDescriptions, salesRights, type NamedPermission } from './permissions';
import { useAccountDirectory, useAdminCatalog, useProjectAccess, useScopedRoles, type ScopedRole } from './queries';

type Role = { code: string; name: string; description?: string; accounts: number; link: string };
const blank: ScopedRole = { id: '', code: '', name: '', permissions: [], active: true, version: 0 };
const Mark = ({ on, note }: { on: boolean; note?: string }) => on
  ? <><Box component="span" role="img" aria-label="Có" sx={{ color: 'primary.main', fontWeight: 700 }}>✓</Box>{note && <Typography variant="caption" color="text.secondary" display="block">{note}</Typography>}</>
  : <Box component="span" role="img" aria-label="Không" sx={{ color: 'text.disabled' }}>–</Box>;

export default function RolesPage() {
  const [params] = useSearchParams();
  const session = useSession().data;
  const catalog = useAdminCatalog();
  const users = useAccountDirectory();
  const module = params.get('module') ?? 'erp';
  const directory = users.data ?? [];
  const tabs = [{ value: 'erp', label: 'ERP', to: '/admin/roles' }, ...(catalog.data?.modules ?? []).map(row => ({ value: row.application.code, label: row.application.name, to: '/admin/roles?module=' + row.application.code }))];
  const registry = catalog.data?.modules.find(row => row.application.code === module);
  const error = catalog.error ?? users.error;
  const roles: Role[] = module === 'erp' ? (catalog.data?.coreRoles ?? []).map(role => ({ code: role.code, name: roleLabel(role.code), description: coreDescriptions[role.code],
    accounts: directory.filter(user => user.role === role.code).length, link: '/admin/users?role=' + role.code }))
    : (registry?.roles ?? []).map(role => ({ code: role.code, name: module === 'sales' ? roleLabel(role.code, true) : role.name, description: module === 'sales' ? salesDescriptions[role.code] ?? coreDescriptions[role.code] : undefined,
      accounts: directory.filter(user => moduleRoles(module, userModules(user)[module]).some(row => row.code === role.code)).length,
      link: '/admin/users?' + new URLSearchParams({ module, moduleRole: role.code }) }));
  const rights = module === 'erp' ? coreRights : salesRights;
  return <Stack gap={2}>
    <PageHeader title="Vai trò & phân quyền">Vai trò quyết định người dùng được làm gì. Phạm vi công ty, đơn vị và dự án được đặt trên từng tài khoản.</PageHeader>
    {error && <ErrorState message={errorText(error)} retry={() => { void catalog.refetch(); void users.refetch(); }}/>}
    {(catalog.isPending || users.isPending) && <LoadingState label="Đang tải vai trò"/>}
    {catalog.data && users.data && <>
      <RouteTabs label="Phân hệ" value={tabs.some(tab => tab.value === module) ? module : 'erp'} items={tabs}/>
      {module === 'procurement' && registry ? <ProjectRoles permissions={registry.permissions} editable={session?.user.role === 'director'}/> : <>
        <Card title="Danh sách vai trò" flush><RoleTable roles={roles}/></Card>
        <Card title="Quyền của từng vai trò" flush><DataTable label="Ma trận quyền" rows={rights} rowKey={row => row.code} columns={[
          { id: 'name', label: 'Quyền', required: true, minWidth: 220, render: row => row.name },
          ...roles.map(role => ({ id: role.code, label: role.name, minWidth: 110, render: (row: typeof rights[number]) => <Mark on={row.roles.includes(role.code)} note={row.note?.[role.code]}/> })),
        ]}/></Card>
      </>}
      {module === 'procurement' && roles.length > 0 && <Card title="Chức danh nghiệp vụ" description="Chức danh ghi nhận trên hồ sơ. Chức danh không tự cấp quyền." flush><RoleTable roles={roles}/></Card>}
    </>}
  </Stack>;
}

function RoleTable({ roles }: { roles: Role[] }) {
  return <DataTable label="Vai trò" rows={roles} rowKey={row => row.code} columns={[
    { id: 'name', label: 'Vai trò', required: true, sort: row => row.name, render: row => <Typography fontWeight={600}>{row.name}</Typography> },
    ...(roles.some(row => row.description) ? [{ id: 'description', label: 'Mô tả', render: (row: Role) => row.description ?? '—' }] : []),
    { id: 'accounts', label: 'Tài khoản', align: 'right', width: 130, sort: row => row.accounts, render: row => row.accounts ? <Link data-record-detail component={RouterLink} to={row.link} aria-label={'Xem ' + row.accounts + ' tài khoản ' + row.name}>{row.accounts}</Link> : 0 },
  ]} empty={<EmptyState title="Chưa có vai trò"/>}/>;
}

function ProjectRoles({ permissions, editable }: { permissions: NamedPermission[]; editable: boolean }) {
  const cache = useQueryClient();
  const toast = useToast();
  const roles = useScopedRoles();
  const access = useProjectAccess();
  const [draft, setDraft] = useState<ScopedRole>();
  const [review, setReview] = useState(false);
  const [leaving, setLeaving] = useState(false);
  const [search, setSearch] = useState('');
  const saved = roles.data?.find(row => row.id === draft?.id);
  const save = useMutation({ mutationFn: (role: ScopedRole) => coreApi('/api/core/scoped-roles/procurement' + (role.id ? '/' + role.id : ''), role.id ? 'PUT' : 'POST',
    { code: role.code.trim(), name: role.name.trim(), permissions: role.permissions, active: role.active }, role.id ? role.version : undefined),
  onSuccess: async (_, role) => { setDraft(undefined); setReview(false); toast(role.id ? 'Đã lưu vai trò.' : 'Đã tạo vai trò.');
    await Promise.all([['scoped-roles'], ['project-access'], ['admin-catalog'], ['procurement'], ['account-directory']].map(queryKey => cache.invalidateQueries({ queryKey }))); },
  onError: () => setReview(false) });
  const holders = (id: string) => (access.data?.projects ?? []).flatMap(project => project.people.filter(person => person.roles.some(role => role.roleId === id)).map(person => ({ project, person })));
  const people = (id: string) => new Set(holders(id).map(row => row.person.id)).size;
  const open = (role: ScopedRole) => { save.reset(); setSearch(''); setDraft(role); };
  const added = draft?.permissions.filter(code => !saved?.permissions.includes(code)) ?? [];
  const removed = saved?.permissions.filter(code => !draft?.permissions.includes(code)) ?? [];
  const dirty = Boolean(draft) && (added.length > 0 || removed.length > 0 || draft?.name !== (saved?.name ?? '') || draft?.active !== (saved?.active ?? true));
  const names = new Map(permissions.map(row => [row.code, row.name]));
  const close = () => { if (save.isPending) return; if (dirty && editable) setLeaving(true); else setDraft(undefined); };
  const term = normalizeVietnamese(search.trim());
  const affected = draft?.id ? holders(draft.id) : [];
  const toggle = (codes: string[], on: boolean) => setDraft(role => role && ({ ...role, permissions: on ? [...new Set([...role.permissions, ...codes])] : role.permissions.filter(code => !codes.includes(code)) }));
  const active = (roles.data ?? []).filter(role => role.active);
  const matrix = groupPermissions(permissions).map(group => ({ ...group, code: group.prefix }));

  return <>
    {(roles.error || access.error) && <ErrorState message={errorText(roles.error ?? access.error)} retry={() => { void roles.refetch(); void access.refetch(); }}/>}
    <Card title="Vai trò theo dự án" description="Cấp cho nhân viên trên từng dự án. Sửa vai trò sẽ áp dụng ngay cho mọi người đang giữ." flush
      action={editable && <Button variant="contained" size="small" onClick={() => open(blank)}>Thêm vai trò</Button>}>
      <DataTable label="Vai trò theo dự án" loading={roles.isPending} rows={roles.data ?? []} rowKey={row => row.id} onOpen={open} columns={[
        { id: 'name', label: 'Vai trò', required: true, sort: row => row.name, render: row => <><Typography fontWeight={600}>{row.name}</Typography><Typography variant="caption" color="text.secondary">{row.code}</Typography></> },
        { id: 'groups', label: 'Nhóm quyền', minWidth: 240, render: row => groupPermissions(permissions.filter(item => row.permissions.includes(item.code))).map(group => group.label).join(', ') },
        { id: 'people', label: 'Người giữ', align: 'right', sort: row => people(row.id), render: row => access.data ? people(row.id) : '—' },
        { id: 'state', label: 'Trạng thái', render: row => <StatusIndicator tone={row.active ? 'success' : 'neutral'}>{row.active ? 'Đang dùng' : 'Ngừng dùng'}</StatusIndicator> },
        { id: 'action', label: 'Thao tác', required: true, align: 'right', render: row => <Stack direction="row" justifyContent="flex-end" gap={.5}>
          {editable && <Button size="small" aria-label={'Nhân bản ' + row.name} onClick={() => open({ ...blank, name: row.name + ' (bản sao)', permissions: row.permissions })}>Nhân bản</Button>}
          <Button size="small" aria-label={(editable ? 'Chỉnh sửa ' : 'Xem quyền ') + row.name} onClick={() => open(row)}>{editable ? 'Chỉnh sửa' : 'Xem quyền'}</Button></Stack> },
      ] satisfies Column<ScopedRole>[]} empty={<EmptyState title="Chưa có vai trò theo dự án" action={editable && <Button onClick={() => open(blank)}>Tạo vai trò đầu tiên</Button>}>Tạo vai trò để cấp một nhóm quyền cho nhiều người thay vì từng quyền lẻ.</EmptyState>}/>
    </Card>
    {active.length > 0 && <Card title="So sánh vai trò" description="Số quyền được cấp trong từng nhóm." flush><DataTable label="So sánh vai trò" rows={matrix} rowKey={row => row.code} columns={[
      { id: 'group', label: 'Nhóm quyền', required: true, minWidth: 160, render: row => row.label },
      ...active.map(role => ({ id: role.id, label: role.name, minWidth: 120, render: (row: typeof matrix[number]) => { const own = row.items.filter(item => role.permissions.includes(item.code));
        return own.length ? <span title={own.map(item => item.name).join('\n')}>{own.length === row.items.length ? 'Tất cả' : own.length + ' trong ' + row.items.length}</span> : <Mark on={false}/>; } })),
    ]}/></Card>}
    <DetailDrawer wide open={Boolean(draft)} title={saved?.name ?? 'Thêm vai trò'} subtitle={saved?.code} close={close}
      footer={<><Button onClick={close} disabled={save.isPending}>Đóng</Button>{editable && draft && <Button variant="contained" loading={save.isPending}
        disabled={!dirty || !draft.name.trim() || !draft.code.trim() || !draft.permissions.length} onClick={() => affected.length ? setReview(true) : save.mutate(draft)}>Lưu vai trò</Button>}</>}>
      {draft && <Stack gap={2}>
        {save.error && <Alert severity="error">{errorText(save.error)}</Alert>}
        <FormGrid>
          <TextField required label="Tên vai trò" value={draft.name} disabled={!editable} onChange={event => setDraft({ ...draft, name: event.target.value })} slotProps={{ htmlInput: { maxLength: 120 } }}/>
          <TextField required label="Mã vai trò" value={draft.code} disabled={!editable || Boolean(draft.id)} onChange={event => setDraft({ ...draft, code: event.target.value })} helperText={draft.id ? undefined : 'Không đổi được sau khi tạo.'}/>
        </FormGrid>
        <FormControlLabel label="Đang dùng" control={<Switch checked={draft.active} disabled={!editable} onChange={event => setDraft({ ...draft, active: event.target.checked })}/>}/>
        <Stack direction="row" justifyContent="space-between" alignItems="center" gap={1} flexWrap="wrap"><Typography fontWeight={650}>Đã chọn {draft.permissions.length} quyền</Typography>
          <TextField type="search" label="Tìm quyền" value={search} onChange={event => setSearch(event.target.value)}/></Stack>
        {groupPermissions(permissions.filter(row => normalizeVietnamese(row.name + ' ' + row.code).includes(term))).map(group => {
          const codes = group.items.map(item => item.code);
          const count = codes.filter(code => draft.permissions.includes(code)).length;
          return <Box component="fieldset" key={group.prefix} sx={{ border: 1, borderColor: 'divider', borderRadius: 2, m: 0, px: 2, py: 1 }}>
            <Box component="legend" sx={{ px: .5 }}><FormControlLabel sx={{ mr: 0 }} label={<Typography fontWeight={650}>{group.label}</Typography>} control={<Checkbox size="small" disabled={!editable} checked={count === codes.length}
              indeterminate={count > 0 && count < codes.length} onChange={event => toggle(codes, event.target.checked)}/>}/></Box>
            <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', sm: '1fr 1fr' }, columnGap: 2 }}>{group.items.map(item => <FormControlLabel key={item.code} label={<Typography variant="body2">{item.name}</Typography>}
              control={<Checkbox size="small" disabled={!editable} checked={draft.permissions.includes(item.code)} onChange={event => toggle([item.code], event.target.checked)}/>}/>)}</Box>
          </Box>;
        })}
        {affected.length > 0 && <Card title={'Người đang giữ vai trò · ' + people(draft.id)} flush><DataTable label="Người đang giữ vai trò" rows={affected} rowKey={row => row.project.id + row.person.id} columns={[
          { id: 'person', label: 'Nhân viên', render: row => row.person.displayName }, { id: 'project', label: 'Dự án', render: row => row.project.code + ' · ' + row.project.name },
        ]}/></Card>}
      </Stack>}
    </DetailDrawer>
    <ConfirmDialog open={review} title="Lưu thay đổi vai trò?" confirmLabel="Lưu vai trò" busy={save.isPending} onClose={() => setReview(false)} onConfirm={() => { if (draft) save.mutate(draft); }}>
      <Typography>Áp dụng ngay cho {people(draft?.id ?? '')} người trên {new Set(affected.map(row => row.project.id)).size} dự án.</Typography>
      {saved?.active && !draft?.active && <Alert severity="warning">Ngừng dùng vai trò sẽ thu hồi toàn bộ quyền của vai trò này.</Alert>}
      {added.length > 0 && <Box><Typography fontWeight={650}>Thêm quyền</Typography>{added.map(code => <Typography key={code} variant="body2">{names.get(code) ?? code}</Typography>)}</Box>}
      {removed.length > 0 && <Box><Typography fontWeight={650}>Bỏ quyền</Typography>{removed.map(code => <Typography key={code} variant="body2">{names.get(code) ?? code}</Typography>)}</Box>}
    </ConfirmDialog>
    <ConfirmDialog open={leaving} title="Bỏ thay đổi chưa lưu?" confirmLabel="Bỏ thay đổi" danger onClose={() => setLeaving(false)} onConfirm={() => { setLeaving(false); setDraft(undefined); }}/>
  </>;
}
