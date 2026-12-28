import { useState } from 'react';
import { Alert, Button, Checkbox, Stack, TextField, Typography } from '@mui/material';
import { Link as RouterLink, useParams, useSearchParams } from 'react-router-dom';
import { permits, query, useProcurement, useWorkspace, type Project } from './api';
import { CommandForm, DetailButton, DetailDrawer, PageHeader, Pending, Pick, Register, Section, choice, procLink } from './shared';

interface Account { id: string; displayName: string; role: string; enrolled: boolean; enrollmentVersion: number | null;
  grants: { id: string; action: string; version: number; reach: string; revocable: boolean }[] }
interface Access { canEnroll: boolean; permissions: { key: string; meaning: string }[]; items: Account[] }
const roles: Record<string, string> = { director: 'Giám đốc', admin: 'Quản trị', manager: 'Quản lý', viewer: 'Chỉ xem', sale: 'Nhân viên kinh doanh' };

export function AdminProcurementProjects() {
  const { id } = useParams();
  const workspace = useWorkspace();
  const project = workspace.data?.projects.find(row => row.id === id && permits(row, 'project.access.manage', true));
  return <Stack gap={2}>
    <PageHeader title={project?.name ?? 'Quyền dự án Mua hàng'} actions={id && <Button component={RouterLink} to="/admin/procurement-projects">Danh sách dự án</Button>}/>
    {!id ? <AccessMatrix administration/> : project ? <Administration key={project.id} project={project}/>
      : workspace.isPending || workspace.error ? <Pending loading={workspace.isPending} error={workspace.error}/>
        : <Alert severity="error">Dự án nằm ngoài phạm vi quản trị.</Alert>}
  </Stack>;
}

export function AccessMatrix({ administration = false }: { administration?: boolean } = {}) {
  const workspace = useWorkspace();
  const projects = workspace.data?.projects ?? [];
  const [params] = useSearchParams();
  const [role, setRole] = useState('');
  const [search, setSearch] = useState('');
  const result = useProcurement<{ id: string; roles: { role: string; members: number; granted: number }[] }[]>('/access/matrix');
  const visible = projects.filter(row => permits(row, 'project.access.manage', true) && (row.name + ' ' + row.code).toLocaleLowerCase('vi').includes(search.toLocaleLowerCase('vi')));
  const columns = Object.entries(roles).filter(([key]) => !role || role === key);
  function link(id: string, key?: string) {
    if (administration) return '/admin/procurement-projects/' + id + (key ? '?' + new URLSearchParams({ role: key }) : '');
    const next = new URLSearchParams(params);
    next.set('project', id);
    next.set('view', 'access');
    if (key) next.set('role', key);
    return '/procurement/projects?' + next;
  }
  return <Section title="Quyền theo dự án và vai trò ERP">
    <Typography variant="body2">Mỗi ô hiển thị số tài khoản có quyền trực tiếp trên tổng số tài khoản hoạt động thuộc phạm vi dự án, trừ tài khoản của bạn.</Typography>
    <Stack direction={{ xs: 'column', sm: 'row' }} gap={2} flexWrap="wrap">
      <TextField size="small" label="Tìm dự án" value={search} onChange={event => setSearch(event.target.value)}/>
      <Pick label="Vai trò ERP" value={role} set={setRole} all="Tất cả" choices={Object.entries(roles).map(([id, label]) => choice(id, label))}/>
    </Stack>
    <Pending loading={result.isPending || workspace.isPending} error={result.error ?? workspace.error}/>
    {result.data && <Register sticky title="Ma trận phân quyền" rows={visible} rowKey={row => row.id}
      headings={['Dự án', 'Công ty', ...columns.map(([, title]) => title)]}
      render={row => [procLink(link(row.id), row.code + ' · ' + row.name, true), row.company, ...columns.map(([key]) => {
        const item = result.data?.find(record => record.id === row.id)?.roles.find(record => record.role === key);
        return item ? procLink(link(row.id, key), item.granted + '/' + item.members) : '—';
      })]}/>}
  </Section>;
}

export default function Administration({ project }: { project: Project }) {
  const [search, setSearch] = useState('');
  const [selected, select] = useState('');
  const [params] = useSearchParams();
  const [role, setRole] = useState(params.get('role') ?? '');
  const [membership, setMembership] = useState('');
  const [permission, setPermission] = useState('');
  const [checked, setChecked] = useState<string[]>([]);
  const root = '/projects/' + project.id + '/access';
  const data = useProcurement<Access>(root + query({ search }));
  const account = data.data?.items.find(row => row.id === selected);
  const rows = (data.data?.items ?? []).filter(row => (!role || row.role === role) && (!membership || row.enrolled === (membership === 'in')));
  const grant = (row: Account) => row.grants.find(item => item.action === permission && item.reach === 'Project');
  const targets = rows.filter(row => checked.includes(row.id));
  const batch = (revoke: boolean) => ({
    path: root + '/grants/batch',
    body: { action: permission, revoke, confirm: true, targets: targets.map(row => ({ userId: row.id, grantId: grant(row)?.id, version: grant(row)?.version })) },
  });
  const clear = () => setChecked([]);
  return <Section title="Phân quyền dự án">
    <Stack direction={{ xs: 'column', md: 'row' }} gap={2} flexWrap="wrap">
      <TextField size="small" label="Tìm tài khoản theo tên" value={search} onChange={event => { setSearch(event.target.value); select(''); clear(); }}/>
      <Pick label="Vai trò ERP" value={role} set={value => { setRole(value); clear(); }} choices={Object.entries(roles).map(([id, name]) => choice(id, name))} all="Tất cả"/>
      <Pick label="Tham gia phân hệ" value={membership} set={value => { setMembership(value); clear(); }}
        choices={[choice('in', 'Đang tham gia'), choice('out', 'Chưa tham gia hoặc đã thu hồi')]} all="Tất cả"/>
    </Stack>
    <Pending loading={data.isPending} error={data.error}/>
    {data.data && <>
      <Pick label="Quyền dự án để cấp hoặc thu hồi" value={permission} set={value => { setPermission(value); clear(); }}
        choices={data.data.permissions.map(row => choice(row.key, row.meaning))}/>
      <Register sticky title="Tài khoản ERP" rows={rows} rowKey={row => row.id}
      headings={['Chọn', 'Tài khoản ERP', 'Vai trò ERP', 'Tham gia phân hệ', 'Số quyền đã cấp', 'Quyền đang xét']} render={row => [
        <Checkbox disabled={!row.enrolled || !permission || checked.length >= 50 && !checked.includes(row.id)}
          checked={checked.includes(row.id)} slotProps={{ input: { 'aria-label': 'Chọn ' + row.displayName } }}
          onChange={event => setChecked(event.target.checked ? [...checked, row.id] : checked.filter(id => id !== row.id))}/>,
        <DetailButton key="account" onClick={() => select(row.id)}>{row.displayName}</DetailButton>,
        roles[row.role] ?? row.role,
        row.enrolled ? 'Đang tham gia' : row.enrollmentVersion === null ? 'Chưa tham gia' : 'Đã thu hồi', row.grants.length,
        permission ? grant(row) ? 'Đã cấp' : 'Chưa cấp' : '—',
      ]}/>
      {targets.length > 0 && <Stack direction="row" gap={1} flexWrap="wrap">
        <CommandForm key={'grant' + permission + checked.join()} label="Cấp quyền đã chọn" disabled={targets.some(row => grant(row))}
          confirm={'Cấp quyền cho ' + targets.length + ' tài khoản tại ' + project.name + '?'} request={() => batch(false)} onDone={clear}/>
        <CommandForm key={'revoke' + permission + checked.join()} label="Thu hồi quyền đã chọn" disabled={targets.some(row => !grant(row)?.revocable)}
          confirm={'Thu hồi quyền của ' + targets.length + ' tài khoản tại ' + project.name + '?'} request={() => batch(true)} onDone={clear}/>
      </Stack>}
    </>}
    <DetailDrawer open={Boolean(account)} close={() => select('')} title={account?.displayName ?? 'Quyền tài khoản'} subtitle={project.name} wide>
      {account && data.data && <AccountAccess key={account.id} account={account} data={data.data} root={root}/>}
    </DetailDrawer>
  </Section>;
}

function AccountAccess({ account, data, root }: { account: Account; data: Access; root: string }) {
  const [permission, setPermission] = useState('');
  const path = root + '/accounts/' + account.id;
  return <Stack gap={2}>
    <Typography>{account.enrolled ? 'Đang tham gia Procurement' : account.enrollmentVersion === null ? 'Chưa tham gia Procurement' : 'Đã thu hồi quyền vào phân hệ'}</Typography>
    {!account.enrolled && data.canEnroll && account.enrollmentVersion === null &&
      <CommandForm label="Cho phép vào phân hệ" confirm="Cho phép tài khoản này tham gia Procurement. Quyền công trình được cấp riêng."
        request={() => ({ path: path + '/enroll' })}/>}
    {account.enrolled && <>
      <CommandForm label="Cấp quyền công trình" disabled={!permission} request={() => ({ path: path + '/grants', body: { action: permission } })}>
        <Pick label="Quyền nghiệp vụ" value={permission} set={setPermission} choices={data.permissions.map(row => choice(row.key, row.meaning))}/>
      </CommandForm>
      <Register title="Quyền đang cấp" rows={account.grants} rowKey={row => row.id} headings={['Quyền', 'Phạm vi', 'Thao tác']}
        render={row => [data.permissions.find(item => item.key === row.action)?.meaning ?? row.action,
          (row.reach === 'Project' ? 'Công trình' : row.reach === 'Owner' ? 'Hồ sơ của tài khoản' : 'Hồ sơ được giao'),
          row.revocable && <CommandForm key={row.id} label="Thu hồi quyền" confirm="Tài khoản sẽ mất quyền đang chọn trên công trình."
            request={() => ({ path: root + '/grants/' + row.id + '/revoke', method: 'PUT', body: { expectedVersion: row.version, confirm: true } })}/>]}/>
      {data.canEnroll && <CommandForm label="Thu hồi quyền vào phân hệ" confirm="Sau khi thu hồi, tài khoản sẽ mất quyền vào Procurement ở mọi công trình."
        request={() => ({ path: path + '/revoke', body: { expectedVersion: account.enrollmentVersion, confirm: true } })}/>}
    </>}
  </Stack>;
}
