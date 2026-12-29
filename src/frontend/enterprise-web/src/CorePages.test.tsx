import { afterEach, expect, test, vi } from 'vitest';
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { createMemoryRouter, MemoryRouter, RouterProvider, Routes, Route, useLocation } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { CoreGuard } from './CorePages';
import { coreApi, clearCsrf, CoreError } from './core-api';
import UsersPage from './accounts/UsersPage';
import AccountPage from './accounts/AccountPage';
afterEach(() => { vi.unstubAllGlobals(); clearCsrf(); });
test.each(['viewer', 'forced', 'expired'])('protected routes handle %s without trusting UI role input', async scenario => {
  vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify({ user: { role: 'viewer', mustChangePassword: scenario === 'forced' }, memberships: [] }), { status: scenario === 'expired' ? 401 : 200 })));
  render(<QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}><MemoryRouter initialEntries={['/users']}><Routes><Route element={<CoreGuard admin/>}><Route path="/users" element={<span>Restricted users</span>}/></Route><Route path="/login" element={<span>Login required</span>}/><Route path="/account/password" element={<span>Password required</span>}/></Routes></MemoryRouter></QueryClientProvider>);
  expect(await screen.findByText(scenario === 'viewer' ? 'Bạn không có quyền truy cập trang này.' : scenario === 'forced' ? 'Password required' : 'Login required')).toBeInTheDocument();
  expect(screen.queryByText('Restricted users')).not.toBeInTheDocument();
});
test('mutating client acquires CSRF, reports concurrency and hides raw provider content', async () => {
  const calls: string[] = []; vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => { calls.push(url); if (url.endsWith('/csrf')) return new Response(JSON.stringify({ token: 'synthetic-csrf-fixture' })); expect(Boolean((init?.headers as Record<string, string>)['X-CSRF-TOKEN'])).toBe(true); return new Response('private-provider-error', { status: 412 }); }));
  await expect(coreApi('/api/core/users/fixture', 'PUT', {}, 1)).rejects.toBeInstanceOf(CoreError);
  expect(calls).toEqual(['/api/auth/csrf', '/api/core/users/fixture']);
});

test('an authoritative 401 closes administration after a previously valid session', async () => {
  let revoked = false;
  const client = new QueryClient();
  vi.stubGlobal('fetch', vi.fn(async () => revoked ? Response.json({}, { status: 401 })
    : Response.json({ user: { role: 'admin' }, memberships: [], administration: { users: true } })));
  render(<QueryClientProvider client={client}><MemoryRouter initialEntries={['/admin/users']}><Routes>
    <Route element={<CoreGuard capability="users"/>}><Route path="/admin/users" element={<span>Protected directory</span>}/></Route>
    <Route path="/login" element={<span>Login required</span>}/>
  </Routes></MemoryRouter></QueryClientProvider>);
  expect(await screen.findByText('Protected directory')).toBeInTheDocument();
  revoked = true;
  await act(() => client.refetchQueries({ queryKey: ['session'] }));
  expect(await screen.findByText('Login required')).toBeInTheDocument();
  expect(screen.queryByText('Protected directory')).not.toBeInTheDocument();
});

test.each(['unavailable', 'network'])('session %s preserves the protected URL and only recovers after authoritative verification', async scenario => {
  let recovered = false;
  vi.stubGlobal('fetch', vi.fn(async () => {
    if (!recovered) { if (scenario === 'network') throw new TypeError('synthetic-private-provider'); return new Response('synthetic-private-provider', { status: 503 }); }
    return new Response(JSON.stringify({ user: { role: 'director', mustChangePassword: false }, memberships: [] }));
  }));
  function Location() { return <output data-testid="location">{useLocation().pathname}</output>; }
  render(<QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}><MemoryRouter initialEntries={['/users']}><Location/><Routes><Route element={<CoreGuard admin/>}><Route path="/users" element={<span>Verified protected users</span>}/></Route><Route path="/login" element={<span>Login required</span>}/></Routes></MemoryRouter></QueryClientProvider>);
  const retry = await screen.findByRole('button', { name: 'Thử lại phiên' });
  expect(screen.getByTestId('location')).toHaveTextContent('/users');
  expect(screen.queryByText('Verified protected users')).not.toBeInTheDocument();
  expect(screen.queryByText('Login required')).not.toBeInTheDocument();
  expect(screen.queryByText('synthetic-private-provider')).not.toBeInTheDocument();
  recovered = true; fireEvent.click(retry);
  expect(await screen.findByText('Verified protected users')).toBeInTheDocument();
  expect(screen.getByTestId('location')).toHaveTextContent('/users');
});

test('account directory includes dual-module users in module filters and returns to the same page after leaving a draft', async () => {
  vi.stubGlobal('scrollTo', vi.fn());
  const records = Array.from({ length: 29 }, (_, index) => ({ id: `fixture-${index}`, username: `user-${index}`, displayName: `Synthetic user ${index}`,
    role: 'viewer', active: true, mustChangePassword: false, version: 1, canEdit: true, locked: false, hasCredential: true,
    employeeCode: `ID-${index}`, position: null, sales: true, procurement: index % 2 === 0, salesRole: 'sale', procurementRole: null,
    linkedSales: false, linkedProcurement: false, memberships: [] }));
  vi.stubGlobal('fetch', vi.fn(async (path: string) => {
    if (path === '/api/auth/me') return Response.json({ user: { id: 'admin', role: 'director' }, memberships: [] });
    if (path === '/api/core/account-directory') return Response.json(records);
    if (path === '/api/core/account-directory/options') return Response.json({ coreRoles: ['viewer', 'director'], salesRoles: ['viewer', 'sale'] });
    if (path.endsWith('/account-details')) return Response.json({ user: records[25], canEdit: true, memberships: [], sales: null, locked: false, links: [], events: [] });
    if (path.endsWith('/affiliations') || path.endsWith('/procurement-roles')) return Response.json({ version: 1, editable: false, items: [] });
    if (path.endsWith('/procurement-access') || path === '/api/core/project-access') return Response.json({ enrolled: false, revoked: false, projects: [], permissions: [] });
    return Response.json([]);
  }));
  const router = createMemoryRouter([{ path: '/admin/users', element: <UsersPage/> }, { path: '/admin/users/:id', element: <AccountPage/> }], { initialEntries: ['/admin/users?username=user-28'] });
  render(<QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}><RouterProvider router={router}/></QueryClientProvider>);
  expect(await screen.findByText('1 / 29 tài khoản')).toBeInTheDocument();
  fireEvent.click(screen.getByRole('button', { name: 'Xóa tất cả bộ lọc' }));
  fireEvent.click(screen.getByRole('button', { name: /^Mua hàng\s*15/ }));
  expect(screen.getByText('15 / 29 tài khoản')).toBeInTheDocument();
  fireEvent.click(screen.getByRole('button', { name: /^Tổng tài khoản\s*29/ }));
  fireEvent.click(screen.getByRole('button', { name: 'Trang sau' }));
  fireEvent.click(screen.getByRole('link', { name: 'Phân quyền user-25' }));
  fireEvent.click(await screen.findByRole('tab', { name: 'Hồ sơ & tổ chức' }));
  expect(screen.queryByRole('button', { name: 'Lưu thay đổi' })).not.toBeInTheDocument();
  fireEvent.change(await screen.findByLabelText(/Họ tên hiển thị/), { target: { value: 'Draft name' } });
  expect(screen.getByRole('button', { name: 'Lưu thay đổi' })).toBeEnabled();
  fireEvent.click(screen.getByRole('button', { name: 'Về danh sách' }));
  fireEvent.click(within(await screen.findByRole('dialog', { name: 'Bỏ thay đổi chưa lưu?' })).getByRole('button', { name: 'Bỏ thay đổi' }));
  await waitFor(() => expect(screen.getByRole('link', { name: 'Phân quyền user-25' })).toBeVisible());
  expect(screen.getByRole('button', { name: 'Trang sau' })).toBeDisabled();
}, 18000);

test('saved links to the previous account drawer open the matching section', async () => {
  vi.stubGlobal('fetch', vi.fn(async (path: string) => path === '/api/auth/me' ? Response.json({ user: { id: 'admin', role: 'director' }, memberships: [] }) : Response.json([])));
  const router = createMemoryRouter([{ path: '/admin/users', element: <UsersPage/> }, { path: '/admin/users/:id', element: <span>Account workspace</span> }], { initialEntries: ['/admin/users?account=fixture-1&section=legacy&role=sale'] });
  render(<QueryClientProvider client={new QueryClient()}><RouterProvider router={router}/></QueryClientProvider>);
  expect(await screen.findByText('Account workspace')).toBeInTheDocument();
  expect(router.state.location.pathname + router.state.location.search).toBe('/admin/users/fixture-1?section=history&role=sale');
});
