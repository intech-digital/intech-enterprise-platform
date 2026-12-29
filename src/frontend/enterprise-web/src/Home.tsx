import { Alert, Box, Button, ButtonBase, Stack, Typography } from '@mui/material';
import { Link as RouterLink } from 'react-router-dom';
import { CoreError, type ErpApplication } from './core-api';
import { codeLabels, useNotificationQuery, type InboxRow, type Page } from './notifications/api';
import { useProcurement, useWorkspace } from './procurement/api';
import { procurementMenu } from './procurement/navigation';
import { useSalesQuery } from './sales/api';
import { businessDate } from './sales/money';
import { useSession } from './session';
import { Card, color, EmptyState, ErrorState, LinkRow, srOnly, tones, type Tone } from './ui';
import { WorkspaceIcon, type WorkspaceIconName } from './WorkspaceIcon';
import LoadingState from './LoadingState';

// Keyed by the icon name the API sends. A module added later gets the default tile without a change here.
const moduleLooks: Record<string, { icon: WorkspaceIconName; tile: string }> = {
  sales: { icon: 'sales', tile: color.brand }, data: { icon: 'cart', tile: color.info }, settings: { icon: 'settings', tile: color.nav } };
const defaultLook = { icon: 'data' as const, tile: color.brand };
type Work = { key: string; count: number; label: string; hint: string; to: string; tone: Tone };

export function Home() {
  const session = useSession();
  const user = session.data?.user;
  const unavailable = session.isError && !(session.error instanceof CoreError && session.error.status === 401);
  const ready = Boolean(user && !user.mustChangePassword);

  return <Stack gap={2.5} sx={{ width: '100%', maxWidth: 1180, mx: 'auto' }}>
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
  const panels = Number(sales || purchase) + Number(notified);

  return <Stack gap={{ xs: 3, md: 4 }}>
    <Box component="section" aria-labelledby="modules-title">
      <Typography id="modules-title" component="h2" sx={srOnly}>Phân hệ của bạn</Typography>
      {modules.length === 0 && <Alert severity="info">Tài khoản chưa được cấp quyền vào phân hệ nghiệp vụ.</Alert>}
      {modules.length > 0 && <Box component="ul" sx={{ listStyle: 'none', m: 0, p: 0, py: { md: 2 }, display: 'grid', justifyContent: 'center', gap: { xs: 1, sm: 2 },
        gridTemplateColumns: { xs: 'repeat(auto-fit,minmax(104px,1fr))', sm: 'repeat(auto-fit,172px)' } }}>
        {modules.map(module => <Box component="li" key={module.code} sx={{ display: 'flex' }}><ModuleTile module={module}/></Box>)}
      </Box>}
    </Box>
    {panels > 0 && <Box sx={{ display: 'grid', gap: 2, alignItems: 'start', width: '100%', maxWidth: panels > 1 ? undefined : 720, mx: 'auto',
      gridTemplateColumns: { xs: 'minmax(0,1fr)', md: panels > 1 ? 'repeat(2,minmax(0,1fr))' : 'minmax(0,1fr)' } }}>
      {(sales || purchase) && <Card title="Việc cần xử lý" flush>
        {failed.length > 0 && <Box p={2}><ErrorState message="Chưa tải được một phần công việc." retry={() => Promise.all(failed.map(source => source.refetch()))}/></Box>}
        {loading ? <LoadingState compact/> : !work.length && !failed.length ? <EmptyState title="Không có việc nào đang chờ bạn"/> : <Stack component="ul" sx={{ listStyle: 'none', m: 0, p: 0 }}>
          {work.map((row, index) => <Box component="li" key={row.key} sx={{ borderTop: index ? 1 : 0, borderColor: 'divider' }}>
            <LinkRow to={row.to}>
              <Box component="span" sx={{ minWidth: 44, px: .75, py: .5, borderRadius: 1.5, textAlign: 'center', fontSize: 16, fontWeight: 700, fontVariantNumeric: 'tabular-nums', color: tones[row.tone].text, bgcolor: tones[row.tone].soft }}>{row.count}</Box>
              <Box component="span" sx={{ flex: 1, minWidth: 0 }}><Typography component="span" display="block" fontWeight={600}>{row.label}</Typography>
                <Typography component="span" display="block" variant="caption" color="text.secondary">{row.hint}</Typography></Box>
              <WorkspaceIcon name="chevron" size={16}/>
            </LinkRow></Box>)}
        </Stack>}
      </Card>}
      {notified && <Card title="Thông báo chưa đọc" flush action={<Button size="small" component={RouterLink} to="/notifications">Xem tất cả</Button>}>
        {inbox.isError ? <Box p={2}><ErrorState message="Chưa tải được thông báo." retry={inbox.refetch}/></Box> : inbox.isPending ? <LoadingState compact/>
          : !inbox.data.items?.length ? <EmptyState title="Bạn đã đọc hết thông báo"/> : <Stack component="ul" sx={{ listStyle: 'none', m: 0, p: 0 }}>
            {inbox.data.items.map((row, index) => <Box component="li" key={row.id} sx={{ borderTop: index ? 1 : 0, borderColor: 'divider' }}>
              <LinkRow to={'/notifications/' + row.id}>
                <Typography component="span" variant="body2" fontWeight={500} sx={{ flex: 1, minWidth: 0 }}>{codeLabels[row.code] || 'Cơ hội cần xử lý'}</Typography>
                <Typography component="span" variant="caption" color="text.secondary" sx={{ whiteSpace: 'nowrap', lineHeight: 1.65 }}>{businessDate(row.createdAt)}</Typography>
              </LinkRow></Box>)}
          </Stack>}
      </Card>}
    </Box>}
  </Stack>;
}

function ModuleTile({ module }: { module: ErpApplication }) {
  const look = moduleLooks[module.icon] ?? defaultLook;
  return <ButtonBase component={RouterLink} to={module.path} sx={{ width: '100%', display: 'flex', flexDirection: 'column', justifyContent: 'flex-start', gap: 1.5, px: 1, py: 2, borderRadius: 3, color: 'text.primary',
    transition: 'background-color 140ms ease, box-shadow 140ms ease', '& .module-icon': { transition: 'transform 140ms ease' },
    '&:hover': { bgcolor: 'background.paper', boxShadow: '0 6px 20px rgb(20 38 43 / .10)', '& .module-icon': { transform: 'translateY(-2px)' } },
    '&:active': { bgcolor: 'action.selected', '& .module-icon': { transform: 'scale(.96)' } }, '&.Mui-focusVisible': { outline: 2, outlineColor: 'primary.main', outlineOffset: 2 },
    '@media (prefers-reduced-motion: reduce)': { '&, & .module-icon': { transition: 'none', transform: 'none !important' } } }}>
    <Box className="module-icon" component="span" sx={{ display: 'grid', placeItems: 'center', width: { xs: 72, sm: 88 }, height: { xs: 72, sm: 88 }, borderRadius: { xs: '18px', sm: '22px' }, bgcolor: look.tile, color: 'white' }}>
      <WorkspaceIcon name={look.icon} size={44}/></Box>
    <Typography component="span" sx={{ fontSize: { xs: 14, sm: 15 }, fontWeight: 600, lineHeight: 1.35, textAlign: 'center', textWrap: 'balance' }}>{module.name}</Typography>
  </ButtonBase>;
}
