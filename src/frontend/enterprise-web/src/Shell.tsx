import { lazy, Suspense, useRef, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Link as RouterLink, NavLink, Outlet, useLocation, useNavigation } from 'react-router-dom';
import { Alert, Box, Button, Chip, Drawer, Link, List, ListItemButton, ListItemText, Stack, SvgIcon, Typography } from '@mui/material';
import LoadingState from './LoadingState';
import NotificationEntry from './notifications/NotificationEntry';
import { queryString, useSalesQuery } from './sales/api';
import SalesScope, { salesScopeSearch, supportsSalesScope } from './sales/SalesScope';
import { SessionLinks, useSession } from './session';
import { useProcurement, useWorkspace } from './procurement/api';
import { procurementMenu, procurementPage, procurementTarget, type ProcurementScreen } from './procurement/navigation';
import { quotationWorkspace } from './procurement/quotationWorkspace';
import { adminPages, visibleAdminPages } from './accounts/admin-navigation';
import { WorkspaceIcon } from './WorkspaceIcon';

const AssistantWidget = lazy(async () => ({ default: (await import('./sales/assistance/Assistant')).AssistantWidget }));
const sections = [
  ['Tổng quan', [
    ['/', 'Trang chủ ERP', 'M3 10l9-7 9 7v10H3zM9 20v-6h6v6'],
    ['/sales', 'Tổng quan', 'M3 3h7v7H3zM14 3h7v7h-7zM3 14h7v7H3zM14 14h7v7h-7z'],
  ]],
  ['Kinh doanh', [
    ['/sales/opportunities', 'Cơ hội & chăm sóc', 'M4 4h16v4H4zM6 8v12h12V8M10 12h4'],
    ['/sales/history', 'Lịch sử khách hàng', 'M12 7v5l3 2M3 12a9 9 0 1 0 18 0 9 9 0 1 0-18 0'],
  ]],
  ['Phân tích', [
    ['/sales/salespeople', 'Tình trạng sale', 'M9 5a3 3 0 1 0 0 6 3 3 0 0 0 0-6M3 20c0-7 12-7 12 0M16 11l2 2 4-4'],
    ['/sales/trends', 'Xu hướng khách hàng', 'M3 17l6-6 4 4 8-8M15 7h6v6'],
    ['/sales/reports', 'Báo cáo', 'M3 5h18v14H3zM3 7l9 6 9-6'],
    ['/sales/targets', 'Chỉ tiêu doanh số', 'M3 12a9 9 0 1 0 18 0 9 9 0 1 0-18 0M7 12a5 5 0 1 0 10 0 5 5 0 1 0-10 0'],
    ['/sales/results', 'Doanh số từng sale', 'M4 20V10M10 20V4M16 20v-7M22 20H2'],
  ]],
  ['Theo dõi', [
    ['/notifications', 'Thông báo', 'M6 9a6 6 0 0 1 12 0v7l2 2H4l2-2V9m4 12h4'],
    ['/sales/customers', 'Khách hàng', 'M3 21V7l9-4 9 4v14M9 21v-6h6v6'],
    ['/sales/assistant', 'Trợ lý', 'M4 5h16v11H9l-5 4zM9 10h6'],
    ['/sales/alerts', 'Cảnh báo', 'M12 3l10 18H2zM12 10v5M12 18v1'],
    ['/sales/personnel-care', 'Chăm sóc nhân sự', 'M12 20C8 17 4 13 4 9a4 4 0 0 1 8-1 4 4 0 0 1 8 1c0 4-4 8-8 11z'],
  ]],
  ['Hệ thống', [
    ['/sales/settings', 'Cài đặt', 'M12 3v3m0 12v3M3 12h3m12 0h3M6 6l2 2m8 8 2 2m0-12-2 2m-8 8-2 2M12 8a4 4 0 1 0 0 8 4 4 0 1 0 0-8'],
  ]],
] as const;

const settingsTitles = [['/account', 'Hồ sơ của tôi'], ['/account/password', 'Đổi mật khẩu'], ['/admin', 'Quản trị ERP'], ...adminPages.map(page => [page.path, page.label]), ['/files', 'Tệp quản trị'], ['/settings', 'Chính sách tệp'], ['/sales/transfer', 'Xuất & nhập dữ liệu'], ['/sales/catalogs', 'Danh mục kinh doanh'], ['/sales/settings/alerts', 'Ngưỡng cảnh báo'], ['/notifications/settings', 'Cài đặt thông báo']];
const routeTitles = [...sections.flatMap(([, links]) => links.map(([to, label]) => [to, label])), ...settingsTitles].sort((a, b) => b[0].length - a[0].length);
const demoProfiles = ['Demo', 'Test', 'Staging', 'Packaging'];

function OutlineIcon({ path }: { path: string }) {
  return <SvgIcon sx={{ width: 18, height: 18 }} viewBox="0 0 24 24"><path d={path} stroke="currentColor" strokeWidth="1.6" fill="none" strokeLinecap="round" strokeLinejoin="round"/></SvgIcon>;
}

export function Layout() {
  const session = useSession();
  const procurement = useWorkspace();
  const location = useLocation();
  const navigation = useNavigation();
  const changingPage = navigation.state !== 'idle' && navigation.location?.pathname !== location.pathname;
  const [mobileOpen, setMobileOpen] = useState(false);
  const [quoteSidebarCollapsed, setQuoteSidebarCollapsed] = useState(false);
  const [assistantOwner, setAssistantOwner] = useState<string | null>(null);
  const assistantTrigger = useRef<HTMLButtonElement>(null);
  const header = useRef<HTMLElement>(null);
  const gate = location.pathname === '/login';
  const user = session.data?.user;
  const publicHome = location.pathname === '/' && !user;
  const admin = user?.role === 'admin' || user?.role === 'director';
  const salesPage = location.pathname === '/sales' || location.pathname.startsWith('/sales/');
  const procurementPath = location.pathname === '/procurement' || location.pathname.startsWith('/procurement/');
  const adminPath = location.pathname === '/admin' || location.pathname.startsWith('/admin/');
  const administration = session.data?.administration;
  const adminLinks = visibleAdminPages(administration);
  const canUseAdmin = adminPath && adminLinks.length > 0;
  const moduleAccess = session.data?.moduleAccess;
  const canUseSales = salesPage && moduleAccess?.sales === true;
  const canUseProcurement = procurementPath && moduleAccess?.procurement === true && !!procurement.data;
  const compatibilityPath = /^\/(?:sales|procurement)\/(?:employees|password)$/.test(location.pathname) || location.pathname === '/procurement/companies';
  const deniedModule = user && !user.mustChangePassword && !compatibilityPath &&
    ((salesPage && moduleAccess?.sales !== true) || (procurementPath && moduleAccess?.procurement !== true));
  const quoteWorkspace = canUseProcurement && Boolean(quotationWorkspace(location.pathname, location.search));
  const compactSidebar = quoteWorkspace && quoteSidebarCollapsed;
  const confirmQuoteLogout = quoteWorkspace ? () =>
    !document.querySelector('[data-quote-dirty], [data-quote-invalid-formula]') || window.confirm('Đăng xuất sẽ bỏ các thay đổi bảng so sánh chưa lưu. Tiếp tục?') : undefined;
  const hasSidebar = canUseSales || canUseProcurement || canUseAdmin;
  const procurementGroups = procurementMenu(procurement.data, administration?.users === true);
  const procurementParams = new URLSearchParams(location.search);
  const procurementActive = procurementPage(location.pathname, procurementParams);
  const [collapsedProcurementGroups, setCollapsedProcurementGroups] = useState<string[]>([]);
  const approvalInbox = procurementActive?.id === 'ky-duyet';
  const showApprovalCount = canUseProcurement &&
    procurementGroups.some(group => group.items.some(item => 'id' in item && item.id === 'ky-duyet'));
  const pendingApprovals = useProcurement<{ count: number }>(showApprovalCount ? '/approval-inbox' : null).data?.count ?? 0;
  const hasAssistant = canUseSales && location.pathname !== '/sales/assistant';
  const assistantOpen = hasAssistant && assistantOwner === user?.id;
  const closeAssistant = (restoreFocus = false) => {
    setAssistantOwner(null);
    if (restoreFocus) assistantTrigger.current?.focus();
  };
  const toggleAssistant = (trigger: HTMLButtonElement) => {
    assistantTrigger.current = trigger;
    setAssistantOwner(assistantOpen ? null : user?.id ?? null);
  };
  const scopeSearch = salesScopeSearch(location.search);
  const active = routeTitles.find(([to]) => location.pathname === to || to !== '/' && location.pathname.startsWith(to + '/'));
  const coreRoleName = user && ({ director: 'Giám đốc', admin: 'Quản trị', manager: 'Quản lý', sale: 'Sale', viewer: 'Chỉ xem' }[user.role] || user.role);
  const roleName = procurementPath ? procurement.data?.procurementRole ?? coreRoleName : coreRoleName;
  const environment = useQuery({ queryKey: ['environment'], queryFn: async () => {
    const response = await fetch('/api/environment');
    return response.ok ? await response.json() as { profile: string; legacyTestData?: boolean } : { profile: 'Local' };
  }, retry: false });
  const profile = environment.data?.profile;
  const environmentSuffix = environment.data?.legacyTestData ? ' · Dữ liệu Legacy kiểm thử' : ' · Dữ liệu giả lập';
  const params = new URLSearchParams(scopeSearch);
  const scope = { companyId: params.get('companyId'), businessUnitId: params.get('businessUnitId'), ownerId: params.get('ownerId') };
  const overdue = useSalesQuery<{ total: number }>(['dashboard-actions', 'over', scope], '/actions' + queryString({ ...scope, kind: 'over', size: 6 }), canUseSales);

  const salesNav = <Stack minHeight="100%" sx={{ p: 1.25 }}>
    <Box textAlign="center" sx={{ py: 1.75, borderBottom: '1px solid #233139' }}>
      <Box component="img" src="/intech-logo.png" alt="INTECH Group" sx={{ width: 158, maxWidth: '100%', height: 'auto', mb: .75 }}/>
      <Typography fontSize={14} fontWeight={800} color="white">QUẢN LÝ KINH DOANH</Typography>
      <Typography variant="caption" color="#8fa0a7">Khách hàng · Cơ hội · Chăm sóc</Typography>
    </Box>
    <List component="div" sx={{ flex: 1 }}>
      {sections.map(([group, links]) => <Box key={group}>
        <Typography sx={{ fontSize: 11, fontWeight: 700, letterSpacing: '.05em', color: '#9baeb7', px: 1.5, pt: 1.5, pb: .5 }}>{group.toUpperCase()}</Typography>
        {links.filter(([to]) => to !== '/sales/personnel-care' || admin).map(([to, label, path]) => <ListItemButton key={to}
          component={NavLink} to={supportsSalesScope(to) ? { pathname: to, search: scopeSearch } : to} end={to === '/sales' || to === '/'} onClick={() => setMobileOpen(false)}
          sx={{ borderRadius: 1, px: 1.5, py: .55, gap: 1, color: '#d0dade', '&:hover': { bgcolor: '#192a32', color: 'white' }, '&.active': { bgcolor: '#14312e', color: 'white', boxShadow: 'inset 3px 0 #2dd4bf', '& svg': { color: '#2dd4bf' } } }}>
          <OutlineIcon path={path}/><ListItemText primary={label} slotProps={{ primary: { fontSize: 13, fontWeight: 600 } }}/>
          {(to === '/sales/alerts' || to === '/sales/opportunities') && !!overdue.data?.total && <Chip size="small" label={overdue.data.total} title={`${overdue.data.total} cơ hội quá hạn hoặc chậm`} aria-hidden="true" sx={{ bgcolor: '#b42318', color: 'white', height: 20 }}/>}
        </ListItemButton>)}
      </Box>)}
    </List>
    <Box sx={{ display: { md: 'none' }, color: 'white' }}><SessionLinks/></Box>
    <Typography variant="caption" sx={{ color: '#9baeb7', pt: 1.5, borderTop: '1px solid #233139' }}>© Intech · Quản lý Kinh doanh</Typography>
  </Stack>;
  function procurementLink(item: ProcurementScreen, nested = false, compact = false) {
    const selected = item === procurementActive;
    return <ListItemButton key={item.id} component={RouterLink} to={procurementTarget(item, procurementParams)}
      onClick={() => setMobileOpen(false)} selected={selected} aria-current={selected ? 'page' : undefined}
      aria-label={compact ? item.label : undefined} title={compact ? item.label : undefined}
      sx={{ borderRadius: 1, px: compact ? .5 : 1.25, py: .3, gap: .75, minHeight: compact ? 38 : 34, ml: nested ? 2.2 : 0,
        justifyContent: compact ? 'center' : undefined,
        '&:hover': { bgcolor: '#192a32', color: 'white' },
        '&.Mui-selected, &.Mui-selected:hover': { bgcolor: '#14312e', color: 'white', boxShadow: 'inset 3px 0 #2dd4bf', '& svg': { color: '#2dd4bf' } } }}>
      <OutlineIcon path={item.icon}/>{!compact && <ListItemText primary={item.label} slotProps={{ primary: { fontSize: nested ? 12 : 13, fontWeight: 600 } }}/>}
      {!compact && item.id === 'ky-duyet' && pendingApprovals > 0 && <Chip size="small" color="error"
        label={pendingApprovals} aria-label={pendingApprovals + ' hồ sơ đến lượt ký'} sx={{ height: 20 }}/>}
    </ListItemButton>;
  }
  function marketNav(surface: string) {
    const compact = surface === 'desktop' && compactSidebar;
    return <Stack minHeight="100%" sx={{ p: 1, color: '#d0dade' }}>
    <Box textAlign="center" sx={{ py: 1.5, borderBottom: '1px solid #233139' }}>
      <Box component={RouterLink} to="/procurement" onClick={() => setMobileOpen(false)} aria-label="Tổng quan">
        <Box component="img" src="/intech-logo.png" alt="INTECH Group" sx={{ width: 158, maxWidth: '100%', height: 'auto', mb: .5 }}/>
      </Box>
      {!compact && <>
        <Typography fontSize={13} fontWeight={800} color="white">QUẢN LÝ MUA HÀNG</Typography>
        <Typography variant="caption" color="#a4b3ba">Định mức · Mua hàng · Thanh toán</Typography>
      </>}
    </Box>
    <List component="div" sx={{ flex: 1 }}>
      <ListItemButton component={RouterLink} to="/" onClick={() => setMobileOpen(false)}
        aria-label={compact ? 'Trang chủ ERP' : undefined} title={compact ? 'Trang chủ ERP' : undefined}
        sx={{ borderRadius: 1, px: 1.25, py: .35, gap: .75, justifyContent: compact ? 'center' : undefined }}>
        <OutlineIcon path="M3 10l9-7 9 7v10H3zM9 20v-6h6v6"/>
        {!compact && <ListItemText primary="Trang chủ ERP" slotProps={{ primary: { fontSize: 13, fontWeight: 600 } }}/>}
      </ListItemButton>
      {procurementGroups.map(section => <Box key={section.title} sx={compact ? { borderTop: '1px solid #233139', mt: .5, pt: .5 } : undefined}>
        {!compact && <Typography sx={{ fontSize: 10, fontWeight: 700, letterSpacing: '.07em', color: '#b6c5ce', px: 1.25, pt: 1.5, pb: .6, textTransform: 'uppercase' }}>
          {section.title}
        </Typography>}
        {section.items.map((item, index) => {
          if ('id' in item) return procurementLink(item, false, compact);
          if (compact) return item.children.map(child => procurementLink(child, false, true));
          const key = section.title + '/' + item.label;
          const open = !collapsedProcurementGroups.includes(key);
          const menuId = 'proc-' + surface + '-' + item.children[0].id + '-' + index;
          return <Box key={key}>
            <ListItemButton component="button" type="button" aria-controls={menuId} aria-expanded={open}
              onClick={() => setCollapsedProcurementGroups(current => open ? [...current, key] : current.filter(group => group !== key))}
              sx={{ width: '100%', px: 1.25, py: .3, gap: .75, minHeight: 34, color: 'inherit', borderRadius: 1 }}>
              <OutlineIcon path={item.icon}/><ListItemText primary={item.label} slotProps={{ primary: { fontSize: 13, fontWeight: 600 } }}/>
              <OutlineIcon path={open ? 'M7 14l5-5 5 5' : 'M7 10l5 5 5-5'}/>
            </ListItemButton>
            <Box id={menuId} hidden={!open} sx={{ ml: 1.2, borderLeft: '1px solid #264049' }}>
              {item.children.map(child => procurementLink(child, true))}
            </Box>
          </Box>;
        })}
      </Box>)}
    </List>
    <Box sx={{ display: { md: 'none' }, color: 'white' }}><SessionLinks beforeLogout={confirmQuoteLogout}/></Box>
    {!compact && <Typography variant="caption" sx={{ color: '#9baeb7', pt: 1.5, borderTop: '1px solid #233139' }}>© Intech · Quản lý Mua hàng</Typography>}
  </Stack>;
  }

  const administrationNav = () => <Stack minHeight="100%" sx={{ p: 1.25, color: '#d0dade' }}>
    <Box textAlign="center" sx={{ py: 1.75, borderBottom: '1px solid #233139' }}>
      <Box component="img" src="/intech-logo.png" alt="INTECH Group" sx={{ width: 158, maxWidth: '100%', height: 'auto', mb: .75 }}/>
      <Typography fontSize={14} fontWeight={800} color="white">QUẢN TRỊ ERP</Typography>
    </Box>
    <List component="div" sx={{ flex: 1 }}>
      {['Tổng quan', ...new Set(adminLinks.map(page => page.group))].map(group => <Box key={group}>
        <Typography sx={{ fontSize: 11, fontWeight: 700, letterSpacing: '.05em', color: '#9baeb7', px: 1.5, pt: 1.5, pb: .5 }}>{group.toUpperCase()}</Typography>
        {(group === 'Tổng quan' ? [{ path: '/', label: 'Trang chủ ERP', icon: 'home' as const },
          { path: '/admin', label: 'Tổng quan quản trị', icon: 'organization' as const }] : adminLinks.filter(page => page.group === group))
          .map(page => <ListItemButton key={page.path} component={NavLink} to={page.path} end={page.path === '/' || page.path === '/admin'}
            onClick={() => setMobileOpen(false)} sx={{ borderRadius: 1, px: 1.5, py: .55, gap: 1, color: '#d0dade',
              '&:hover': { bgcolor: '#192a32', color: 'white' }, '&.active': { bgcolor: '#14312e', color: 'white', boxShadow: 'inset 3px 0 #2dd4bf' } }}>
            <WorkspaceIcon name={page.icon}/><ListItemText primary={page.label} slotProps={{ primary: { fontSize: 13, fontWeight: 600 } }}/>
          </ListItemButton>)}
      </Box>)}
    </List>
    <Box sx={{ display: { md: 'none' }, color: 'white' }}><SessionLinks/></Box>
  </Stack>;
  const sidebar = (surface: string) => canUseAdmin ? administrationNav() : canUseProcurement ? marketNav(surface) : salesNav;

  return <Box sx={{ minHeight: '100vh', display: 'grid', gridTemplateColumns: {
    xs: 'minmax(0,1fr)', md: hasSidebar ? (compactSidebar ? '60px' : '238px') + ' minmax(0,1fr)' : 'minmax(0,1fr)',
  },
    ...(canUseProcurement && { '@media print': { display: 'block', '& > nav, & .erp-header, & .no-print, & button': { display: 'none' },
      '& main': { padding: 0 }, '& table': { fontSize: '10pt' }, '& thead': { display: 'table-header-group' }, '& img': { breakInside: 'avoid' } } }) }}>
    <Link href="#main-content" sx={{ position: 'absolute', left: -9999, '&:focus': { left: 12, top: 12, zIndex: 1500, bgcolor: 'white', p: 1 } }}>Đến nội dung chính</Link>
    {hasSidebar && <Box component="nav" id="erp-desktop-navigation" aria-label="Điều hướng chính" sx={{ display: { xs: 'none', md: 'block' }, height: '100dvh', position: 'sticky', top: 0, overflowY: 'auto', bgcolor: '#10191d' }}>{sidebar('desktop')}</Box>}
    {hasSidebar && <Drawer open={mobileOpen} onClose={() => setMobileOpen(false)} slotProps={{ paper: { sx: { width: 'min(280px, 90vw)', bgcolor: '#10191d' } } }}>{sidebar('mobile')}</Drawer>}
    <Box sx={{ minWidth: 0,
      ...(approvalInbox && { display: { lg: 'flex' }, flexDirection: 'column', height: { lg: '100dvh' } }),
      ...(quoteWorkspace && { display: 'flex', flexDirection: 'column', height: '100dvh', '@media print': { display: 'block', height: 'auto' } }),
    }}>
      <Box component="header" className="erp-header" ref={header} sx={{ position: 'sticky', top: 0, bgcolor: 'background.paper', zIndex: 10, borderBottom: '1px solid', borderColor: 'divider', px: { xs: 1, sm: 2 }, py: 1 }}>
        <Stack direction="row" alignItems="center" gap={1} flexWrap="wrap">
          {hasSidebar && <Button onClick={() => setMobileOpen(true)} aria-label="Mở điều hướng" sx={{ display: { md: 'none' }, minWidth: 38 }}><OutlineIcon path="M4 6h16M4 12h16M4 18h16"/></Button>}
          {quoteWorkspace && <Button size="small" onClick={() => setQuoteSidebarCollapsed(previous => !previous)}
            aria-label={compactSidebar ? 'Mở rộng thanh điều hướng' : 'Thu gọn thanh điều hướng'}
            title={compactSidebar ? 'Mở rộng thanh điều hướng' : 'Thu gọn thanh điều hướng'}
            aria-controls="erp-desktop-navigation" aria-expanded={!compactSidebar}
            sx={{ display: { xs: 'none', md: 'inline-flex' }, minWidth: 36 }}>
            <OutlineIcon path={compactSidebar ? 'M3 5h18v14H3zM8 5v14m5-10 3 3-3 3' : 'M3 5h18v14H3zM8 5v14m8-10-3 3 3 3'}/>
          </Button>}
          {!hasSidebar ? <Link component={RouterLink} to="/" sx={{ display: 'inline-flex', alignItems: 'center', gap: 1.25, textDecoration: 'none', color: 'text.primary' }}>
            <Box component="img" src="/intech-logo.png" alt="INTECH Group" sx={{ width: { xs: 105, sm: 136 }, height: 'auto' }}/>
            <Typography component="span" variant="body2" fontWeight={700}>ERP</Typography>
          </Link> : <Typography fontSize={14} color="text.secondary">
            <Link component={RouterLink} to="/" underline="hover" color="inherit" onClick={() => setMobileOpen(false)}>Trang chủ</Link> /{' '}
            <Box component="strong" color="text.primary">{quoteWorkspace ? 'Mua hàng / So sánh nhà cung cấp'
              : canUseProcurement ? procurementActive?.label || 'Kiểm soát mua hàng' : active?.[1] || 'Quản lý kinh doanh'}</Box>
          </Typography>}
          {canUseSales && supportsSalesScope(location.pathname) && <SalesScope onlySales={location.pathname === '/sales/targets'}/>}
          <Stack direction="row" alignItems="center" justifyContent="flex-end" flexWrap="wrap" gap={.75} sx={{ ml: 'auto', minWidth: 0 }}>
            {user && !user.mustChangePassword && (moduleAccess?.sales || procurement.data?.notificationsEnabled) && <NotificationEntry/>}
            {moduleAccess?.sales && moduleAccess.procurement && (salesPage || procurementPath) &&
              <Button component={RouterLink} to={salesPage ? '/procurement' : '/sales'} size="small">
                {salesPage ? 'Kiểm soát mua hàng' : 'Quản lý kinh doanh'}
              </Button>}
            {profile && (!publicHome || demoProfiles.includes(profile)) && <Chip label={profile.toUpperCase() + (demoProfiles.includes(profile) ? environmentSuffix : '')} size="small" variant="outlined"/>}
            {roleName && <Chip label={roleName} size="small" sx={{ bgcolor: 'primary.light', color: 'primary.main', fontWeight: 600 }}/>}
            {hasAssistant && <Button variant="outlined" aria-expanded={assistantOpen} aria-controls={assistantOpen ? 'intech-assistant' : undefined}
              onClick={event => toggleAssistant(event.currentTarget)} sx={{ gap: .75 }}>
              <OutlineIcon path="M4 5h16v11H9l-5 4zM9 10h6"/>Trợ lý
            </Button>}
            {!gate && <Box sx={{ display: { xs: hasSidebar ? 'none' : 'flex', md: 'flex' } }}>
              <SessionLinks beforeLogout={confirmQuoteLogout}/>
            </Box>}
          </Stack>
        </Stack>
        {changingPage && <Box role="progressbar" aria-label="Đang mở trang" sx={{
          position: 'absolute', inset: 'auto 0 -2px', height: 2, bgcolor: 'primary.light', overflow: 'hidden',
          '@keyframes navigationProgress': { from: { transform: 'translateX(-100%)' }, to: { transform: 'translateX(340%)' } },
          '&::after': { content: '""', display: 'block', width: '30%', height: '100%', bgcolor: 'primary.main', animation: 'navigationProgress 900ms ease-in-out infinite' },
          '@media (prefers-reduced-motion: reduce)': { '&::after': { width: '100%', animation: 'none' } },
        }}/>}
      </Box>
      <Box component="main" id="main-content" aria-busy={changingPage || undefined} sx={{ p: { xs: 1.25, md: 2 },
        pt: location.pathname === '/' ? { xs: 3, md: 5 } : undefined, maxWidth: approvalInbox || quoteWorkspace ? 'none' : canUseProcurement ? 1920 : 1500,
        width: '100%', mx: 'auto', minWidth: 0, ...(approvalInbox && {
          display: { lg: 'flex' }, flexDirection: 'column', flex: 1, minHeight: 0, overflowY: { lg: 'auto' },
        }), ...(quoteWorkspace && {
          display: 'flex', flexDirection: 'column', flex: 1, minHeight: 0,
          '@media print': { display: 'block' },
        }) }}>{deniedModule ? <Alert severity="error">Tài khoản chưa được cấp quyền vào phân hệ này.</Alert> : <Outlet/>}</Box>
    </Box>
    {assistantOpen && <Suspense fallback={<Box sx={{ position: 'fixed', top: 76, right: 16, zIndex: 12, px: 2, bgcolor: 'background.paper',
      border: '1px solid', borderColor: 'divider', borderRadius: 2, boxShadow: 3 }}><LoadingState compact label="Đang mở Trợ lý"/></Box>}>
      <AssistantWidget onClose={closeAssistant} anchor={header}/>
    </Suspense>}
  </Box>;
}
