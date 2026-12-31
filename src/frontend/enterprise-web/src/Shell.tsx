import { lazy, Suspense, useRef, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { color, layout, PlainPage, ScopedPage, StatusIndicator, ToastProvider } from './ui';
import type { ErpApplication } from './core-api';
import { Link as RouterLink, Outlet, ScrollRestoration, useLocation, useNavigation } from 'react-router-dom';
import { Alert, Box, Button, Drawer, IconButton, Link, Menu, MenuItem, Stack, SvgIcon, Tooltip, Typography } from '@mui/material';
import LoadingState from './LoadingState';
import NotificationEntry from './notifications/NotificationEntry';
import { queryString, useSalesQuery } from './sales/api';
import SalesScope, { salesScopeSearch, supportsSalesScope } from './sales/SalesScope';
import { SessionLinks, useSession } from './session';
import { useProcurement, useWorkspace } from './procurement/api';
import { procurementMenu, procurementPage, procurementTarget, type ProcurementScreen } from './procurement/navigation';
import { quotationWorkspace } from './procurement/quotationWorkspace';
import { adminPages, visibleAdminPages } from './accounts/admin-navigation';
import { Sidebar, type SidebarLink, type SidebarSection } from './Sidebar';
import { WorkspaceIcon, type WorkspaceIconName } from './WorkspaceIcon';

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

const settingsTitles = [['/account', 'Hồ sơ của tôi'], ['/account/password', 'Đổi mật khẩu'], ['/admin', 'Tổng quan quản trị'], ...adminPages.map(page => [page.path, page.label]),
  ['/admin/departments', 'Phòng ban'], ['/admin/positions', 'Chức vụ'], ['/sales/transfer', 'Xuất & nhập dữ liệu'], ['/sales/catalogs', 'Danh mục kinh doanh'], ['/sales/settings/alerts', 'Ngưỡng cảnh báo'], ['/notifications/settings', 'Cài đặt thông báo']];
const routeTitles = [...sections.flatMap(([, links]) => links.map(([to, label]) => [to, label])), ...settingsTitles].sort((a, b) => b[0].length - a[0].length);
const demoProfiles = ['Demo', 'Test', 'Staging', 'Packaging'];
const sidebarPreference = 'intech.erp.sidebar.compact';
const applicationIcons: Record<string, WorkspaceIconName> = { sales: 'sales', data: 'data', settings: 'organization' };

/** Filters and record drawers keep the place in the list; another page starts where it was last left. */
const scrollKey = ({ pathname }: { pathname: string }) => pathname.replace(/^(\/sales\/(?:customers|opportunities|alerts))\/.+$/, '$1');

function readSidebarPreference() {
  try { return window.localStorage.getItem(sidebarPreference) === 'true'; }
  catch { return false; }
}

function OutlineIcon({ path }: { path: string }) {
  return <SvgIcon sx={{ width: 18, height: 18 }} viewBox="0 0 24 24"><path d={path} stroke="currentColor" strokeWidth="1.6" fill="none" strokeLinecap="round" strokeLinejoin="round"/></SvgIcon>;
}

function ModuleSwitcher({ applications, current }: { applications: ErpApplication[]; current: ErpApplication }) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  if (applications.length < 2) return <Typography component="span" variant="body2" color="text.secondary" noWrap>{current.name}</Typography>;
  return <>
    <Button size="small" color="inherit" aria-haspopup="menu" aria-expanded={Boolean(anchor)} aria-label={'Chuyển phân hệ, đang ở ' + current.name}
      onClick={event => setAnchor(event.currentTarget)} endIcon={<OutlineIcon path="m8 10 4 4 4-4"/>} sx={{ color: 'text.secondary', px: .75, whiteSpace: 'nowrap', '& .MuiButton-endIcon': { ml: .25 } }}>{current.name}</Button>
    <Menu open={Boolean(anchor)} anchorEl={anchor} onClose={() => setAnchor(null)} slotProps={{ list: { 'aria-label': 'Chuyển phân hệ' } }}>
      {applications.map(item => <MenuItem key={item.code} component={RouterLink} to={item.path} selected={item.code === current.code} onClick={() => setAnchor(null)} sx={{ gap: 1.25, minWidth: 250 }}>
        <WorkspaceIcon name={applicationIcons[item.icon] ?? 'data'}/>{item.name}</MenuItem>)}
    </Menu>
  </>;
}

export function Layout() {
  const session = useSession();
  const procurement = useWorkspace();
  const location = useLocation();
  const navigation = useNavigation();
  const changingPage = navigation.state !== 'idle' && navigation.location?.pathname !== location.pathname;
  const [mobileOpen, setMobileOpen] = useState(false);
  const [compactSidebar, setCompactSidebar] = useState(readSidebarPreference);
  const [assistantOwner, setAssistantOwner] = useState<string | null>(null);
  const assistantTrigger = useRef<HTMLButtonElement>(null);
  const header = useRef<HTMLElement>(null);
  const gate = location.pathname === '/login';
  const user = session.data?.user;
  const publicHome = location.pathname === '/' && !user;
  const admin = user?.role === 'admin' || user?.role === 'director';
  const salesPage = location.pathname === '/sales' || location.pathname.startsWith('/sales/');
  const procurementPath = location.pathname === '/procurement' || location.pathname.startsWith('/procurement/');
  const adminPath = location.pathname === '/admin' || location.pathname.startsWith('/admin/') || location.pathname === '/sales/transfer' && admin;
  const administration = session.data?.administration;
  const adminLinks = visibleAdminPages(administration);
  const canUseAdmin = adminPath && adminLinks.length > 0;
  const moduleAccess = session.data?.moduleAccess;
  const canUseSales = salesPage && moduleAccess?.sales === true && !(adminPath && adminLinks.length > 0);
  const canUseProcurement = procurementPath && moduleAccess?.procurement === true && !!procurement.data;
  const compatibilityPath = /^\/(?:sales|procurement)\/(?:employees|password)$/.test(location.pathname) || location.pathname === '/procurement/companies';
  const deniedModule = user && !user.mustChangePassword && !compatibilityPath &&
    ((salesPage && moduleAccess?.sales !== true) || (procurementPath && moduleAccess?.procurement !== true));
  const quoteWorkspace = canUseProcurement && Boolean(quotationWorkspace(location.pathname, location.search));
  const confirmQuoteLogout = quoteWorkspace ? () =>
    !document.querySelector('[data-quote-dirty], [data-quote-invalid-formula]') || window.confirm('Đăng xuất sẽ bỏ các thay đổi bảng so sánh chưa lưu. Tiếp tục?') : undefined;
  const hasSidebar = Boolean(user && !user.mustChangePassword && !gate && location.pathname !== '/');
  const procurementGroups = procurementMenu(procurement.data, administration?.users === true);
  const procurementParams = new URLSearchParams(location.search);
  const procurementActive = procurementPage(location.pathname, procurementParams);
  const approvalInbox = procurementActive?.id === 'ky-duyet';
  const showApprovalCount = canUseProcurement &&
    procurementGroups.some(group => group.items.some(item => 'id' in item && item.id === 'ky-duyet'));
  const pendingApprovals = useProcurement<{ count: number }>(showApprovalCount ? '/approval-inbox' : null).data?.count ?? 0;
  const waitingPapers = useProcurement<{ count: number }>(canUseProcurement && procurementGroups.some(group => group.items.some(item => 'id' in item && item.id === 'chung-tu'))
    ? '/supplier-orders/waiting' : null).data?.count ?? 0;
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
  const application = session.data?.applications?.find(item => canUseProcurement ? item.code === 'procurement' : canUseSales ? item.code === 'sales' : canUseAdmin && item.code === 'administration');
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

  function toggleSidebar() {
    const next = !compactSidebar;
    setCompactSidebar(next);
    try { window.localStorage.setItem(sidebarPreference, String(next)); }
    catch { /* Keep the current session usable when storage is unavailable. */ }
  }

  const isActive = (path: string, end = false) => location.pathname === path || (!end && location.pathname.startsWith(path + '/'));
  const home: SidebarLink = { id: '/', to: '/', label: 'Trang chủ ERP', icon: <WorkspaceIcon name="home"/>, active: isActive('/', true) };
  const applicationLinks: SidebarLink[] = (session.data?.applications ?? []).map(module => ({
    id: module.code, to: module.path, label: module.name, icon: <WorkspaceIcon name={applicationIcons[module.icon] ?? 'data'}/>,
    active: isActive(module.path),
  }));
  const coreLinks: SidebarLink[] = [];
  if (moduleAccess?.sales || procurement.data?.notificationsEnabled) coreLinks.push({
    id: '/notifications', to: '/notifications', label: 'Thông báo',
    icon: <OutlineIcon path="M6 9a6 6 0 0 1 12 0v7l2 2H4l2-2V9m4 12h4"/>, active: isActive('/notifications'),
  });

  const procurementLink = (item: ProcurementScreen): SidebarLink => ({
    id: item.id, to: procurementTarget(item, procurementParams), label: item.label, icon: <OutlineIcon path={item.icon}/>,
    active: item === procurementActive,
    badge: item.id === 'ky-duyet' && pendingApprovals ? { count: pendingApprovals, label: pendingApprovals + ' hồ sơ đến lượt ký' }
      : item.id === 'chung-tu' && waitingPapers ? { count: waitingPapers, label: waitingPapers + ' chứng từ chờ bạn xác nhận' } : undefined,
  });

  let navTitle = 'ERP';
  let navSubtitle: string | undefined;
  let navigationSections: SidebarSection[] = [
    { items: [home, ...applicationLinks] },
    ...(coreLinks.length ? [{ title: 'Cá nhân', items: coreLinks }] : []),
  ];
  if (canUseProcurement) {
    navTitle = 'QUẢN LÝ MUA HÀNG';
    navSubtitle = 'Định mức · Mua hàng · Thanh toán';
    navigationSections = [{ items: [home] }, ...procurementGroups.map(section => ({
      title: section.title, items: section.items.map(item => 'id' in item ? procurementLink(item) : {
        id: section.title + '/' + item.label, label: item.label, icon: <OutlineIcon path={item.icon}/>, children: item.children.map(procurementLink),
      }),
    }))];
  } else if (canUseSales) {
    navTitle = 'QUẢN LÝ KINH DOANH';
    navSubtitle = 'Khách hàng · Cơ hội · Chăm sóc';
    navigationSections = sections.map(([title, links], index) => ({
      title, compactIcon: index > 0 ? <OutlineIcon path={links[0][2]}/> : undefined,
      items: links.filter(([to]) => to !== '/sales/personnel-care' || admin).map(([to, label, path]) => ({
        id: to, label, icon: <OutlineIcon path={path}/>, to: supportsSalesScope(to) ? { pathname: to, search: scopeSearch } : to,
        active: isActive(to, to === '/sales' || to === '/'),
        badge: (to === '/sales/alerts' || to === '/sales/opportunities') && overdue.data?.total
          ? { count: overdue.data.total, label: overdue.data.total + ' cơ hội quá hạn hoặc chậm' } : undefined,
      })),
    }));
  } else if (canUseAdmin) {
    navTitle = 'Quản trị ERP';
    navigationSections = [{ title: 'Tổng quan', items: [home, {
      id: '/admin', to: '/admin', label: 'Tổng quan quản trị', icon: <WorkspaceIcon name="organization"/>, active: isActive('/admin', true),
    }] }, ...[...new Set(adminLinks.map(page => page.group))].map(title => {
      const pages = adminLinks.filter(page => page.group === title);
      return {
        title, compactIcon: <WorkspaceIcon name={pages[0].icon}/>,
        items: pages.map(page => ({
          id: page.path, to: page.path, label: page.label, icon: <WorkspaceIcon name={page.icon}/>, active: isActive(page.path),
        })),
      };
    })];
  }
  const sidebar = (compact: boolean) => <Sidebar title={navTitle} subtitle={navSubtitle} sections={navigationSections}
    compact={compact} onNavigate={() => setMobileOpen(false)} homeTo={canUseProcurement ? '/procurement' : undefined}
    footer={canUseProcurement ? '© Intech · Quản lý Mua hàng' : canUseSales ? '© Intech · Quản lý Kinh doanh' : undefined}/>;
  return <Box sx={{ minHeight: '100vh', display: 'grid', gridTemplateColumns: {
    xs: 'minmax(0,1fr)', md: hasSidebar ? (compactSidebar ? layout.sidebarCompact : layout.sidebar) + 'px' + ' minmax(0,1fr)' : 'minmax(0,1fr)',
  },
    ...(canUseProcurement && { '@media print': { display: 'block', '& > nav, & .erp-header, & .no-print, & button': { display: 'none' },
      '& main': { padding: 0 }, '& table': { fontSize: '10pt' }, '& thead': { display: 'table-header-group' }, '& img': { breakInside: 'avoid' } } }) }}>
    <Link href="#main-content" sx={{ position: 'absolute', left: -9999, '&:focus': { left: 12, top: 12, zIndex: 1500, bgcolor: 'white', p: 1 } }}>Đến nội dung chính</Link>
    {hasSidebar && <Box component="nav" id="erp-desktop-navigation" aria-label="Điều hướng chính" sx={{ display: { xs: 'none', md: 'block' }, height: '100dvh', position: 'sticky', top: 0, overflowY: 'auto', overflowX: 'hidden', bgcolor: color.nav, scrollbarWidth: 'thin', scrollbarColor: color.navLine + ' transparent' }}>{sidebar(compactSidebar)}</Box>}
    {hasSidebar && <Drawer open={mobileOpen} onClose={() => setMobileOpen(false)} sx={{ display: { md: 'none' } }}
      slotProps={{ paper: { component: 'nav', 'aria-label': 'Điều hướng chính', sx: { width: 'min(290px, 90vw)', bgcolor: color.nav } } }}>{sidebar(false)}</Drawer>}
    <Box sx={{ minWidth: 0, '--erp-sticky-top': approvalInbox || quoteWorkspace ? '0px' : layout.header + 'px',
      ...(approvalInbox && { display: { lg: 'flex' }, flexDirection: 'column', height: { lg: '100dvh' } }),
      ...(quoteWorkspace && { display: 'flex', flexDirection: 'column', height: '100dvh', '@media print': { display: 'block', height: 'auto' } }),
    }}>
      <Box component="header" className="erp-header" ref={header} sx={{ position: 'sticky', top: 0, bgcolor: 'background.paper', zIndex: 10, borderBottom: '1px solid', borderColor: 'divider', px: { xs: 1, sm: 2 } }}>
        <Stack direction="row" alignItems="center" gap={{ xs: .5, sm: 1 }} sx={{ minHeight: layout.header - 1 }}>
          {hasSidebar && <IconButton onClick={() => setMobileOpen(true)} aria-label="Mở điều hướng" sx={{ display: { md: 'none' } }}><OutlineIcon path="M4 6h16M4 12h16M4 18h16"/></IconButton>}
          {hasSidebar && <IconButton size="small" onClick={toggleSidebar}
            aria-label={compactSidebar ? 'Mở rộng thanh điều hướng' : 'Thu gọn thanh điều hướng'}
            title={compactSidebar ? 'Mở rộng thanh điều hướng' : 'Thu gọn thanh điều hướng'}
            aria-controls="erp-desktop-navigation" aria-expanded={!compactSidebar}
            sx={{ display: { xs: 'none', md: 'inline-flex' } }}>
            <OutlineIcon path={compactSidebar ? 'M3 5h18v14H3zM8 5v14m5-10 3 3-3 3' : 'M3 5h18v14H3zM8 5v14m8-10-3 3 3 3'}/>
          </IconButton>}
          {!hasSidebar ? <Link component={RouterLink} to="/" sx={{ display: 'inline-flex', alignItems: 'center', gap: 1.25, textDecoration: 'none', color: 'text.primary' }}>
            <Box component="img" src="/intech-logo.png" alt="INTECH Group" sx={{ width: { xs: 105, sm: 136 }, height: 'auto' }}/>
            <Typography component="span" variant="body2" fontWeight={700}>ERP</Typography>
          </Link> : <Stack component="nav" aria-label="Đường dẫn" direction="row" alignItems="center" gap={.75} sx={{ minWidth: 0, fontSize: 13.5, color: 'text.secondary', '& > *': { flex: 'none' } }}>
            <Link component={RouterLink} to="/" underline="hover" color="inherit" onClick={() => setMobileOpen(false)} sx={{ display: { xs: 'none', md: 'inline' } }}>Trang chủ</Link>
            <Box component="span" aria-hidden sx={{ display: { xs: 'none', md: 'inline' } }}>/</Box>
            {application && <Box component="span" sx={{ display: { xs: 'none', sm: 'inline-flex' }, alignItems: 'center', gap: .75 }}><ModuleSwitcher applications={session.data?.applications ?? []} current={application}/><span aria-hidden>/</span></Box>}
            <Box component="strong" color="text.primary" sx={{ flex: '0 1 auto !important', minWidth: 0, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{quoteWorkspace ? 'So sánh nhà cung cấp'
              : canUseProcurement ? procurementActive?.label || (location.pathname.startsWith('/procurement/proposals') ? 'Lập đề xuất' : 'Tổng quan') : active?.[1] || 'ERP'}</Box>
          </Stack>}
          <Stack direction="row" alignItems="center" justifyContent="flex-end" gap={{ xs: .25, sm: 1 }} sx={{ ml: 'auto', flex: 'none' }}>
            {profile && (!publicHome || demoProfiles.includes(profile)) && <Tooltip title={demoProfiles.includes(profile) ? profile + environmentSuffix : 'Môi trường ' + profile}>
              <Box component="span" sx={{ display: { xs: 'none', sm: 'inline-flex' } }}><StatusIndicator tone={profile === 'Production' ? 'success' : 'info'}>{profile}</StatusIndicator></Box></Tooltip>}
            {user && !user.mustChangePassword && (moduleAccess?.sales || procurement.data?.notificationsEnabled) && <NotificationEntry/>}
            {hasAssistant && <Button variant="outlined" aria-expanded={assistantOpen} aria-controls={assistantOpen ? 'intech-assistant' : undefined}
              onClick={event => toggleAssistant(event.currentTarget)} size="small" aria-label="Trợ lý" sx={{ gap: .75 }}>
              <OutlineIcon path="M4 5h16v11H9l-5 4zM9 10h6"/><Box component="span" sx={{ display: { xs: 'none', sm: 'inline' } }}>Trợ lý</Box>
            </Button>}
            {!gate && <SessionLinks beforeLogout={confirmQuoteLogout} roleName={roleName}/>}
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
        pt: location.pathname === '/' ? { xs: 2, md: 3 } : undefined, maxWidth: location.pathname === '/' ? 1360 : approvalInbox || quoteWorkspace ? 'none' : canUseProcurement ? 1920 : layout.content,
        width: '100%', mx: 'auto', minWidth: 0, ...(approvalInbox && {
          display: { lg: 'flex' }, flexDirection: 'column', flex: 1, minHeight: 0, overflowY: { lg: 'auto' },
        }), ...(quoteWorkspace && {
          display: 'flex', flexDirection: 'column', flex: 1, minHeight: 0,
          '@media print': { display: 'block' },
        }) }}>{deniedModule ? <Alert severity="error">Tài khoản chưa được cấp quyền vào phân hệ này.</Alert> : <ToastProvider>
          {canUseSales ? <ScopedPage scope={location.pathname !== '/sales' && supportsSalesScope(location.pathname) && <Box component="section" aria-label="Phạm vi kinh doanh" className="no-print" sx={{ minWidth: 0 }}>
            <SalesScope onlySales={location.pathname === '/sales/targets'}/></Box>}><Outlet/></ScopedPage> : <PlainPage><Outlet/></PlainPage>}</ToastProvider>}</Box>
    </Box>
    <ScrollRestoration getKey={scrollKey}/>
    {assistantOpen && <Suspense fallback={<Box sx={{ position: 'fixed', top: 76, right: 16, zIndex: 12, px: 2, bgcolor: 'background.paper',
      border: '1px solid', borderColor: 'divider', borderRadius: 2, boxShadow: 3 }}><LoadingState compact label="Đang mở Trợ lý"/></Box>}>
      <AssistantWidget onClose={closeAssistant} anchor={header}/>
    </Suspense>}
  </Box>;
}
