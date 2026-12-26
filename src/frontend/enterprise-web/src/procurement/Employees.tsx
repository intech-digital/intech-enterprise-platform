import { Box, Button, Chip, Paper, Stack, TextField, Typography } from '@mui/material';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { useProcurement } from './api';
import { PageHeader, Pagination, Pending, Register } from './shared';
import { useProcurementContext } from './Workspace';
import { normalizeVietnamese } from '../sales/liveFilters';
import { accountUrl, loginState, roleLabel, stateLabels } from '../accounts/model';

type Employee = {
  id: string; username: string; displayName: string; coreRole: string; procurementRole: string | null;
  active: boolean; locked: boolean; enrolled: boolean; hasCredential: boolean; mustChangePassword: boolean; projectCount: number;
  canEdit: boolean;
  scopes: { company: string; unit: string | null }[];
};

export default function Employees() {
  const data = useProcurement<Employee[]>('/employees');
  const { workspace } = useProcurementContext();
  const [search, changeSearch] = useState('');
  const [offset, setOffset] = useState(0);
  const records = data.data ?? [];
  const term = normalizeVietnamese(search.trim());
  const filtered = records.filter(row => normalizeVietnamese([row.username, row.displayName, row.procurementRole].join(' ')).includes(term));
  const page = Math.min(offset, Math.max(0, Math.floor((filtered.length - 1) / 25) * 25));
  const canManageProjects = workspace.projects.some(project => project.grants.some(grant => grant.key === 'project.access.manage' && grant.reach === 'Project'));
  return <Stack gap={2}>
    <PageHeader title="Tài khoản nhân viên" actions={canManageProjects && <Button component={Link} to="/procurement/projects?view=access" variant="outlined">Phân quyền dự án</Button>}/>
    {(data.isPending || data.isError) ? <Pending loading={data.isPending} error={data.error} retry={() => { void data.refetch(); }}/> : <>
      <Stack direction="row" flexWrap="wrap" gap={1}>
        <Chip variant="outlined" label={records.length + ' tài khoản trong phạm vi'}/>
        <Chip variant="outlined" label={records.filter(row => row.active && row.enrolled && !row.locked).length + ' đang hoạt động'}/>
        <Chip variant="outlined" label={records.filter(row => !row.active).length + ' chưa kích hoạt'}/>
      </Stack>
      <Paper variant="outlined" sx={{ p: { xs: 1.25, md: 2 }, minWidth: 0 }}>
        <TextField label="Tìm tài khoản" placeholder="Họ tên, tên đăng nhập hoặc vai trò" type="search" value={search}
          onChange={event => { changeSearch(event.target.value); setOffset(0); }} size="small" sx={{ mb: 2, width: { xs: '100%', sm: 340 } }}/>
        {filtered.length === 0 ? <Typography color="text.secondary" py={2}>Không có tài khoản phù hợp.</Typography> :
          <Register title="Tài khoản Mua hàng" sticky stickyFirst={false} rows={filtered.slice(page, page + 25)} rowKey={row => row.id}
            headings={['Nhân viên', 'Vai trò Mua hàng', 'Vai trò ERP', 'Tổ chức', 'Đăng nhập', 'Thao tác']}
            render={employee => [<Stack key="person" sx={{ minWidth: 135 }}><Typography fontWeight={650}>{employee.displayName}</Typography>
              <Typography variant="caption" color="text.secondary">{employee.username}</Typography></Stack>,
            employee.procurementRole ?? (employee.enrolled ? <Button key="permissions" size="small" component={Link} to={accountUrl(employee.id, employee.username, 'procurement')}>Xem quyền đã cấp</Button> : 'Chưa cấp quyền'),
            roleLabel(employee.coreRole), <Stack key="org" gap={.35} sx={{ minWidth: 150 }}>
              {employee.scopes.length ? <Typography variant="body2">{employee.scopes[0].company}{employee.scopes[0].unit && ' · ' + employee.scopes[0].unit}</Typography> : 'Chưa cấp phạm vi'}
              {employee.scopes.length > 1 && <Box component="details" sx={{ '& summary': { cursor: 'pointer', color: 'primary.main', fontSize: '0.82rem' } }}>
                <summary>{employee.scopes.length - 1} phạm vi khác</summary>{employee.scopes.slice(1).map(scope => <Typography key={scope.company + '/' + scope.unit} variant="body2">
                  {scope.company}{scope.unit && ' · ' + scope.unit}</Typography>)}</Box>}
              <Typography variant="caption" color="text.secondary">{employee.projectCount} dự án</Typography>
            </Stack>, <Stack key="status" alignItems="flex-start" gap={.35}>
              <Chip size="small" label={stateLabels[loginState(employee)]} variant="outlined" color={loginState(employee) === 'active' ? 'success' : 'default'}/>
              {!employee.enrolled && <Typography variant="caption">Chưa cấp quyền vào Mua hàng</Typography>}
            </Stack>, <Button key="open" size="small" component={Link} to={accountUrl(employee.id, employee.username, 'procurement')}>
              {employee.canEdit ? 'Quản trị tài khoản' : 'Xem tài khoản'}</Button>]}/>}
        <Pagination offset={page} count={filtered.length} change={setOffset}/>
      </Paper>
    </>}
  </Stack>;
}
