import { Button, Chip, Paper, Stack, Table, TableBody, TableCell, TableHead, TableRow, TextField, Typography } from '@mui/material';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { useProcurement } from './api';
import { PageHeader, Pending } from './shared';
import { useProcurementContext } from './Workspace';
import { normalizeVietnamese } from '../sales/liveFilters';

type Employee = {
  id: string; username: string; displayName: string; coreRole: string; procurementRole: string | null;
  active: boolean; locked: boolean; enrolled: boolean; hasCredential: boolean; mustChangePassword: boolean; projectCount: number;
  canEdit: boolean;
  scopes: { company: string; unit: string | null }[];
};

const roles: Record<string, string> = { director: 'Giám đốc', admin: 'Quản trị', manager: 'Quản lý', sale: 'Kinh doanh', viewer: 'Người dùng ERP' };

function status(employee: Employee) {
  if (!employee.active) return 'Chưa kích hoạt';
  if (employee.locked) return 'Tạm khóa';
  return 'Hoạt động';
}

export default function Employees() {
  const data = useProcurement<Employee[]>('/employees');
  const { workspace } = useProcurementContext();
  const [search, changeSearch] = useState('');
  const records = data.data ?? [];
  const term = normalizeVietnamese(search.trim());
  const filtered = records.filter(row => normalizeVietnamese([row.username, row.displayName, row.procurementRole].join(' ')).includes(term));
  const canManageProjects = workspace.projects.some(project => project.grants.some(grant => grant.key === 'project.access.manage' && grant.reach === 'Project'));
  return <Stack gap={2}>
    <PageHeader title="Tài khoản nhân viên" actions={canManageProjects && <Button component={Link} to="/procurement/projects?view=access" variant="outlined">Phân quyền dự án</Button>}/>
    {(data.isPending || data.isError) ? <Pending loading={data.isPending} error={data.error} retry={() => { void data.refetch(); }}/> : <>
      <Stack direction="row" flexWrap="wrap" gap={1}>
        <Chip variant="outlined" label={records.length + ' tài khoản trong phạm vi'}/>
        <Chip variant="outlined" label={records.filter(row => row.active && row.enrolled && !row.locked).length + ' đang hoạt động'}/>
        <Chip variant="outlined" label={records.filter(row => !row.active).length + ' chưa kích hoạt'}/>
      </Stack>
      <Paper variant="outlined" sx={{ p: 2, overflowX: 'auto' }}>
        <TextField label="Tìm tài khoản" placeholder="Họ tên, tên đăng nhập hoặc vai trò" type="search" value={search}
          onChange={event => changeSearch(event.target.value)} sx={{ mb: 2, width: { xs: '100%', sm: 340 } }}/>
        {filtered.length === 0 ? <Typography color="text.secondary" py={2}>Không có tài khoản phù hợp.</Typography> :
          <Table aria-label="Tài khoản Mua hàng"><TableHead><TableRow>
            {['Tài khoản', 'Vai trò Mua hàng', 'Vai trò ERP', 'Công ty và đơn vị', 'Trạng thái đăng nhập', 'Thao tác'].map(label => <TableCell key={label}>{label}</TableCell>)}
          </TableRow></TableHead><TableBody>{filtered.map(employee => <TableRow key={employee.id}>
            <TableCell>{employee.displayName}<Typography variant="caption" display="block">{employee.username}</Typography></TableCell>
            <TableCell>{employee.procurementRole ?? (employee.enrolled ? 'Theo quyền dự án' : 'Chưa cấp')}</TableCell>
            <TableCell>{roles[employee.coreRole] ?? employee.coreRole}</TableCell>
            <TableCell>{employee.scopes.length === 0 ? 'Chưa cấp' : employee.scopes.map(scope =>
              <Typography key={`${scope.company}/${scope.unit ?? ''}`} variant="body2">{scope.company}{scope.unit && ` · ${scope.unit}`}</Typography>)}
              <Typography variant="caption" color="text.secondary" display="block">{employee.projectCount} dự án</Typography></TableCell>
            <TableCell><Chip size="small" label={status(employee)} variant="outlined" color={employee.active && !employee.locked ? 'success' : 'default'}/>
              {!employee.hasCredential && <Typography variant="caption" display="block">Chưa có mật khẩu ERP tương thích</Typography>}
              {employee.mustChangePassword && <Typography variant="caption" display="block">Cần đổi mật khẩu</Typography>}
              {!employee.enrolled && <Typography variant="caption" display="block">Chưa cấp quyền vào Mua hàng</Typography>}
            </TableCell>
            <TableCell><Button component={Link} to={'/users?' + new URLSearchParams({ username: employee.username })}>
              {employee.canEdit ? 'Quản trị tài khoản' : 'Xem tài khoản'}</Button></TableCell>
          </TableRow>)}</TableBody></Table>}
      </Paper>
    </>}
  </Stack>;
}
