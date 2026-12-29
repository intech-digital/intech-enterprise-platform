import { Alert, Box, Button, Link, Paper, Stack, Typography } from '@mui/material';
import { Link as RouterLink } from 'react-router-dom';
import { CoreError, type ErpApplication } from './core-api';
import { visibleAdminPages } from './accounts/admin-navigation';
import { codeLabels, useNotificationQuery, type InboxRow, type Page } from './notifications/api';
import { useProcurement, useWorkspace } from './procurement/api';
import { procurementMenu, procurementTarget } from './procurement/navigation';
import { useSalesQuery } from './sales/api';
import { businessDate } from './sales/money';
import { useSession } from './session';
import { Card, EmptyState, ErrorState, tones, type Tone } from './ui';
import { WorkspaceIcon, type WorkspaceIconName } from './WorkspaceIcon';
import LoadingState from './LoadingState';

const moduleIcons: Record<string, WorkspaceIconName> = { sales: 'sales', data: 'data', settings: 'organization' };
const purchaseShortcuts = ['ky-duyet', 'lap-de-xuat', 'de-xuat', 'timeline', 'cong-trinh', 'thanh-toan'];
type Shortcut = { label: string; to: string | { pathname: string; search: string } };
type Work = { key: string; count: number; label: string; hint: string; to: string; tone: Tone };

export function Home() {
  const session = useSession();
  const user = session.data?.user;
  const unavailable = session.isError && !(session.error instanceof CoreError && session.error.status === 401);
  const ready = Boolean(user && !user.mustChangePassword);

  return <Stack gap={2.5} sx={{ width: '100%' }}>
    <Stack component="section" aria-labelledby="workspace-title" direction={{ sm: 'row' }} gap={2} justifyContent="space-between" alignItems={{ sm: 'center' }}
      sx={ready ? undefined : { bgcolor: 'background.paper', border: 1, borderColor: 'divider', borderRadius: 2, p: { xs: 2.5, sm: 4 } }}>
      <Box>
        <Typography id="workspace-title" component="h1" variant="h4">Không gian làm việc INTECH</Typography>
        <Typography color="text.secondary" mt={.5}>
          {user ? `Xin chào, ${user.displayName}. Chọn phân hệ để bắt đầu công việc.` : 'Đăng nhập bằng tài khoản INTECH để truy cập các phân hệ nghiệp vụ của bạn.'}
        </Typography>
      </Box>
      {!ready && !session.isPending && <Button component={RouterLink} to={user ? '/account/password' : '/login'} variant="contained" size="large" endIcon={<WorkspaceIcon name="arrow"/>} sx={{ flex: 'none' }}>
        {user ? 'Đổi mật khẩu' : 'Đăng nhập vào ERP'}</Button>}
    </Stack>
    {unavailable && <Alert severity="warning" action={<Button color="inherit" onClick={() => { void session.refetch(); }}>Thử lại</Button>}>
      Chưa xác minh được phiên đăng nhập. Bạn có thể thử lại hoặc đăng nhập lại.
    </Alert>}
    {ready && <Workspace/>}
  </Stack>;
}

function Workspace() {
  const session = useSession().data;
  const modules = session?.applications ?? [];
  const sales = session?.moduleAccess?.sales === true;
  const purchase = session?.moduleAccess?.procurement === true;
  const workspace = useWorkspace();
  const screens = procurementMenu(workspace.data?.projects ? workspace.data : undefined, false).flatMap(group => group.items.flatMap(item => 'children' in item ? item.children : [item]));
  const notified = sales || workspace.data?.notificationsEnabled === true;
  const approvals = useProcurement<{ count: number }>(screens.some(item => item.id === 'ky-duyet') ? '/approval-inbox' : null);
  const overdue = useSalesQuery<{ total: number }>(['dashboard-actions', 'over', {}], '/actions?kind=over&size=6', sales);
  const due = useSalesQuery<{ total: number }>(['dashboard-actions', 'due', {}], '/actions?kind=due&size=6', sales);
  const inbox = useNotificationQuery<Page<InboxRow>>(['inbox', 'home'], '?page=1&size=5&read=false', notified);
  const work: Work[] = [
    { key: 'sign', count: approvals.data?.count ?? 0, label: 'Hồ sơ chờ bạn ký', hint: 'Kiểm soát mua hàng', to: '/procurement/approvals', tone: 'warning' as const },
    { key: 'over', count: overdue.data?.total ?? 0, label: 'Cơ hội quá hạn hoặc chậm', hint: 'Quản lý kinh doanh', to: '/sales/alerts', tone: 'danger' as const },
    { key: 'due', count: due.data?.total ?? 0, label: 'Cơ hội sắp đến hạn', hint: 'Quản lý kinh doanh', to: '/sales/alerts', tone: 'info' as const },
  ].filter(row => row.count > 0);
  const sources = [approvals, overdue, due];
  const loading = purchase && workspace.isPending || sources.some(source => source.isLoading);
  const failed = [workspace, ...sources].filter(source => source.isError);
  const shortcuts = (module: ErpApplication): Shortcut[] => module.code === 'sales' ? [
    { label: 'Cơ hội & chăm sóc', to: '/sales/opportunities' }, { label: 'Khách hàng', to: '/sales/customers' }, { label: 'Chỉ tiêu doanh số', to: '/sales/targets' }]
    : module.code === 'procurement' ? purchaseShortcuts.flatMap(id => screens.filter(item => item.id === id)).slice(0, 3).map(item => ({ label: item.label, to: procurementTarget(item, new URLSearchParams()) }))
      : module.code === 'administration' ? visibleAdminPages(session?.administration).filter(page => ['users', 'procurementProjects', 'backups', 'audit'].includes(page.capability) && !/legacy|file/.test(page.path)).slice(0, 3).map(page => ({ label: page.label, to: page.path })) : [];

  return <Box sx={{ display: 'grid', gap: 2, alignItems: 'start', gridTemplateColumns: { xs: 'minmax(0,1fr)', lg: 'minmax(0,1.7fr) minmax(320px,1fr)' } }}>
    <Stack gap={2} sx={{ minWidth: 0 }}>
      <Box component="section" aria-labelledby="modules-title">
        <Typography id="modules-title" component="h2" variant="h6" mb={1}>Phân hệ của bạn</Typography>
        {modules.length === 0 && <Alert severity="info">Tài khoản chưa được cấp quyền vào phân hệ nghiệp vụ.</Alert>}
        <Box sx={{ display: 'grid', gridTemplateColumns: { xs: 'minmax(0,1fr)', sm: 'repeat(auto-fit,minmax(250px,1fr))' }, gap: 1.5 }}>
          {modules.map(module => { const links = shortcuts(module); return <Paper key={module.code} variant="outlined" sx={{ p: 2, display: 'flex', flexDirection: 'column', gap: 1.25, borderRadius: 2,
            transition: 'border-color 140ms ease', '&:hover': { borderColor: 'primary.main' }, '@media (prefers-reduced-motion: reduce)': { transition: 'none' } }}>
            <Stack direction="row" gap={1.25} alignItems="center">
              <Box sx={{ p: 1, display: 'flex', borderRadius: 1.5, bgcolor: 'primary.light', color: 'primary.main' }}><WorkspaceIcon name={moduleIcons[module.icon] ?? 'data'}/></Box>
              <Typography component="h3" variant="h6"><Link component={RouterLink} to={module.path} color="inherit" underline="hover">{module.name}</Link></Typography>
            </Stack>
            <Typography color="text.secondary" variant="body2" sx={{ flex: 1 }}>{module.description}</Typography>
            {links.length > 0 && <Stack component="ul" sx={{ listStyle: 'none', m: 0, p: 0, pt: 1, borderTop: 1, borderColor: 'divider' }}>
              {links.map(link => <li key={link.label}><Link component={RouterLink} to={link.to} underline="hover" sx={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', minHeight: 32, fontSize: 13.5, fontWeight: 500 }}>
                {link.label}<WorkspaceIcon name="chevron" size={14}/></Link></li>)}
            </Stack>}
          </Paper>; })}
        </Box>
      </Box>
    </Stack>
    <Stack gap={2} sx={{ minWidth: 0 }}>
      {(sales || purchase) && <Card title="Việc cần xử lý" flush>
        {failed.length > 0 && <Box p={2}><ErrorState message="Chưa tải được một phần công việc." retry={() => Promise.all(failed.map(source => source.refetch()))}/></Box>}
        {loading ? <LoadingState compact/> : !work.length && !failed.length ? <EmptyState title="Không có việc nào đang chờ bạn"/> : <Stack component="ul" sx={{ listStyle: 'none', m: 0, p: 0 }}>
          {work.map((row, index) => <Box component="li" key={row.key} sx={{ borderTop: index ? 1 : 0, borderColor: 'divider' }}>
            <Link component={RouterLink} to={row.to} color="inherit" underline="none" sx={{ display: 'flex', alignItems: 'center', gap: 1.5, px: 2, py: 1.25, '&:hover': { bgcolor: 'action.hover' }, '&:focus-visible': { outlineOffset: -2 } }}>
              <Box component="span" sx={{ minWidth: 44, px: .75, py: .5, borderRadius: 1.5, textAlign: 'center', fontSize: 16, fontWeight: 700, fontVariantNumeric: 'tabular-nums', color: tones[row.tone].text, bgcolor: tones[row.tone].soft }}>{row.count}</Box>
              <Box component="span" sx={{ flex: 1, minWidth: 0 }}><Typography component="span" display="block" fontWeight={600}>{row.label}</Typography>
                <Typography component="span" display="block" variant="caption" color="text.secondary">{row.hint}</Typography></Box>
              <WorkspaceIcon name="chevron" size={16}/>
            </Link></Box>)}
        </Stack>}
      </Card>}
      {notified && <Card title="Thông báo chưa đọc" flush action={<Button size="small" component={RouterLink} to="/notifications">Xem tất cả</Button>}>
        {inbox.isError ? <Box p={2}><ErrorState message="Chưa tải được thông báo." retry={inbox.refetch}/></Box> : inbox.isPending ? <LoadingState compact/>
          : !inbox.data.items?.length ? <EmptyState title="Bạn đã đọc hết thông báo"/> : <Stack component="ul" sx={{ listStyle: 'none', m: 0, p: 0 }}>
            {inbox.data.items.map((row, index) => <Box component="li" key={row.id} sx={{ borderTop: index ? 1 : 0, borderColor: 'divider' }}>
              <Link component={RouterLink} to={'/notifications/' + row.id} color="inherit" underline="none" sx={{ display: 'flex', justifyContent: 'space-between', gap: 1.5, px: 2, py: 1, '&:hover': { bgcolor: 'action.hover' }, '&:focus-visible': { outlineOffset: -2 } }}>
                <Typography component="span" variant="body2" fontWeight={500}>{codeLabels[row.code] || 'Cơ hội cần xử lý'}</Typography>
                <Typography component="span" variant="caption" color="text.secondary" sx={{ whiteSpace: 'nowrap', lineHeight: 1.65 }}>{businessDate(row.createdAt)}</Typography>
              </Link></Box>)}
          </Stack>}
      </Card>}
    </Stack>
  </Box>;
}
