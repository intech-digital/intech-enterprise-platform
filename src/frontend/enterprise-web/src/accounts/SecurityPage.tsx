import { Link as RouterLink } from 'react-router-dom';
import { Button, Link, Stack, Typography } from '@mui/material';
import LoadingState from '../LoadingState';
import { useSession } from '../session';
import { Card, DataTable, EmptyState, ErrorState, PageHeader, StatTile, StatusIndicator, TileGrid } from '../ui';
import { outcomes, when } from './audit-labels';
import { accountUrl, errorText, loginState, stateLabels } from './model';
import { loginTone } from './permissions';
import { useAccountDirectory, useAdministrationSummary, useAuditSearch } from './queries';

export default function SecurityPage() {
  const auditing = useSession().data?.administration?.audit === true;
  const users = useAccountDirectory();
  const summary = useAdministrationSummary(auditing);
  const logins = useAuditSearch(new URLSearchParams({ action: 'login', size: '10' }), auditing);
  const directory = users.data ?? [];
  const issues = directory.filter(user => user.active && loginState(user) !== 'active');
  const count = (state: string) => directory.filter(user => loginState(user) === state).length;
  return <Stack gap={2}>
    <PageHeader title="Bảo mật tài khoản">Theo dõi tài khoản chưa đăng nhập được và các lần đăng nhập gần đây.</PageHeader>
    {users.isPending && <LoadingState label="Đang tải trạng thái tài khoản"/>}
    {users.error && <ErrorState message={errorText(users.error)} retry={() => users.refetch()}/>}
    {users.data && <>
      <TileGrid label="Trạng thái đăng nhập">
        {(['locked', 'unprovisioned', 'reset', 'inactive'] as const).map(state => <StatTile key={state} label={stateLabels[state]} value={count(state)} to={'/admin/users?state=' + state}/>)}
        {summary.data && <StatTile label="Đăng nhập bị từ chối" value={summary.data.loginsDenied} hint="trong 24 giờ" to="/admin/audit-logs?action=login&outcome=denied"/>}
        {summary.data?.activeSessions != null && <StatTile label="Phiên còn hiệu lực" value={summary.data.activeSessions}/>}
      </TileGrid>
      <Card title="Tài khoản cần kiểm tra" flush><DataTable label="Tài khoản cần kiểm tra" rows={issues} rowKey={row => row.id} columns={[
        { id: 'name', label: 'Tài khoản', required: true, sort: row => row.displayName, render: row => <><Link data-record-detail component={RouterLink} to={accountUrl(row.id, 'security')} fontWeight={600}>{row.displayName}</Link><Typography variant="caption" display="block" color="text.secondary">{row.username}</Typography></> },
        { id: 'state', label: 'Trạng thái', sort: row => loginState(row), render: row => <StatusIndicator tone={loginTone[loginState(row)]}>{stateLabels[loginState(row)]}</StatusIndicator> },
        { id: 'action', label: 'Thao tác', align: 'right', render: row => <Button size="small" component={RouterLink} to={accountUrl(row.id, 'security')} aria-label={'Xử lý ' + row.username}>{row.canEdit ? 'Xử lý' : 'Xem'}</Button> },
      ]} empty={<EmptyState title="Không có tài khoản cần kiểm tra"/>}/></Card>
    </>}
    {auditing && <Card title="Đăng nhập gần đây" flush action={<Button size="small" component={RouterLink} to="/admin/audit-logs?action=login">Xem toàn bộ</Button>}>
      {logins.error ? <ErrorState message={errorText(logins.error)} retry={() => logins.refetch()}/> : <DataTable label="Đăng nhập gần đây" loading={logins.isPending} rows={logins.data?.items ?? []} rowKey={row => row.id} columns={[
        { id: 'at', label: 'Thời gian', width: 160, render: row => when(row.at) }, { id: 'actor', label: 'Tài khoản', render: row => row.actor?.name ?? row.target ?? 'Tên đăng nhập không tồn tại hoặc sai mật khẩu' },
        { id: 'outcome', label: 'Kết quả', render: row => <StatusIndicator tone={outcomes[row.outcome]?.tone ?? 'neutral'}>{outcomes[row.outcome]?.label ?? row.outcome}</StatusIndicator> },
      ]} empty={<EmptyState title="Chưa có lượt đăng nhập nào được ghi"/>}/>}
    </Card>}
  </Stack>;
}
