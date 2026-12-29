import { useQuery } from '@tanstack/react-query';
import { Box, Button, Divider, Link, Stack, Typography } from '@mui/material';
import { Link as RouterLink } from 'react-router-dom';
import { coreApi } from '../core-api';
import { useSession } from '../session';
import LoadingState from '../LoadingState';
import { Card, EmptyState, ErrorState, LinkRow, PageHeader, StatTile, StatusIndicator, TileGrid, type Tone } from '../ui';
import { WorkspaceIcon } from '../WorkspaceIcon';
import { actionLabel, auditModules, outcomes, when } from './audit-labels';
import { bytes, backupProblem, type BackupOverview } from './backup-model';
import { errorText, loginState, matchesModule, userModules } from './model';
import { useAccountDirectory, useAdministrationSummary, useAdminCatalog, useAuditSearch } from './queries';

type Issue = { tone: Tone; text: string; detail: string; to: string };

export function AdminHome() {
  const session = useSession().data;
  const access = session?.administration;
  const users = useAccountDirectory(access?.users === true);
  const catalog = useAdminCatalog(access?.modules === true);
  const summary = useAdministrationSummary(access?.audit === true);
  const recent = useAuditSearch(new URLSearchParams({ size: '8' }), access?.audit === true);
  const backups = useQuery({ queryKey: ['backups', 'overview'], queryFn: () => coreApi<BackupOverview>('/api/core/backups'), enabled: access?.backups === true, retry: false });
  const directory = users.data ?? [];
  const count = (state: string) => directory.filter(user => loginState(user) === state).length;
  const noModule = directory.filter(user => user.active && Object.keys(userModules(user)).length === 0).length;
  const noScope = directory.filter(user => user.active && user.role !== 'director' && user.memberships.length === 0).length;
  const problem = backups.data && backupProblem(backups.data);
  const failedRun = backups.data?.lastRun?.status === 'failed';
  const issues: Issue[] = [
    ...(problem ? [{ tone: 'danger' as const, text: 'Sao lưu chưa sẵn sàng', detail: problem, to: '/admin/backups' }] : []),
    ...(!problem && failedRun ? [{ tone: 'danger' as const, text: 'Lần sao lưu gần nhất bị lỗi', detail: 'Xem nguyên nhân trong lịch sử sao lưu.', to: '/admin/backups?tab=jobs' }] : []),
    ...(backups.data && !problem && !backups.data.lastRecoverable ? [{ tone: 'warning' as const, text: 'Chưa có bản sao lưu nào được khôi phục thử', detail: 'Bản sao lưu chỉ chắc chắn dùng được sau khi khôi phục thử thành công.', to: '/admin/backups' }] : []),
    ...(backups.data && !problem && !backups.data.policy.enabled ? [{ tone: 'warning' as const, text: 'Lịch sao lưu tự động đang tắt', detail: 'Bật lịch để hệ thống tự sao lưu hằng ngày.', to: '/admin/backups?tab=policy' }] : []),
    ...(count('locked') ? [{ tone: 'warning' as const, text: count('locked') + ' tài khoản đang bị khóa đăng nhập', detail: 'Kiểm tra và mở khóa khi cần.', to: '/admin/users?state=locked' }] : []),
    ...(count('unprovisioned') ? [{ tone: 'warning' as const, text: count('unprovisioned') + ' tài khoản hoạt động chưa có mật khẩu ERP', detail: 'Người dùng chưa đăng nhập được.', to: '/admin/users?state=unprovisioned' }] : []),
    ...(noModule ? [{ tone: 'info' as const, text: noModule + ' tài khoản hoạt động chưa được cấp phân hệ', detail: 'Người dùng đăng nhập nhưng chưa có chức năng nghiệp vụ.', to: '/admin/users?module=none' }] : []),
    ...(noScope ? [{ tone: 'info' as const, text: noScope + ' tài khoản chưa có phạm vi tổ chức', detail: 'Cần gán công ty hoặc đơn vị.', to: '/admin/users' }] : []),
    ...(summary.data?.loginsDenied ? [{ tone: 'info' as const, text: summary.data.loginsDenied + ' lượt đăng nhập bị từ chối trong 24 giờ', detail: 'Có thể do nhập sai mật khẩu hoặc tài khoản bị khóa.', to: '/admin/audit-logs?action=login&outcome=denied' }] : []),
  ];
  const errors = [users, catalog, summary, recent].filter(query => query.error);
  const ready = users.isSuccess || !access?.users;
  const last = backups.data?.lastSuccess;

  return <Stack gap={2}>
    <PageHeader title="Quản trị ERP">Tình trạng tài khoản, phân hệ và dữ liệu trong phạm vi bạn quản lý.</PageHeader>
    {errors.length > 0 && <ErrorState message={errorText(errors[0].error)} retry={() => { for (const query of errors) void query.refetch(); }}/>}
    {!ready && !errors.length && <LoadingState label="Đang tải tổng quan"/>}
    {users.data && <TileGrid label="Số liệu tài khoản">
      <StatTile label="Tài khoản" value={directory.length} hint={count('active') + ' đăng nhập được'} to="/admin/users"/>
      {catalog.data?.modules.filter(module => module.active).map(module => <StatTile key={module.application.code} label={module.application.name}
        value={directory.filter(user => matchesModule(user, module.application.code)).length} hint="tài khoản có quyền vào" to={'/admin/users?module=' + module.application.code}/>)}
      {summary.data && <StatTile label="Công ty & đơn vị" value={summary.data.companies + ' / ' + summary.data.units} hint="đang hoạt động" to="/admin/organizations"/>}
      {summary.data?.activeSessions != null && <StatTile label="Phiên đăng nhập" value={summary.data.activeSessions} hint="còn hiệu lực" to="/admin/security"/>}
      {summary.data && <StatTile label="Tệp lưu trữ" value={summary.data.files.reduce((sum, row) => sum + row.count, 0)} hint={bytes(summary.data.files.reduce((sum, row) => sum + row.bytes, 0))}/>}
    </TileGrid>}
    <Box sx={{ display: 'grid', gap: 2, alignItems: 'start', gridTemplateColumns: { xs: 'minmax(0,1fr)', lg: 'minmax(0,1.25fr) minmax(0,1fr)' } }}>
      <Card title="Việc cần xử lý" flush>
        {ready && !issues.length ? <EmptyState title="Không có việc tồn đọng">Tài khoản và sao lưu trong phạm vi của bạn đang bình thường.</EmptyState>
          : <Stack divider={<Divider/>}>{issues.map(issue => <LinkRow key={issue.text} to={issue.to}>
            <Box component="span" sx={{ flex: 1, minWidth: 0 }}><Typography component="span" display="block" fontWeight={600}>{issue.text}</Typography><Typography component="span" display="block" variant="body2" color="text.secondary">{issue.detail}</Typography></Box>
            <StatusIndicator tone={issue.tone}>{issue.tone === 'danger' ? 'Khẩn' : issue.tone === 'warning' ? 'Cần xem' : 'Theo dõi'}</StatusIndicator>
            <WorkspaceIcon name="chevron" size={16}/>
          </LinkRow>)}</Stack>}
      </Card>
      <Stack gap={2}>
        {access?.backups && <Card title="Sao lưu" action={<Button size="small" component={RouterLink} to="/admin/backups">Quản lý sao lưu</Button>}>
          {backups.isPending ? <LoadingState compact/> : backups.error ? <ErrorState message={errorText(backups.error)} retry={() => backups.refetch()}/> : <Stack gap={1}>
            <Row label="Bản sao lưu gần nhất">{when(last?.createdAt)}</Row>
            <Row label="Bản đã khôi phục thử gần nhất">{when(backups.data.lastRecoverable?.createdAt)}</Row>
            <Row label="Lần chạy tiếp theo">{backups.data.nextRun ? when(backups.data.nextRun) : 'Chưa bật lịch'}</Row>
            <Row label="Đang lưu">{backups.data.count} bản, {bytes(backups.data.totalBytes)}</Row>
          </Stack>}
        </Card>}
        {access?.audit && <Card title="Hoạt động gần đây" flush action={<Button size="small" component={RouterLink} to="/admin/audit-logs">Xem nhật ký</Button>}>
          {recent.isPending && <LoadingState compact/>}
          {recent.data?.items.length === 0 && <EmptyState title="Chưa có hoạt động"/>}
          <Stack component="ol" divider={<Divider component="li" aria-hidden/>} sx={{ m: 0, p: 0, listStyle: 'none' }}>{recent.data?.items.map(item => <Stack component="li" key={item.id} direction="row" justifyContent="space-between" gap={1.5} sx={{ px: 2, py: 1 }}>
            <Box sx={{ minWidth: 0 }}><Typography variant="body2" fontWeight={600}>{actionLabel(item.action)}{item.outcome !== 'success' && ' · ' + (outcomes[item.outcome]?.label ?? item.outcome)}</Typography>
              <Typography variant="caption" color="text.secondary">{item.actor?.name ?? 'Hệ thống'} · {auditModules[item.module] ?? item.module}</Typography></Box>
            <Typography variant="caption" color="text.secondary" noWrap>{when(item.at)}</Typography>
          </Stack>)}</Stack>
        </Card>}
      </Stack>
    </Box>
    {!access?.users && access?.procurementProjects && <Typography>Bạn được quản lý quyền dự án. <Link component={RouterLink} to="/admin/procurement-projects">Mở quyền dự án Mua hàng</Link></Typography>}
  </Stack>;
}

function Row({ label, children }: { label: string; children: React.ReactNode }) {
  return <Stack direction="row" justifyContent="space-between" gap={2}><Typography variant="body2" color="text.secondary">{label}</Typography><Typography variant="body2" fontWeight={600} textAlign="right">{children}</Typography></Stack>;
}
