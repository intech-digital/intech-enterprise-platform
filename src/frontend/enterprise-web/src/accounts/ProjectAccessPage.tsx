import { useState } from 'react';
import { Link as RouterLink, useParams, useSearchParams } from 'react-router-dom';
import { Alert, Box, Button, Link, Paper, Stack, Typography } from '@mui/material';
import { permits, useWorkspace } from '../procurement/api';
import Administration from '../procurement/Administration';
import { normalizeVietnamese } from '../sales/liveFilters';
import LoadingState from '../LoadingState';
import { useSession } from '../session';
import { DataTable, EmptyState, ErrorState, Facts, FilterBar, PageHeader, RouteTabs, StatusIndicator } from '../ui';
import { accountUrl, errorText, roleLabel } from './model';
import { blockedLabels, groupPermissions } from './permissions';
import { ProjectRoleDialog } from './ProjectRoleDialog';
import { useProjectAccess, type AccessProject, type ProjectPerson } from './queries';

type Person = Pick<ProjectPerson, 'id' | 'username' | 'displayName' | 'coreRole' | 'legacyRole' | 'active'> & { projects: { project: AccessProject; person: ProjectPerson }[] };
const roleNames = (person: ProjectPerson) => [...person.roles.map(role => role.name + (role.allProjects ? ' (mọi dự án)' : '')), ...(person.direct.length ? ['Quyền riêng'] : [])];
const projectState = (project: AccessProject) => project.archived ? { label: 'Đã lưu trữ', tone: 'neutral' as const } : !project.organizationActive ? { label: 'Tổ chức ngừng hoạt động', tone: 'warning' as const } : { label: 'Đang hoạt động', tone: 'success' as const };

export default function ProjectAccessPage() {
  const { id } = useParams();
  const [params, setParams] = useSearchParams();
  const session = useSession().data;
  const access = useProjectAccess();
  const [granting, setGranting] = useState<{ users?: string[]; projects?: string[] }>();
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const project = access.data?.projects.find(row => row.id === id);
  const byPerson = params.get('view') === 'people';
  const values = { company: params.get('company') ?? '', status: params.get('status') ?? '', role: params.get('role') ?? '' };
  const search = params.get('q') ?? '';
  const term = normalizeVietnamese(search.trim());
  const patch = (changes: Record<string, string>) => { setSelected(new Set()); setParams(previous => { for (const [key, value] of Object.entries(changes)) if (value) previous.set(key, value); else previous.delete(key); return previous; }, { replace: true, preventScrollReset: true }); };
  const data = access.data;
  const editable = data?.editable === true;
  const actions = editable && <Button variant="contained" onClick={() => setGranting({ projects: id ? [id] : byPerson ? [] : [...selected], users: byPerson ? [...selected] : [] })}>Cấp vai trò</Button>;
  if (id) return <ProjectDetail id={id} project={project} actions={actions} granting={granting} close={() => setGranting(undefined)}/>;

  const projects = (data?.projects ?? []).filter(row => (!values.company || row.companyId === values.company) && (!values.role || row.people.some(person => person.roles.some(role => role.roleId === values.role)))
    && (!values.status || (values.status === 'empty' ? row.people.length === 0 : values.status === 'blocked' ? row.people.some(person => person.blocked) : values.status === 'archived' ? row.archived : !row.archived))
    && normalizeVietnamese([row.code, row.name, row.company, row.unit, ...row.people.flatMap(person => [person.displayName, person.username])].join(' ')).includes(term));
  const people = new Map<string, Person>();
  for (const row of data?.projects ?? []) for (const person of row.people) {
    const entry = people.get(person.id) ?? { ...person, projects: [] };
    entry.projects.push({ project: row, person });
    people.set(person.id, entry);
  }
  const visiblePeople = [...people.values()].filter(row => row.projects.some(item => (!values.company || item.project.companyId === values.company) && (!values.role || item.person.roles.some(role => role.roleId === values.role)))
    && (values.status !== 'blocked' || row.projects.some(item => item.person.blocked))
    && normalizeVietnamese([row.displayName, row.username, row.legacyRole, ...row.projects.flatMap(item => [item.project.code, item.project.name])].join(' ')).includes(term));
  const roles = [...new Map((data?.projects ?? []).flatMap(row => row.people.flatMap(person => person.roles.map(role => [role.roleId, role.name] as const))))].map(([key, label]) => ({ id: key, label }));
  const viewUrl = (view: string) => { const next = new URLSearchParams(params); if (view) next.set('view', view); else next.delete('view'); next.delete('status'); return '?' + next; };
  const selection = editable ? { selected, onChange: setSelected } : undefined;
  return <Stack gap={2}>
    <PageHeader title="Quyền dự án Mua hàng" actions={actions}>Xem ai được làm gì trên từng dự án. {data && data.directors.length > 0 && 'Luôn có toàn quyền nhờ vai trò Giám đốc: ' + data.directors.join(', ') + '.'}
      {data && data.everywhere?.length > 0 && ' Có vai trò trên mọi dự án: ' + data.everywhere.map(row => row.displayName + ' · ' + row.name + (row.effective ? '' : ' (chưa hiệu lực)')).join('; ') + '.'}</PageHeader>
    {access.error && <ErrorState message={errorText(access.error)} retry={() => access.refetch()}/>}
    {access.isPending && <LoadingState label="Đang tải quyền dự án"/>}
    {data && <>
      <RouteTabs label="Cách xem" value={byPerson ? 'people' : ''} items={[{ value: '', label: 'Theo dự án', to: viewUrl('') }, { value: 'people', label: 'Theo nhân viên', to: viewUrl('people') }]}/>
      <Paper variant="outlined" sx={{ borderRadius: 2 }}>
        <FilterBar search={{ label: byPerson ? 'Tìm nhân viên hoặc dự án' : 'Tìm dự án hoặc nhân viên', value: search, onChange: value => patch({ q: value }) }} values={values} onChange={(key, value) => patch({ [key]: value })}
          onClear={() => patch({ q: '', company: '', status: '', role: '' })} filters={[
            { key: 'company', label: 'Công ty', options: [...new Map(data.projects.map(row => [row.companyId, row.company ?? row.companyId]))].map(([key, label]) => ({ id: key, label })) },
            { key: 'role', label: 'Vai trò', options: roles },
            { key: 'status', label: 'Tình trạng', options: byPerson ? [{ id: 'blocked', label: 'Có quyền chưa hiệu lực' }] : [{ id: 'open', label: 'Đang hoạt động' }, { id: 'archived', label: 'Đã lưu trữ' }, { id: 'empty', label: 'Chưa có người được cấp' }, { id: 'blocked', label: 'Có quyền chưa hiệu lực' }] },
          ]}/>
        {byPerson ? <DataTable label="Quyền theo nhân viên" storageKey="project-people" rows={visiblePeople} rowKey={row => row.id} summary={selected.size ? 'Đã chọn ' + selected.size + ' nhân viên' : visiblePeople.length + ' nhân viên'}
          selection={selection && { ...selection, label: row => row.displayName, can: row => row.active }} columns={[
            { id: 'name', label: 'Nhân viên', required: true, minWidth: 180, sort: row => row.displayName, render: row => <><Typography fontWeight={600}>{row.displayName}</Typography><Typography variant="caption" color="text.secondary">{row.username}{row.legacyRole && ' · ' + row.legacyRole}</Typography></> },
            { id: 'count', label: 'Dự án', align: 'right', sort: row => row.projects.length, render: row => row.projects.length },
            { id: 'projects', label: 'Dự án và vai trò', minWidth: 300, render: row => <Stack gap={.4}>{row.projects.slice(0, 4).map(({ project: item, person }) => <Typography key={item.id} variant="body2"><Link component={RouterLink} to={'/admin/procurement-projects/' + item.id}>{item.code}</Link> · {roleNames(person).join(', ')}{person.blocked && ' (chưa hiệu lực)'}</Typography>)}
              {row.projects.length > 4 && <Typography variant="body2" color="text.secondary">và {row.projects.length - 4} dự án khác</Typography>}</Stack> },
            ...(session?.administration?.users ? [{ id: 'action', label: 'Thao tác', required: true, align: 'right' as const, render: (row: Person) => <Button size="small" data-record-detail component={RouterLink} to={accountUrl(row.id, 'access')} aria-label={'Quyền chi tiết của ' + row.displayName}>Chi tiết</Button> }] : []),
          ]}/>
          : <DataTable label="Quyền theo dự án" storageKey="project-access" rows={projects} rowKey={row => row.id} summary={selected.size ? 'Đã chọn ' + selected.size + ' dự án' : projects.length + ' dự án'}
            selection={selection && { ...selection, label: row => row.code, can: row => !row.archived }} columns={[
              { id: 'project', label: 'Dự án', required: true, minWidth: 220, sort: row => row.code, render: row => <><Link data-record-detail component={RouterLink} to={'/admin/procurement-projects/' + row.id} fontWeight={600}>{row.name}</Link><Typography variant="caption" color="text.secondary" display="block">{row.code}</Typography></> },
              { id: 'company', label: 'Công ty', minWidth: 150, sort: row => row.company, render: row => [row.company, row.unit].filter(Boolean).join(' · ') || '—' },
              { id: 'count', label: 'Số người', align: 'right', sort: row => row.people.length, render: row => row.people.length },
              { id: 'people', label: 'Người và vai trò', minWidth: 260, render: row => row.people.length ? <Stack gap={.4}>{row.people.slice(0, 3).map(person => <Typography key={person.id} variant="body2">{person.displayName} <Typography component="span" variant="body2" color="text.secondary">· {roleNames(person).join(', ')}</Typography></Typography>)}
                {row.people.length > 3 && <Typography variant="body2" color="text.secondary">và {row.people.length - 3} người khác</Typography>}</Stack> : <Typography variant="body2" color="text.secondary">Chưa cấp cho ai</Typography> },
              { id: 'state', label: 'Trạng thái', render: row => <StatusIndicator tone={projectState(row).tone}>{projectState(row).label}</StatusIndicator> },
            ]}/>}
      </Paper>
    </>}
    {granting && <ProjectRoleDialog initialUsers={granting.users} initialProjects={granting.projects} onClose={done => { setGranting(undefined); if (done) setSelected(new Set()); }}/>}
  </Stack>;
}

function ProjectDetail({ id, project, actions, granting, close }: { id: string; project?: AccessProject; actions: React.ReactNode; granting?: { users?: string[]; projects?: string[] }; close: () => void }) {
  const [params] = useSearchParams();
  const session = useSession().data;
  const access = useProjectAccess();
  const workspace = useWorkspace();
  const manageable = workspace.data?.projects.find(row => row.id === id && permits(row, 'project.access.manage', true));
  const names = new Map(access.data?.permissions.map(row => [row.key, row.meaning]));
  const advanced = params.get('view') === 'advanced' || params.has('role');
  return <Stack gap={2}>
    <PageHeader title={project?.name ?? 'Quyền dự án'} status={project && <StatusIndicator tone={projectState(project).tone}>{projectState(project).label}</StatusIndicator>}
      actions={<><Button component={RouterLink} variant="outlined" to="/admin/procurement-projects">Danh sách dự án</Button>{project && !project.archived && actions}</>}>{project && [project.code, project.company, project.unit].filter(Boolean).join(' · ')}</PageHeader>
    {access.error && <ErrorState message={errorText(access.error)} retry={() => access.refetch()}/>}
    {access.isPending && <LoadingState label="Đang tải quyền dự án"/>}
    {access.data && !project && <Alert severity="error">Dự án nằm ngoài phạm vi quản trị.</Alert>}
    {project && <>
      <RouteTabs label="Cách xem quyền" value={advanced ? 'advanced' : ''} items={[{ value: '', label: 'Người và vai trò', to: '?' }, { value: 'advanced', label: 'Từng quyền chi tiết', to: '?view=advanced' }]}/>
      {advanced ? manageable ? <Administration project={manageable}/> : workspace.isPending ? <LoadingState/> : <Alert severity="info">Dự án này không cho chỉnh quyền chi tiết.</Alert>
        : <Paper variant="outlined" sx={{ borderRadius: 2 }}><DataTable label="Người có quyền trên dự án" rows={project.people} rowKey={row => row.id} summary={project.people.length + ' người'} columns={[
          { id: 'name', label: 'Nhân viên', required: true, minWidth: 170, sort: row => row.displayName, render: row => <>{session?.administration?.users ? <Link data-record-detail component={RouterLink} to={accountUrl(row.id, 'access')} fontWeight={600}>{row.displayName}</Link> : <Typography fontWeight={600}>{row.displayName}</Typography>}
            <Typography variant="caption" color="text.secondary" display="block">{row.legacyRole ?? roleLabel(row.coreRole)}</Typography></> },
          { id: 'roles', label: 'Vai trò', minWidth: 140, render: row => roleNames(row).join(', ') },
          { id: 'rights', label: 'Quyền hiệu lực', minWidth: 320, render: row => row.permissions.length ? <Box component="details" sx={{ '& summary': { cursor: 'pointer' } }}><summary>{groupPermissions(row.permissions.map(code => ({ code, name: '' }))).map(group => group.label).join(', ')}</summary>
            <Box mt={1}><Facts columns={260} items={groupPermissions(row.permissions.map(code => ({ code, name: names.get(code) ?? code }))).map(group => [group.label, <Typography key={group.prefix} component="span" variant="body2">{group.items.map(item => item.name).join('; ')}</Typography>])}/></Box></Box> : '—' },
          { id: 'state', label: 'Trạng thái', render: row => row.blocked ? <StatusIndicator tone="warning">{blockedLabels[row.blocked] ?? row.blocked}</StatusIndicator> : <StatusIndicator tone="success">Có hiệu lực</StatusIndicator> },
        ]} empty={<EmptyState title="Chưa có ai được cấp quyền trên dự án này">Giám đốc vẫn có toàn quyền.</EmptyState>}/></Paper>}
    </>}
    {granting && <ProjectRoleDialog initialUsers={granting.users} initialProjects={granting.projects} onClose={close}/>}
  </Stack>;
}
