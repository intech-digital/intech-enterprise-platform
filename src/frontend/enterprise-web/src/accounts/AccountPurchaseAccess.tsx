import { useRef, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import { Alert, Autocomplete, Box, Button, Checkbox, Chip, Dialog, DialogActions, DialogContent, DialogTitle, Divider,
  Paper, Stack, TextField, Typography } from '@mui/material';
import { coreApi } from '../core-api';
import LoadingState from '../LoadingState';
import { command, type Request } from '../procurement/api';
import { Pagination, RecordFacts } from '../procurement/shared';
import { normalizeVietnamese } from '../sales/liveFilters';
import { errorText } from './model';

type Permission = { key: string; meaning: string };
type ProjectGrant = Permission & { id: string; version: number; reach: 'Project' | 'Owner' | 'Assigned'; effective: boolean; canRevoke: boolean; source: 'legacy' | 'direct' };
type Project = { id: string; code: string; name: string; company: string; unit: string | null; permissions: string[]; grants: ProjectGrant[]; canEnroll: boolean };
type Access = { enrolled: boolean; revoked: boolean; projects: Project[]; permissions: Permission[] };
type Confirm = { action: 'grant'; permission: Permission; projects: Project[] } | { action: 'revoke'; grant: ProjectGrant; project: Project }
  | { action: 'enroll'; project: Project };
const pageSize = 8;
const reachLabels = { Project: 'Toàn dự án', Owner: 'Hồ sơ của nhân viên', Assigned: 'Hồ sơ được phân công' };
const projectLabel = ({ code, name }: Project) => `${code} · ${name}`;
const scopeGroup = (row: Project) => row.unit ? `${row.company} · ${row.unit}` : row.company;
const projectFilter = (row: Project, term: string) => normalizeVietnamese([row.code, row.name, row.company, row.unit].join(' ')).includes(term);

export function AccountPurchaseAccess({ accountId, role, enabled, busy, onDirty, onBusy }: { accountId: string; role: string | null; enabled: boolean;
  busy: boolean; onDirty: (value: boolean) => void; onBusy: (value: boolean) => void }) {
  const cache = useQueryClient();
  const queryKey = ['account-procurement-access', accountId];
  const query = useQuery({ queryKey, enabled, retry: false, queryFn: ({ signal }) => coreApi<Access>('/api/core/users/' + accountId + '/procurement-access',
    'GET', undefined, undefined, undefined, signal) });
  const [search, setSearch] = useState('');
  const [offset, setOffset] = useState(0);
  const [permission, selectPermission] = useState<Permission | null>(null);
  const [projectIds, selectProjects] = useState<string[]>([]);
  const [confirm, setConfirm] = useState<Confirm>();
  const [results, setResults] = useState<{ ok: number; failed: { project: string; reason: string }[] }>();
  const requests = useRef(new Map<string, string>());
  const term = normalizeVietnamese(search.trim());
  const eligible = (query.data?.projects ?? []).filter(row => permission && row.permissions.includes(permission.key))
    .sort((a, b) => scopeGroup(a).localeCompare(scopeGroup(b), 'vi') || a.code.localeCompare(b.code));
  const projectSelection = eligible.filter(row => projectIds.includes(row.id));
  const permittedKeys = new Set(query.data?.projects.flatMap(row => row.permissions) ?? []);
  const availablePermissions = query.data?.permissions.filter(row => permittedKeys.has(row.key)) ?? [];
  const matching = (query.data?.projects ?? []).filter(row => row.grants.length > 0 && projectFilter(row, term));
  const page = Math.min(offset, Math.max(0, Math.floor((matching.length - 1) / pageSize) * pageSize));
  const setSelection = (ids: string[]) => { selectProjects(ids); onDirty(ids.length > 0); };
  const accessCommand = useMutation({ mutationFn: async (change: Confirm) => {
    onBusy(true);
    const operations = change.action === 'grant' ? change.projects.map(project => ({ project, request: {
      path: `/projects/${project.id}/access/accounts/${accountId}/grants`, body: { action: change.permission.key },
    } satisfies Request })) : [{ project: change.project, request: change.action === 'revoke' ? {
      path: `/projects/${change.project.id}/access/grants/${change.grant.id}/revoke`, method: 'PUT',
      body: { expectedVersion: change.grant.version, confirm: true },
    } satisfies Request : { path: `/projects/${change.project.id}/access/accounts/${accountId}/enroll` } satisfies Request }];
    const succeeded: string[] = [];
    const failed: { project: string; reason: string }[] = [];
    for (const { project, request } of operations) {
      const signature = JSON.stringify(request);
      const key = requests.current.get(signature) ?? crypto.randomUUID();
      requests.current.set(signature, key);
      try {
        await command(request, key);
        requests.current.delete(signature);
        succeeded.push(project.id);
      } catch (error) { failed.push({ project: projectLabel(project), reason: errorText(error) }); }
    }
    if (change.action === 'grant') setSelection(projectIds.filter(projectId => !succeeded.includes(projectId)));
    setResults({ ok: succeeded.length, failed });
    await Promise.all([query.refetch(), cache.invalidateQueries({ queryKey: ['procurement'] }), cache.invalidateQueries({ queryKey: ['account-directory'] })]);
  }, onSettled: () => onBusy(false) });
  if (!enabled && !query.data) return null;
  if (query.isPending) return <LoadingState compact label="Đang tải quyền dự án"/>;
  if (query.error) return <Alert severity="error" action={<Button color="inherit" onClick={() => void query.refetch()}>Tải lại</Button>}>{errorText(query.error)}</Alert>;
  if (!query.data) return null;
  const data = query.data;
  const working = busy || accessCommand.isPending;
  const enrollmentProject = data.projects.find(row => row.canEnroll);

  return <Stack gap={2}>
    <RecordFacts fields={[
      ['Truy cập phân hệ', data.enrolled ? 'Được cấp' : data.revoked ? 'Đã thu hồi' : 'Chưa cấp quyền'],
      ['Vai trò nghiệp vụ', role ?? (data.enrolled ? 'Chưa gán chức danh nghiệp vụ' : 'Không áp dụng')],
      ['Phạm vi dự án đang có quyền', data.projects.filter(row => row.grants.some(grant => grant.effective)).length],
    ]}/>
    {results && <Stack gap={.75}>
      {results.ok > 0 && <Alert severity="success">Đã cập nhật quyền trên {results.ok} dự án.</Alert>}
      {results.failed.length > 0 && <Alert severity="warning"><Typography fontWeight={650}>{results.failed.length} dự án chưa cập nhật</Typography>
        {results.failed.map(row => <Typography key={row.project} variant="body2">{row.project} · {row.reason}</Typography>)}
      </Alert>}
    </Stack>}
    {enrollmentProject && <Button variant="outlined" sx={{ alignSelf: 'start' }} disabled={working}
      onClick={() => setConfirm({ action: 'enroll', project: enrollmentProject })}>Cấp quyền vào Mua hàng</Button>}
    {availablePermissions.length > 0 && <Paper variant="outlined" sx={{ p: 1.5 }}><Stack gap={1.25}>
      <Typography component="h4" variant="subtitle2">Cấp quyền theo dự án</Typography>
      <Autocomplete options={availablePermissions} value={permission} getOptionLabel={row => row.meaning} disabled={working}
        isOptionEqualToValue={(a, b) => a.key === b.key} onChange={(_, value) => { selectPermission(value); setSelection([]); }}
        renderInput={params => <TextField {...params} label="Quyền nghiệp vụ" size="small"/>}/>
      <Autocomplete multiple disableCloseOnSelect limitTags={2} options={eligible} value={projectSelection} disabled={!permission || working}
        isOptionEqualToValue={(a, b) => a.id === b.id} getOptionLabel={projectLabel} groupBy={scopeGroup}
        filterOptions={(rows, state) => rows.filter(row => projectFilter(row, normalizeVietnamese(state.inputValue.trim())))}
        onChange={(_, values) => setSelection(values.map(row => row.id))}
        renderOption={(props, row, state) => { const { key, ...itemProps } = props;
          return <li key={key} {...itemProps}><Checkbox checked={state.selected} tabIndex={-1} disableRipple sx={{ mr: .5, pointerEvents: 'none' }}/>{projectLabel(row)}</li>; }}
        renderInput={params => <TextField {...params} label="Dự án cấp quyền" size="small" placeholder="Tìm theo mã hoặc tên"/>}/>
      <Stack direction="row" alignItems="center" justifyContent="space-between" flexWrap="wrap" gap={1}>
        <Typography color="text.secondary" variant="body2">Đã chọn {projectSelection.length} dự án</Typography>
        <Button variant="outlined" size="small" disabled={working || !projectSelection.length || !permission}
          onClick={() => { if (permission) setConfirm({ action: 'grant', permission, projects: projectSelection }); }}>Xem và xác nhận</Button>
      </Stack>
    </Stack></Paper>}
    <Divider/>
    <Stack direction="row" alignItems="center" justifyContent="space-between" flexWrap="wrap" gap={1}>
      <Typography component="h4" variant="subtitle2">Quyền dự án đã cấp</Typography>
      <TextField type="search" size="small" label="Tìm dự án" placeholder="Mã hoặc tên dự án" value={search}
        onChange={event => { setSearch(event.target.value); setOffset(0); }}/>
    </Stack>
    {matching.length === 0 && <Typography color="text.secondary">{term ? 'Không có dự án phù hợp.' : 'Chưa có quyền dự án trong phạm vi bạn được xem.'}</Typography>}
    {matching.slice(page, page + pageSize).map(project => <Paper key={project.id} variant="outlined" sx={{ p: 1.25 }}>
      <Box component="details" sx={{ '& summary': { cursor: 'pointer' }, '& summary::marker': { color: 'primary.main' } }}>
        <summary><Typography component="span" variant="subtitle2">{projectLabel(project)}</Typography></summary>
        <Typography color="text.secondary" variant="caption">{scopeGroup(project)} · {project.grants.filter(grant => grant.effective).length}/{project.grants.length} quyền hiệu lực</Typography>
        <Stack divider={<Divider/>} mt={.75}>
          {project.grants.map(grant => <Stack key={grant.id} direction="row" justifyContent="space-between" alignItems="center" gap={1} py={.75}>
            <Stack gap={.4}><Typography variant="body2">{grant.meaning}</Typography><Stack direction="row" flexWrap="wrap" gap={.5}>
              <Chip size="small" label={reachLabels[grant.reach]}/>
              <Chip size="small" variant="outlined" label={grant.source === 'legacy' ? 'Đối soát Legacy' : 'Cấp trực tiếp'}/>
              {!grant.effective && <Chip size="small" variant="outlined" label="Chưa hiệu lực"/>}
            </Stack></Stack>
            {grant.canRevoke && <Button color="warning" size="small" disabled={working}
              onClick={() => setConfirm({ action: 'revoke', project, grant })}>Thu hồi</Button>}
          </Stack>)}
        </Stack>
      </Box>
    </Paper>)}
    <Pagination offset={page} count={matching.length} size={pageSize} change={setOffset}/>
    {data.projects.some(project => project.canEnroll || project.permissions.length || project.grants.some(grant => grant.canRevoke)) &&
      <Button component={Link} to="/procurement/projects?view=access" sx={{ alignSelf: 'start' }}>Quản lý phân quyền theo dự án</Button>}
    <Dialog open={Boolean(confirm)} onClose={() => setConfirm(undefined)} aria-labelledby="purchase-permission-confirm" fullWidth maxWidth="sm">
      <DialogTitle id="purchase-permission-confirm">Xác nhận thay đổi quyền Mua hàng</DialogTitle>
      <DialogContent>
        {confirm?.action === 'grant' && <><Typography>Cấp quyền {confirm.permission.meaning} cho {confirm.projects.length} dự án.</Typography>
          <Box component="ul" sx={{ pl: 3 }}>{confirm.projects.map(project => <li key={project.id}>{projectLabel(project)}</li>)}</Box></>}
        {confirm?.action === 'revoke' && <Typography>Thu hồi quyền {confirm.grant.meaning} tại {projectLabel(confirm.project)}.</Typography>}
        {confirm?.action === 'enroll' && <Typography>Cấp quyền vào phân hệ. Quyền trên từng dự án được quản lý riêng.</Typography>}
      </DialogContent>
      <DialogActions><Button onClick={() => setConfirm(undefined)}>Quay lại</Button><Button variant="contained" disabled={working}
        onClick={() => { if (confirm) accessCommand.mutate(confirm); setConfirm(undefined); }}>Xác nhận</Button></DialogActions>
    </Dialog>
  </Stack>;
}
