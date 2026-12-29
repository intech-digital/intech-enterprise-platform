import { useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Alert, Autocomplete, Button, Checkbox, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel, MenuItem, Radio, RadioGroup, Stack, TextField, Typography } from '@mui/material';
import { coreApi } from '../core-api';
import { normalizeVietnamese } from '../sales/liveFilters';
import { DataTable, ErrorState, StatusIndicator, useToast } from '../ui';
import { errorText } from './model';
import { blockedLabels } from './permissions';
import { allProjectsLabel, useAccountDirectory, useProjectAccess, useScopedRoles } from './queries';

type Item = { projectId: string; project: string; userId: string; user: string; state: 'new' | 'existing' | 'blocked'; reason: string | null; addedPermissions: string[] };
type Preview = { token: string; added: number; existing: number; blocked: number; items: Item[] };
const states = { new: { label: 'Sẽ cấp', tone: 'success' }, existing: { label: 'Đã có', tone: 'neutral' }, blocked: { label: 'Không cấp được', tone: 'warning' } } as const;
type Choice = { id: string; label: string; hint: string };

/** Grants one configured role to many people on many projects. The server previews the exact result before anything is written. */
export function ProjectRoleDialog({ initialUsers = [], initialProjects = [], onClose }: { initialUsers?: string[]; initialProjects?: string[]; onClose: (done: boolean) => void }) {
  const cache = useQueryClient();
  const toast = useToast();
  const roles = useScopedRoles();
  const access = useProjectAccess();
  const directory = useAccountDirectory();
  const [roleId, setRole] = useState('');
  const [userIds, setUsers] = useState(initialUsers);
  const [projectIds, setProjects] = useState(initialProjects);
  const [preview, setPreview] = useState<Preview>();
  const [everywhere, setEverywhere] = useState(false);
  const body = { roleId, projectIds: everywhere ? [] : projectIds, userIds, allProjects: everywhere };
  const check = useMutation({ mutationFn: () => coreApi<Preview>('/api/core/project-access/preview', 'POST', body), onSuccess: setPreview });
  const assign = useMutation({ mutationFn: () => coreApi<{ added: number; skipped: number }>('/api/core/project-access/assign', 'POST', { ...body, previewToken: preview?.token }), onSuccess: async result => {
    await Promise.all([['project-access'], ['account-directory'], ['procurement'], ['procurement-roles'], ['account-procurement-access']].map(queryKey => cache.invalidateQueries({ queryKey })));
    toast('Đã cấp vai trò ở ' + result.added + ' vị trí.');
    onClose(true);
  } });
  const busy = check.isPending || assign.isPending;
  const role = roles.data?.find(row => row.id === roleId);
  const names = new Map(access.data?.permissions.map(row => [row.key, row.meaning]));
  const users: Choice[] = (directory.data ?? []).filter(user => user.active).map(user => ({ id: user.id, label: user.displayName, hint: user.username }));
  const projects: Choice[] = (access.data?.projects ?? []).filter(project => !project.archived).map(project => ({ id: project.id, label: project.code + ' · ' + project.name, hint: project.company ?? '' }));
  const reset = () => { setPreview(undefined); check.reset(); assign.reset(); };
  const picker = (label: string, choices: Choice[], value: string[], change: (ids: string[]) => void) => <Autocomplete multiple disableCloseOnSelect limitTags={4} options={choices} disabled={busy}
    value={choices.filter(choice => value.includes(choice.id))} onChange={(_, rows) => { change(rows.map(row => row.id)); reset(); }} isOptionEqualToValue={(a, b) => a.id === b.id}
    filterOptions={(rows, state) => rows.filter(row => normalizeVietnamese(row.label + ' ' + row.hint).includes(normalizeVietnamese(state.inputValue.trim())))}
    renderOption={(props, row, state) => { const { key, ...item } = props; return <li key={key} {...item}><Checkbox size="small" checked={state.selected} tabIndex={-1} disableRipple sx={{ pointerEvents: 'none' }}/>
      <span>{row.label}<Typography component="span" variant="caption" color="text.secondary" display="block">{row.hint}</Typography></span></li>; }}
    renderInput={input => <TextField {...input} label={label + ' (' + value.length + ')'} error={value.length > 50} helperText={value.length > 50 ? 'Chọn tối đa 50 mục mỗi lần.' : undefined}/>}/>;
  const error = roles.error ?? access.error ?? directory.error;

  return <Dialog open onClose={() => { if (!busy) onClose(false); }} fullWidth maxWidth="md" aria-labelledby="project-role-title">
    <DialogTitle id="project-role-title">Cấp vai trò theo dự án</DialogTitle>
    <DialogContent><Stack gap={2} sx={{ pt: 1 }}>
      {error && <ErrorState message={errorText(error)} retry={() => { void roles.refetch(); void access.refetch(); void directory.refetch(); }}/>}
      {roles.data && !roles.data.some(row => row.active) && <Alert severity="info">Chưa có vai trò dự án đang hoạt động. Tạo vai trò ở trang Vai trò & phân quyền trước.</Alert>}
      <TextField select label="Vai trò" value={roleId} disabled={busy} onChange={event => { setRole(event.target.value); reset(); }} helperText={role && role.permissions.map(code => names.get(code) ?? code).join('; ')}>
        {(roles.data ?? []).filter(row => row.active).map(row => <MenuItem key={row.id} value={row.id}>{row.name}</MenuItem>)}
      </TextField>
      {picker('Người được cấp', users, userIds, setUsers)}
      <RadioGroup row aria-label="Phạm vi dự án" value={everywhere ? 'all' : 'some'} onChange={event => { setEverywhere(event.target.value === 'all'); reset(); }}>
        <FormControlLabel value="some" control={<Radio size="small" disabled={busy}/>} label="Dự án được chọn"/>
        <FormControlLabel value="all" control={<Radio size="small" disabled={busy}/>} label={allProjectsLabel}/>
      </RadioGroup>
      {everywhere ? <Alert severity="info">Áp dụng cho mọi dự án đang hoạt động, kể cả dự án tạo sau này. Dùng cho Ban Giám đốc. Quyền ký và quyền ghi chỉ có khi vai trò có các quyền đó.</Alert>
        : picker('Dự án', projects, projectIds, setProjects)}
      {(check.error || assign.error) && <Alert severity="error">{errorText(check.error ?? assign.error)}{assign.error && ' Kiểm tra lại trước khi cấp.'}</Alert>}
      {preview && <DataTable label="Kết quả dự kiến" rows={preview.items} rowKey={row => row.projectId + row.userId}
        summary={'Sẽ cấp ' + preview.added + ', đã có ' + preview.existing + ', không cấp được ' + preview.blocked} columns={[
          { id: 'user', label: 'Người dùng', render: row => row.user }, { id: 'project', label: 'Dự án', render: row => row.project },
          { id: 'state', label: 'Kết quả', render: row => <><StatusIndicator tone={states[row.state].tone}>{states[row.state].label}</StatusIndicator>
            {row.reason && <Typography variant="caption" color="text.secondary" display="block">{blockedLabels[row.reason] ?? row.reason}</Typography>}</> },
          { id: 'added', label: 'Quyền mới thêm', render: row => row.state === 'new' ? row.addedPermissions.length ? row.addedPermissions.map(key => names.get(key) ?? key).join('; ') : 'Không thêm quyền mới' : '—' },
        ]}/>}
    </Stack></DialogContent>
    <DialogActions>
      <Button disabled={busy} onClick={() => onClose(false)}>Đóng</Button>
      {preview ? <Button variant="contained" loading={assign.isPending} disabled={!preview.added || Boolean(assign.error)} onClick={() => assign.mutate()}>Cấp {preview.added} vị trí</Button>
        : <Button variant="contained" loading={check.isPending} disabled={!roleId || !userIds.length || !everywhere && !projectIds.length || userIds.length > 50 || projectIds.length > 50} onClick={() => check.mutate()}>Xem trước</Button>}
    </DialogActions>
  </Dialog>;
}
