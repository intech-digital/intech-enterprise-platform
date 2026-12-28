import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, Button, Checkbox, FormControlLabel, MenuItem, Stack, TextField, Typography } from '@mui/material';
import { coreApi } from '../core-api';
import { permits, useWorkspace } from '../procurement/api';
import { DetailDrawer, FormGrid, Register, Section } from '../procurement/shared';
import { useSession } from '../session';
import { errorText } from './model';

type Permission = { code: string; name: string };
type Definition = { id: string; code: string; name: string; permissions: string[]; active: boolean; version: number };
type Assignment = { id: string; scopeId: string; roleId: string; name: string; project: string | null; active: boolean; permissions: string[] };
const endpoint = '/api/core/scoped-roles/procurement';

function useScopedRoles() {
  const actor = useSession().data?.user.id;
  return useQuery({ queryKey: ['scoped-roles', actor], queryFn: () => coreApi<Definition[]>(endpoint), retry: false });
}

export function ProcurementRoleDefinitions({ permissions }: { permissions: Permission[] }) {
  const cache = useQueryClient();
  const mayEdit = useSession().data?.user.role === 'director';
  const roles = useScopedRoles();
  const [draft, setDraft] = useState<Definition>();
  const save = useMutation({ mutationFn: (role: Definition) => coreApi(role.id ? endpoint + '/' + role.id : endpoint,
    role.id ? 'PUT' : 'POST', { code: role.code, name: role.name, permissions: role.permissions, active: role.active }, role.id ? role.version : undefined),
  onSuccess: async () => { setDraft(undefined); await cache.invalidateQueries({ queryKey: ['scoped-roles'] }); } });
  const open = (role: Definition) => { save.reset(); setDraft(role); };
  return <Section title="Vai trò cấu hình theo dự án">
    {mayEdit && <Button variant="outlined" sx={{ alignSelf: 'start' }} onClick={() => open({ id: '', code: '', name: '', permissions: [], active: true, version: 0 })}>Thêm vai trò</Button>}
    {roles.error && <Alert severity="error">{errorText(roles.error)}</Alert>}
    {roles.data?.length ? <Register title="Vai trò được cấu hình" rows={roles.data} rowKey={row => row.id}
      headings={['Vai trò', 'Số quyền', 'Trạng thái', 'Thao tác']} render={row => [row.name, row.permissions.length,
        row.active ? 'Đang hoạt động' : 'Ngừng hoạt động', <Button key="edit" onClick={() => open(row)}>{mayEdit ? 'Chỉnh sửa' : 'Xem quyền'}</Button>]}/>
      : roles.isSuccess && <Typography color="text.secondary">Chưa tạo vai trò theo dự án.</Typography>}
    <DetailDrawer open={Boolean(draft)} title={draft?.id ? draft.name : 'Thêm vai trò'} close={() => { if (!save.isPending) setDraft(undefined); }}
      footer={<><Button onClick={() => setDraft(undefined)} disabled={save.isPending}>Đóng</Button>
        {mayEdit && draft && <Button variant="contained" loading={save.isPending} disabled={!draft.name.trim() || !draft.code.trim() || draft.permissions.length === 0}
          onClick={() => save.mutate(draft)}>Lưu vai trò</Button>}</>}>
      {draft && <>
        <FormGrid>
          <TextField size="small" label="Mã vai trò" value={draft.code} disabled={!mayEdit || Boolean(draft.id)} onChange={event => setDraft({ ...draft, code: event.target.value })}/>
          <TextField size="small" label="Tên vai trò" value={draft.name} disabled={!mayEdit} onChange={event => setDraft({ ...draft, name: event.target.value })}/>
        </FormGrid>
        <FormControlLabel label="Hoạt động" control={<Checkbox checked={draft.active} disabled={!mayEdit} onChange={event => setDraft({ ...draft, active: event.target.checked })}/>}/>
        <Stack>{permissions.map(permission => <FormControlLabel key={permission.code} label={permission.name} control={<Checkbox
          checked={draft.permissions.includes(permission.code)} disabled={!mayEdit} onChange={event => setDraft({ ...draft, permissions: event.target.checked
            ? [...draft.permissions, permission.code] : draft.permissions.filter(code => code !== permission.code) })}/>}/>)}</Stack>
      </>}
      {save.error && <Alert severity="error">{errorText(save.error)}</Alert>}
    </DetailDrawer>
  </Section>;
}

export function AccountProcurementRoles({ accountId, onChanged }: { accountId: string; onChanged: () => Promise<void> }) {
  const actor = useSession().data?.user.id;
  const cache = useQueryClient();
  const roles = useScopedRoles();
  const workspace = useWorkspace();
  const path = '/api/core/users/' + accountId + '/procurement-roles';
  const assignments = useQuery({ queryKey: ['procurement-roles', actor, accountId], queryFn: () => coreApi<{ version: number; editable: boolean; items: Assignment[] }>(path), retry: false });
  const [roleId, selectRole] = useState('');
  const [scopeId, selectScope] = useState('');
  const change = useMutation({ mutationFn: (id?: string) => id ? coreApi(path + '/' + id, 'DELETE', undefined, assignments.data?.version)
    : coreApi(path, 'POST', { roleId, scopeId }, assignments.data?.version), onSuccess: async () => {
    selectRole(''); selectScope('');
    await Promise.all([assignments.refetch(), onChanged(), cache.invalidateQueries({ queryKey: ['procurement'] })]);
  } });
  const projects = workspace.data?.projects.filter(project => permits(project, 'project.access.manage', true)) ?? [];
  const error = assignments.error ?? roles.error ?? change.error;
  return <Section title="Vai trò đã cấp theo dự án">
    {error && <Alert severity="error">{errorText(error)}</Alert>}
    {assignments.data && <Register title="Vai trò Mua hàng theo dự án" rows={assignments.data.items} rowKey={row => row.id}
      headings={['Vai trò', 'Dự án', 'Quyền của vai trò', 'Trạng thái', 'Thao tác']} render={row => [row.name, row.project ?? '—', row.permissions.join(', '),
        row.active ? 'Đang hoạt động' : 'Ngừng hoạt động', assignments.data?.editable && <Button key="remove" disabled={change.isPending}
          onClick={() => change.mutate(row.id)}>Thu hồi</Button>]}/>}
    {assignments.data?.editable && projects.length > 0 && <>
      <FormGrid>
        <TextField size="small" select label="Vai trò theo dự án" value={roleId} onChange={event => selectRole(event.target.value)}>
          <MenuItem value="">Chọn vai trò</MenuItem>{roles.data?.filter(role => role.active).map(role => <MenuItem value={role.id} key={role.id}>{role.name}</MenuItem>)}
        </TextField>
        <TextField size="small" select label="Phạm vi dự án" value={scopeId} onChange={event => selectScope(event.target.value)}>
          <MenuItem value="">Chọn dự án</MenuItem>{projects.map(project => <MenuItem value={project.id} key={project.id}>{project.code} · {project.name}</MenuItem>)}
        </TextField>
      </FormGrid>
      <Button variant="outlined" sx={{ alignSelf: 'start' }} loading={change.isPending} disabled={!roleId || !scopeId} onClick={() => change.mutate(undefined)}>Cấp vai trò trong dự án</Button>
    </>}
  </Section>;
}
