import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { createBrowserRouter, Navigate, RouterProvider } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { CssBaseline, ThemeProvider, Alert } from '@mui/material';
import { Layout, Home } from './App';
import { theme } from './theme';
import { CoreGuard } from './session';
import LoadingState from './LoadingState';
import './fonts.css';
import '@fontsource-variable/inter/wght.css';
const router = createBrowserRouter([{ element: <Layout/>, hydrateFallbackElement: <LoadingState label="Đang mở ERP"/>, errorElement: <Alert severity="error">Không tìm thấy trang hoặc không thể tải ứng dụng. Tải lại trang để thử lại.</Alert>, children: [
  { path: '/', element: <Home/> },
  { path: '/login', lazy: async () => ({ Component: (await import('./CorePages')).LoginPage }) },
  { path: '/password', lazy: async () => ({ Component: (await import('./CorePages')).PasswordPage }) },
  { element: <CoreGuard/>, children: [
    { path: '/procurement', lazy: async () => ({ Component: (await import('./procurement/Workspace')).default }), children: [
      { index: true, lazy: async () => ({ Component: (await import('./procurement/Dashboard')).default }) },
      { path: 'projects', lazy: async () => ({ Component: (await import('./procurement/Projects')).default }) },
      { path: 'proposals', lazy: async () => ({ Component: (await import('./procurement/Proposals')).default }) },
      { path: 'proposals/:id', lazy: async () => ({ Component: (await import('./procurement/Proposals')).ProposalPage }) },
      { path: 'approvals', lazy: async () => ({ Component: (await import('./procurement/Approvals')).default }) },
      { path: 'timeline', lazy: async () => ({ Component: (await import('./procurement/Timeline')).default }) },
      { path: 'documents', lazy: async () => ({ Component: (await import('./procurement/OrderDocuments')).default }) },
      { path: 'suppliers', lazy: async () => ({ Component: (await import('./procurement/Suppliers')).default }) },
      { path: 'inventory', lazy: async () => ({ Component: (await import('./procurement/Inventory')).default }) },
      { path: 'payments', lazy: async () => ({ Component: (await import('./procurement/Payments')).default }) },
      { path: 'reports', lazy: async () => ({ Component: (await import('./procurement/Reports')).default }) },
      { path: 'signatures', lazy: async () => ({ Component: (await import('./procurement/SignatureSettings')).default }) },
      { path: 'construction-report', lazy: async () => ({ Component: (await import('./procurement/ConstructionReport')).default }) },
      { path: 'companies', lazy: async () => {
        const { OrganizationPage } = await import('./CorePages');
        return { Component: () => <OrganizationPage procurement/> };
      } },
      { path: 'employees', lazy: async () => {
        const { UsersPage } = await import('./CorePages');
        return { Component: () => <UsersPage procurement/> };
      } },
      { path: 'password', lazy: async () => {
        const { PasswordPage } = await import('./CorePages');
        return { Component: () => <PasswordPage procurement/> };
      } },
    ] },
    { path:'/notifications',lazy:async()=>({Component:(await import('./notifications/Inbox')).default}) },
    { path:'/notifications/settings',lazy:async()=>({Component:(await import('./notifications/Settings')).default}) },
    { path:'/notifications/:id',lazy:async()=>({Component:(await import('./notifications/Inbox')).NotificationDetail}) },
    { path: '/profile', lazy: async () => ({ Component: (await import('./CorePages')).ProfilePage }) },
    { path: '/sales', lazy: async () => ({ Component: (await import('./sales/reporting/Dashboard')).default }) },
    { path: '/sales/customers', lazy: async () => ({ Component: (await import('./sales/customers/Customers')).default }), children: [
      { path: 'new', lazy: async () => { const m = await import('./sales/customers/Customers'); return { Component: () => <m.CustomerDrawer create/> }; } },
      { path: ':id', lazy: async () => ({ Component: (await import('./sales/customers/Customers')).CustomerDrawer }) },
    ] },
    { path: '/sales/opportunities', lazy: async () => ({ Component: (await import('./sales/opportunities/Opportunities')).default }), children: [
      { path: 'new', lazy: async () => { const m = await import('./sales/opportunities/Opportunities'); return { Component: () => <m.OpportunityDrawer create/> }; } },
      { path: ':id', lazy: async () => ({ Component: (await import('./sales/opportunities/Opportunities')).OpportunityDrawer }) },
    ] },
    { path: '/sales/drafts', element: <Navigate to="/sales/opportunities" replace/> },
    { path: '/sales/results', lazy: async () => ({ Component: (await import('./sales/reporting/SalesPerformance')).RevenuePage }) },
    { path: '/sales/salespeople', lazy: async () => ({ Component: (await import('./sales/reporting/SalesPerformance')).ActivityPage }) },
    { path:'/sales/reports',lazy:async()=>({Component:(await import('./sales/automation/Reports')).default}) },
    { path: '/sales/trends', lazy: async () => ({ Component: (await import('./sales/reporting/Trends')).default }) },
    { path: '/sales/targets', lazy: async () => ({ Component: (await import('./sales/reporting/Targets')).default }) },
    { path: '/sales/catalogs', lazy: async () => ({ Component: (await import('./sales/configuration/Configuration')).CatalogPage }) },
    { path: '/sales/history', lazy: async () => ({ Component: (await import('./sales/customers/CustomerHistoryPage')).default }) },
    { path: '/sales/legacy-reconciliation', element: <Navigate to="/sales" replace/> },
    { path: '/sales/alerts', lazy: async () => ({ Component: (await import('./sales/automation/Alerts')).default }), children: [
      { path: ':id', lazy: async () => { const { OpportunityDrawer } = await import('./sales/opportunities/Opportunities'); return { Component: () => <OpportunityDrawer returnTo="/sales/alerts"/> }; } },
    ] },
    { path: '/sales/assistant', lazy: async () => ({ Component: (await import('./sales/assistance/Assistant')).default }) },
    { path: '/sales/settings', lazy: async () => ({ Component: (await import('./sales/configuration/SalesSettings')).default }) },
    { path: '/sales/settings/alerts', lazy: async () => ({ Component: (await import('./sales/configuration/SalesSettings')).AlertSettings }) },
  ] },
  { element: <CoreGuard admin/>, children: [
    { path: '/sales/personnel-care', lazy: async () => ({ Component: (await import('./sales/assistance/Assistant')).PersonnelCare }) },
    { path: '/users', lazy: async () => ({ Component: (await import('./CorePages')).UsersPage }) },
    { path: '/organization', lazy: async () => ({ Component: (await import('./CorePages')).OrganizationPage }) },
    { path: '/audit', lazy: async () => ({ Component: (await import('./CorePages')).AuditPage }) },
    { path: '/settings', lazy: async () => ({ Component: (await import('./StoragePages')).SettingsPage }) },
    { path: '/files', lazy: async () => ({ Component: (await import('./StoragePages')).FilesPage }) },
    { path: '/sales/transfer', lazy: async () => ({ Component: (await import('./sales/configuration/Transfer')).default }) },
  ] },
] }]);
createRoot(document.getElementById('root')!).render(<StrictMode><ThemeProvider theme={theme}><CssBaseline/><QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { refetchOnWindowFocus: false } } })}><RouterProvider router={router}/></QueryClientProvider></ThemeProvider></StrictMode>);
