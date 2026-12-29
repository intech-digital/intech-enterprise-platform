import { Alert, Box, Button, ButtonBase, Stack, Typography } from '@mui/material';
import { Link as RouterLink } from 'react-router-dom';
import { CoreError, type ErpApplication } from './core-api';
import { codeLabels, useNotificationQuery, type InboxRow, type Page } from './notifications/api';
import { useProcurement, useWorkspace } from './procurement/api';
import { procurementMenu } from './procurement/navigation';
import { useSalesQuery } from './sales/api';
import { businessDate } from './sales/money';
import { useSession } from './session';
import { Card, color, EmptyState, ErrorState, LinkRow, tones, type Tone } from './ui';
import { WorkspaceIcon, type WorkspaceIconName } from './WorkspaceIcon';
import LoadingState from './LoadingState';

// Keyed by the icon name the API sends. A module added later gets the default look without a change here.
const moduleLooks: Record<string, { icon: WorkspaceIconName; ink: string; soft: string; edge: string }> = {
  sales: { icon: 'sales', ink: color.brand, soft: color.brandSoft, edge: color.moduleBrand }, data: { icon: 'cart', ink: color.moduleBlueInk, soft: color.moduleBlueSoft, edge: color.moduleBlue },
  settings: { icon: 'settings', ink: color.textMuted, soft: color.neutralSoft, edge: color.moduleSlate } };
const defaultLook = { ...moduleLooks.sales, icon: 'data' as const };
const today = () => {
  const text = new Intl.DateTimeFormat('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh', weekday: 'long', day: '2-digit', month: '2-digit', year: 'numeric' }).format(new Date());
  return text.charAt(0).toUpperCase() + text.slice(1);
};
type Work = { key: string; count: number; label: string; hint: string; to: string; tone: Tone };

export function Home() {
  const session = useSession();
  const user = session.data?.user;
  const unavailable = session.isError && !(session.error instanceof CoreError && session.error.status === 401);
  const ready = Boolean(user && !user.mustChangePassword);

  return <Stack gap={{ xs: 2, md: 2.5 }} sx={{ width: '100%', maxWidth: 1240, mx: 'auto' }}>
    <Stack component="section" aria-labelledby="workspace-title" direction={{ sm: 'row' }} gap={{ xs: .5, sm: 2 }} justifyContent="space-between" alignItems={{ sm: ready ? 'flex-end' : 'center' }}
      sx={ready ? undefined : { bgcolor: 'background.paper', border: 1, borderColor: 'divider', borderRadius: 2, p: { xs: 2.5, sm: 4 } }}>
      <Box>
        <Typography id="workspace-title" component="h1" variant="h4" sx={{ fontSize: { sm: 28 } }}>Không gian làm việc</Typography>
        <Typography color="text.secondary" mt={.5}>
          {user ? `Xin chào, ${user.displayName}.` : 'Đăng nhập bằng tài khoản INTECH để truy cập các phân hệ nghiệp vụ của bạn.'}
        </Typography>
      </Box>
      {!ready && !session.isPending && <Button component={RouterLink} to={user ? '/account/password' : '/login'} variant="contained" size="large" endIcon={<WorkspaceIcon name="arrow"/>} sx={{ flex: 'none' }}>
        {user ? 'Đổi mật khẩu' : 'Đăng nhập vào ERP'}</Button>}
      {ready && <Typography color="text.secondary" sx={{ flex: 'none' }}>{today()}</Typography>}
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
  const inbox = useNotificationQuery<Page<InboxRow>>(['inbox', 'home'], '?page=1&size=4&read=false', notified);
  const work: Work[] = [
    { key: 'sign', count: approvals.data?.count ?? 0, label: 'Hồ sơ chờ bạn ký', hint: 'Kiểm soát mua hàng', to: '/procurement/approvals', tone: 'warning' as const },
    { key: 'over', count: overdue.data?.total ?? 0, label: 'Cơ hội quá hạn hoặc chậm', hint: 'Quản lý kinh doanh', to: '/sales/alerts', tone: 'danger' as const },
    { key: 'due', count: due.data?.total ?? 0, label: 'Cơ hội sắp đến hạn', hint: 'Quản lý kinh doanh', to: '/sales/alerts', tone: 'info' as const },
  ].filter(row => row.count > 0);
  const sources = [approvals, overdue, due];
  const loading = purchase && workspace.isPending || sources.some(source => source.isLoading);
  const failed = [workspace, ...sources].filter(source => source.isError);
  const panels = Number(sales || purchase) + Number(notified);

  return <Stack gap={{ xs: 2, md: 2.5 }}>
    <Box component="section" aria-labelledby="modules-title">
      <Typography id="modules-title" component="h2" variant="h6" mb={1}>Phân hệ của bạn</Typography>
      {modules.length === 0 && <Alert severity="info">Tài khoản chưa được cấp quyền vào phân hệ nghiệp vụ.</Alert>}
      {modules.length > 0 && <Box component="ul" sx={{ listStyle: 'none', m: 0, p: 0, display: 'grid', gap: { xs: 1.25, sm: 2 }, gridTemplateColumns: 'repeat(auto-fill,minmax(min(100%,300px),1fr))' }}>
        {modules.map(module => <Box component="li" key={module.code} sx={{ display: 'flex', minWidth: 0 }}><ModuleCard module={module}/></Box>)}
      </Box>}
    </Box>
    {panels > 0 && <Box sx={{ display: 'grid', gap: 2, alignItems: 'start', gridTemplateColumns: { xs: 'minmax(0,1fr)', md: 'repeat(2,minmax(0,1fr))' } }}>
      {(sales || purchase) && <Card title="Việc cần xử lý" icon={<WorkspaceIcon name="tasks"/>} flush>
        {failed.length > 0 && <Box p={2}><ErrorState message="Chưa tải được một phần công việc." retry={() => Promise.all(failed.map(source => source.refetch()))}/></Box>}
        {loading ? <LoadingState compact/> : !work.length && !failed.length ? <EmptyState title="Không có việc nào đang chờ bạn"/> : <Stack component="ul" sx={{ listStyle: 'none', m: 0, p: 0 }}>
          {work.map((row, index) => <Box component="li" key={row.key} sx={{ borderTop: index ? 1 : 0, borderColor: 'divider' }}>
            <LinkRow to={row.to}>
              <Box component="span" sx={{ minWidth: 40, height: 40, px: .75, display: 'grid', placeItems: 'center', borderRadius: 1.5, fontSize: 16, fontWeight: 700, fontVariantNumeric: 'tabular-nums', color: tones[row.tone].text, bgcolor: tones[row.tone].soft }}>{row.count}</Box>
              <Box component="span" sx={{ flex: 1, minWidth: 0 }}><Typography component="span" display="block" fontWeight={600}>{row.label}</Typography>
                <Typography component="span" display="block" variant="caption" color="text.secondary">{row.hint}</Typography></Box>
              <WorkspaceIcon name="chevron" size={16}/>
            </LinkRow></Box>)}
        </Stack>}
      </Card>}
      {notified && <Card title="Thông báo chưa đọc" icon={<WorkspaceIcon name="bell"/>} flush action={<Button size="small" component={RouterLink} to="/notifications">Xem tất cả</Button>}>
        {inbox.isError ? <Box p={2}><ErrorState message="Chưa tải được thông báo." retry={inbox.refetch}/></Box> : inbox.isPending ? <LoadingState compact/>
          : !inbox.data.items?.length ? <EmptyState title="Bạn đã đọc hết thông báo"/> : <Stack component="ul" sx={{ listStyle: 'none', m: 0, p: 0 }}>
            {inbox.data.items.map((row, index) => <Box component="li" key={row.id} sx={{ borderTop: index ? 1 : 0, borderColor: 'divider' }}>
              <LinkRow to={'/notifications/' + row.id}>
                <Box component="span" sx={{ width: 40, height: 40, flex: 'none', display: 'grid', placeItems: 'center', borderRadius: 1.5, color: 'primary.main', bgcolor: 'primary.light' }}><WorkspaceIcon name={row.category === 'procurement' ? 'package' : 'sales'}/></Box>
                <Box component="span" sx={{ flex: 1, minWidth: 0 }}><Typography component="span" display="block" fontWeight={600}>{codeLabels[row.code] || 'Cơ hội cần xử lý'}</Typography>
                  <Typography component="span" display="block" variant="caption" color="text.secondary">{businessDate(row.createdAt)}</Typography></Box>
                <Box component="span" aria-hidden sx={{ width: 8, height: 8, flex: 'none', borderRadius: '50%', bgcolor: 'primary.main' }}/>
              </LinkRow></Box>)}
          </Stack>}
      </Card>}
    </Box>}
  </Stack>;
}

function ModuleCard({ module }: { module: ErpApplication }) {
  const look = moduleLooks[module.icon] ?? defaultLook;
  return <ButtonBase component={RouterLink} to={module.path} sx={{ width: '100%', display: 'flex', justifyContent: 'flex-start', gap: 2, px: 2, py: { xs: 1.5, sm: 2.25 }, textAlign: 'left', color: 'text.primary', bgcolor: 'background.paper',
    border: 1, borderColor: 'divider', borderTop: 3, borderTopColor: look.edge, borderRadius: 2, boxShadow: '0 1px 2px rgb(20 38 43 / .05)', transition: 'border-color 140ms ease, box-shadow 140ms ease, background-color 140ms ease',
    '&:hover': { borderColor: look.ink, boxShadow: '0 4px 12px rgb(20 38 43 / .09)' }, '&:active': { bgcolor: 'action.hover', boxShadow: 'none' },
    '&.Mui-focusVisible': { outline: 2, outlineColor: 'primary.main', outlineOffset: 2 }, '@media (prefers-reduced-motion: reduce)': { transition: 'none' } }}>
    <Box component="span" sx={{ display: 'grid', placeItems: 'center', flex: 'none', width: { xs: 48, sm: 56 }, height: { xs: 48, sm: 56 }, borderRadius: 2, bgcolor: look.soft, color: look.ink }}><WorkspaceIcon name={look.icon} size={28}/></Box>
    <Typography component="span" sx={{ flex: 1, minWidth: 0, fontSize: 16, fontWeight: 600, lineHeight: 1.4 }}>{module.name}</Typography>
    <Box component="span" sx={{ display: 'flex', color: 'text.secondary' }}><WorkspaceIcon name="chevron" size={18}/></Box>
  </ButtonBase>;
}
