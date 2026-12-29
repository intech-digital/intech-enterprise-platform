import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, Button, MenuItem, TextField } from '@mui/material';
import { coreApi } from '../core-api';
import { permits, useWorkspace } from '../procurement/api';
import { FormGrid, Register, Section } from '../procurement/shared';
import { useSession } from '../session';
import { allProjectsLabel, allProjectsScope, useProjectAccess, useScopedRoles } from './queries';
import { errorText } from './model';

type Assignment = { id: string; scopeId: string; roleId: string; name: string; project: string | null; allProjects?: boolean; active: boolean; permissions: string[] };

export function AccountProcurementRoles({ accountId, onChanged }: { accountId: string; onChanged: () => Promise<void> }) {
  const actor = useSession().data?.user.id;
  const fullAuthority = useProjectAccess().data?.editable === true;
  const cache = useQueryClient();
  const roles = useScopedRoles();
  const workspace = useWorkspace();
  const names = new Map(useProjectAccess().data?.permissions.map(row => [row.key, row.meaning]));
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
      headings={['Vai trò', 'Dự án', 'Quyền của vai trò', 'Trạng thái', 'Thao tác']} render={row => [row.name, row.allProjects ? allProjectsLabel : row.project ?? '—', row.permissions.map(key => names.get(key) ?? key).join('; '),
        row.active ? 'Đang hoạt động' : 'Ngừng hoạt động', assignments.data?.editable && <Button key="remove" disabled={change.isPending}
          onClick={() => change.mutate(row.id)}>Thu hồi</Button>]}/>}
    {assignments.data?.editable && (fullAuthority || projects.length > 0) && <>
      <FormGrid>
        <TextField size="small" select label="Vai trò theo dự án" value={roleId} onChange={event => selectRole(event.target.value)}>
          <MenuItem value="">Chọn vai trò</MenuItem>{roles.data?.filter(role => role.active).map(role => <MenuItem value={role.id} key={role.id}>{role.name}</MenuItem>)}
        </TextField>
        <TextField size="small" select label="Phạm vi dự án" value={scopeId} onChange={event => selectScope(event.target.value)}>
          <MenuItem value="">Chọn dự án</MenuItem>{fullAuthority && <MenuItem value={allProjectsScope}>{allProjectsLabel}</MenuItem>}{projects.map(project => <MenuItem value={project.id} key={project.id}>{project.code} · {project.name}</MenuItem>)}
        </TextField>
      </FormGrid>
      <Button variant="outlined" sx={{ alignSelf: 'start' }} loading={change.isPending} disabled={!roleId || !scopeId} onClick={() => change.mutate(undefined)}>Cấp vai trò trong dự án</Button>
    </>}
  </Section>;
}
