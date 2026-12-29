import { useQuery } from '@tanstack/react-query';
import { Box, Divider, Link, Stack, Typography } from '@mui/material';
import { Link as RouterLink } from 'react-router-dom';
import { coreApi } from '../core-api';
import { useSession } from '../session';
import LoadingState from '../LoadingState';
import { ChartCard, DashboardFilterBar, DashboardHeader, DashboardLayout, DonutChart, EmptyState, ErrorState, HorizontalBarChart, KpiCard, KpiGrid, ReportCenter, tones, useKept, vietnamToday, WorkQueue, type Report, type Tone } from '../ui';
import { Pick } from '../procurement/shared';
import { actionLabel, auditModules, outcomes, when } from './audit-labels';
import { bytes, backupProblem, type BackupOverview } from './backup-model';
import { errorText, inOrganization, loginState, matchesModule, stateLabels, userModules } from './model';
import { useAccountDirectory, useAdministrationSummary, useAdminCatalog, useAuditSearch } from './queries';

type Issue = { tone: Tone; text: string; detail: string; to: string };
// Orange and red never touch in the ring.
const states: [string, Tone][] = [['active', 'success'], ['unprovisioned', 'warning'], ['reset', 'info'], ['locked', 'danger'], ['inactive', 'neutral']];

export function AdminHome() {
  const session = useSession().data;
  const access = session?.administration;
  const users = useAccountDirectory(access?.users === true);
  const catalog = useAdminCatalog(access?.modules === true);
  const summary = useAdministrationSummary(access?.audit === true);
  const [scope, setScope] = useKept('admin.dashboard.scope', { company: '', unit: '' });
  const backups = useQuery({ queryKey: ['backups', 'overview'], queryFn: () => coreApi<BackupOverview>('/api/core/backups'), enabled: access?.backups === true, retry: false });
  const everyone = users.data ?? [];
  const directory = everyone.filter(user => inOrganization(user, scope.company, scope.unit));
  const distinct = (rows: [string, string][]) => [...new Map(rows)].map(([id, name]) => ({ id, name })).sort((a, b) => a.name.localeCompare(b.name, 'vi'));
  const grants = everyone.flatMap(user => user.memberships);
  const companies = distinct(grants.map(row => [row.companyId, row.company ?? 'Công ty']));
  const units = distinct(grants.flatMap(row => row.businessUnitId && (!scope.company || row.companyId === scope.company) ? [[row.businessUnitId, row.unit ?? 'Đơn vị'] as [string, string]] : []));
  const accounts = (extra: Record<string, string> = {}) => '/admin/users?' + new URLSearchParams(Object.entries({ ...scope, ...extra }).filter(([, value]) => value));
  const count = (state: string) => directory.filter(user => loginState(user) === state).length;
  const noModule = directory.filter(user => user.active && Object.keys(userModules(user)).length === 0).length;
  const noScope = directory.filter(user => user.active && user.role !== 'director' && user.memberships.length === 0).length;
  const problem = backups.data && backupProblem(backups.data);
  const failedRun = backups.data?.lastRun?.status === 'failed';
  // The audit log filters by day, so the last 24 hours start at yesterday's date.
  const yesterday = new Date(Date.parse(vietnamToday()) - 86_400_000).toISOString().slice(0, 10);
  const issues: Issue[] = [
    ...(problem ? [{ tone: 'danger' as const, text: 'Sao lưu chưa sẵn sàng', detail: problem, to: '/admin/backups' }] : []),
    ...(!problem && failedRun ? [{ tone: 'danger' as const, text: 'Lần sao lưu gần nhất bị lỗi', detail: 'Xem nguyên nhân trong lịch sử sao lưu.', to: '/admin/backups?tab=jobs' }] : []),
    ...(backups.data && !problem && !backups.data.lastRecoverable ? [{ tone: 'warning' as const, text: 'Chưa có bản sao lưu nào được khôi phục thử', detail: 'Bản sao lưu chỉ chắc chắn dùng được sau khi khôi phục thử thành công.', to: '/admin/backups' }] : []),
    ...(backups.data && !problem && !backups.data.policy.enabled ? [{ tone: 'warning' as const, text: 'Lịch sao lưu tự động đang tắt', detail: 'Bật lịch để hệ thống tự sao lưu hằng ngày.', to: '/admin/backups?tab=policy' }] : []),
    ...(count('locked') ? [{ tone: 'warning' as const, text: count('locked') + ' tài khoản đang bị khóa đăng nhập', detail: 'Kiểm tra và mở khóa khi cần.', to: accounts({ state: 'locked' }) }] : []),
    ...(count('unprovisioned') ? [{ tone: 'warning' as const, text: count('unprovisioned') + ' tài khoản hoạt động chưa có mật khẩu ERP', detail: 'Người dùng chưa đăng nhập được.', to: accounts({ state: 'unprovisioned' }) }] : []),
    ...(noModule ? [{ tone: 'info' as const, text: noModule + ' tài khoản hoạt động chưa được cấp phân hệ', detail: 'Người dùng đăng nhập nhưng chưa có chức năng nghiệp vụ.', to: accounts({ module: 'none' }) }] : []),
    ...(noScope ? [{ tone: 'info' as const, text: noScope + ' tài khoản chưa có phạm vi tổ chức', detail: 'Cần gán công ty hoặc đơn vị.', to: accounts() }] : []),
    ...(summary.data?.loginsDenied ? [{ tone: 'info' as const, text: summary.data.loginsDenied + ' lượt đăng nhập bị từ chối trong 24 giờ', detail: 'Mở nhật ký từ đầu ngày hôm qua.', to: '/admin/audit-logs?action=login&outcome=denied&from=' + yesterday }] : []),
  ];
  const errors = [users, catalog, summary].filter(query => query.error);
  const ready = users.isSuccess || !access?.users;
  const last = backups.data?.lastSuccess;

  const files = summary.data?.files ?? [];
  const modules = catalog.data?.modules.filter(module => module.active) ?? [];
  const whole = scope.company || scope.unit ? 'Toàn hệ thống' : undefined;

  const reports: Report[] = [
    ...(access?.backups ? [{ id: 'admin-backups', icon: 'backup' as const, title: 'Sao lưu và tệp lưu trữ', summary: backups.data && 'Bản gần nhất ' + when(last?.createdAt), warning: (problem || failedRun) && 'Cần xử lý', viewAll: { to: '/admin/backups', label: 'Quản lý sao lưu' }, narrow: true,
      children: () => <Stack gap={1} sx={{ p: 1.75 }}>
        {backups.isPending ? <LoadingState compact/> : backups.error ? <ErrorState message={errorText(backups.error)} retry={() => backups.refetch()}/> : <>
          <Row label="Bản sao lưu gần nhất">{when(last?.createdAt)}</Row>
          <Row label="Bản đã khôi phục thử gần nhất">{when(backups.data.lastRecoverable?.createdAt)}</Row>
          <Row label="Lần chạy tiếp theo">{backups.data.nextRun ? when(backups.data.nextRun) : 'Chưa bật lịch'}</Row>
          <Row label="Đang lưu">{backups.data.count} bản, {bytes(backups.data.totalBytes)}</Row>
        </>}
        {summary.data && <Row label="Tệp lưu trữ">{files.reduce((sum, row) => sum + row.count, 0)} tệp, {bytes(files.reduce((sum, row) => sum + row.bytes, 0))}</Row>}
      </Stack> }] : []),
    ...(access?.audit ? [{ id: 'admin-activity', icon: 'history' as const, title: 'Hoạt động gần đây', summary: '8 thao tác mới nhất', viewAll: { to: '/admin/audit-logs', label: 'Xem nhật ký' }, narrow: true, children: () => <RecentActivity/> }] : []),
  ];

  return <DashboardLayout
    header={<DashboardHeader title="Quản trị ERP" refresh={() => { for (const query of [users, catalog, summary, backups]) if (query.isFetched) void query.refetch(); }} refreshing={users.isRefetching}/>}
    filters={users.data && companies.length > 0 && <DashboardFilterBar reset={() => setScope({ company: '', unit: '' })} applied={[
      ...(scope.company ? [{ key: 'company', label: 'Công ty: ' + (companies.find(row => row.id === scope.company)?.name ?? '—'), remove: () => setScope({ company: '', unit: '' }) }] : []),
      ...(scope.unit ? [{ key: 'unit', label: 'Đơn vị: ' + (units.find(row => row.id === scope.unit)?.name ?? '—'), remove: () => setScope({ ...scope, unit: '' }) }] : []),
    ]}>
      <Pick label="Công ty" value={scope.company} choices={companies} all="Tất cả công ty" set={company => setScope({ company, unit: '' })}/>
      <Pick label="Đơn vị" value={scope.unit} choices={units} all="Tất cả đơn vị" set={unit => setScope({ ...scope, unit })}/>
    </DashboardFilterBar>}
    kpis={<>
      {errors.length > 0 && <ErrorState message={errorText(errors[0].error)} retry={() => { for (const query of errors) void query.refetch(); }}/>}
      {!ready && !errors.length && <LoadingState label="Đang tải tổng quan"/>}
      {users.data && <KpiGrid label="Số liệu tài khoản">
        <KpiCard icon="users" progress={directory.length ? count('active') / directory.length * 100 : null} label="Tài khoản" value={directory.length} note={count('active') + ' đang hoạt động'} to={accounts()}/>
        <KpiCard icon="alert" label="Chưa có mật khẩu" value={count('unprovisioned')} unit="tài khoản" note="Chưa đăng nhập được" tone={count('unprovisioned') ? 'warning' : undefined} to={accounts({ state: 'unprovisioned' })}/>
        {modules.map(module => <KpiCard icon={module.application.code === 'procurement' ? 'cart' : module.application.code === 'sales' ? 'sales' : 'layers'} key={module.application.code} label={module.application.name}
          value={directory.filter(user => matchesModule(user, module.application.code)).length} unit="tài khoản" note="Có quyền vào phân hệ" to={accounts({ module: module.application.code })}/>)}
        {summary.data && <KpiCard icon="organization" label="Công ty / đơn vị" value={summary.data.companies + ' / ' + summary.data.units} note={whole ?? 'Đang hoạt động'} to="/admin/organizations"/>}
        {summary.data?.activeSessions != null && <KpiCard icon="shield" label="Phiên đăng nhập" value={summary.data.activeSessions} note={whole ?? 'Còn hiệu lực'} to="/admin/security"/>}
      </KpiGrid>}
    </>}
    sections={<>
      {reports.length > 0 && <ReportCenter reports={reports}/>}
      {!access?.users && access?.procurementProjects && <Typography>Bạn được quản lý quyền dự án. <Link component={RouterLink} to="/admin/procurement-projects">Mở quyền dự án Mua hàng</Link></Typography>}
    </>}>
    <WorkQueue span={5} pending={!ready && !errors.length} empty="Không có việc tồn đọng về tài khoản và sao lưu."
      items={issues.map(issue => ({ key: issue.text, title: issue.text, detail: issue.detail, to: issue.to, tone: issue.tone, badge: issue.tone === 'danger' ? 'Khẩn' : issue.tone === 'warning' ? 'Cần xem' : 'Theo dõi' }))}/>
    {users.data && <ChartCard span={4} title="Trạng thái đăng nhập" empty={!directory.length && 'Không có tài khoản trong phạm vi đang xem.'}>
      <DonutChart label="Tài khoản theo trạng thái đăng nhập" center={directory.length} caption="tài khoản" size={132} slices={states.filter(([state]) => count(state)).map(([state, tone]) => ({ key: state, name: stateLabels[state], value: count(state), color: tones[tone].fill, to: accounts({ state }) }))}/>
    </ChartCard>}
    {users.data && modules.length > 0 && <ChartCard span={3} title="Tài khoản theo phân hệ" note="Một tài khoản có thể dùng nhiều phân hệ.">
      <HorizontalBarChart label="Tài khoản theo phân hệ" bars={[...modules.map(module => ({ key: module.application.code, label: module.application.name, value: directory.filter(user => matchesModule(user, module.application.code)).length, to: accounts({ module: module.application.code }) })),
        { key: 'none', label: 'Chưa cấp phân hệ', value: directory.filter(user => matchesModule(user, 'none')).length, tone: 'neutral' as const, to: accounts({ module: 'none' }) }].map(row => ({ ...row, of: directory.length, text: row.value }))}/>
    </ChartCard>}
  </DashboardLayout>;
}

function RecentActivity() {
  const recent = useAuditSearch(new URLSearchParams({ size: '8' }));
  if (!recent.data) return recent.error ? <ErrorState message={errorText(recent.error)} retry={recent.refetch}/> : <LoadingState compact/>;
  if (!recent.data.items.length) return <EmptyState title="Chưa có hoạt động"/>;
  return <Stack component="ol" divider={<Divider component="li" aria-hidden/>} sx={{ m: 0, p: 0, listStyle: 'none' }}>{recent.data.items.map(item => <Stack component="li" key={item.id} direction="row" justifyContent="space-between" gap={1.5} sx={{ px: 1.75, py: .75 }}>
    <Box sx={{ minWidth: 0 }}><Typography variant="body2" fontWeight={600}>{actionLabel(item.action)}{item.outcome !== 'success' && ' · ' + (outcomes[item.outcome]?.label ?? item.outcome)}</Typography>
      <Typography variant="caption" color="text.secondary">{item.actor?.name ?? 'Hệ thống'} · {auditModules[item.module] ?? item.module}</Typography></Box>
    <Typography variant="caption" color="text.secondary" noWrap>{when(item.at)}</Typography>
  </Stack>)}</Stack>;
}

function Row({ label, children }: { label: string; children: React.ReactNode }) {
  return <Stack direction="row" justifyContent="space-between" gap={2}><Typography variant="body2" color="text.secondary">{label}</Typography><Typography variant="body2" fontWeight={600} textAlign="right">{children}</Typography></Stack>;
}
