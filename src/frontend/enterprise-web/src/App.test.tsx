import { render, screen } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, expect, test, vi } from 'vitest';
import { Home } from './App';
import { ApiError, getHealth } from './api';
afterEach(() => vi.unstubAllGlobals());
const showHome = () => render(<MemoryRouter><QueryClientProvider client={new QueryClient()}><Home/></QueryClientProvider></MemoryRouter>);

test('offers sign-in before the server confirms modules without requesting infrastructure status', async () => {
  const fetch = vi.fn(async () => new Response('{}', { status: 401 }));
  vi.stubGlobal('fetch', fetch);
  showHome();
  expect(await screen.findByRole('heading', { level: 1 })).toHaveTextContent('Không gian làm việc INTECH');
  expect(screen.getByRole('link', { name: 'Đăng nhập vào ERP' })).toHaveAttribute('href', '/login');
  expect(screen.queryByRole('link', { name: /Quản lý kinh doanh/ })).not.toBeInTheDocument();
  expect(fetch).toHaveBeenCalledTimes(1);
  expect(fetch).toHaveBeenCalledWith('/api/auth/me', expect.any(Object));
});
test.each([[true, false], [false, true], [true, true], [false, false]])(
  'uses the signed-in session to show sales %s and procurement %s', async (sales, procurement) => {
    const fetch = vi.fn(async () => Response.json({ user: { displayName: 'Test', mustChangePassword: false },
      memberships: [], moduleAccess: { sales, procurement } }));
    vi.stubGlobal('fetch', fetch);
    showHome();
    await screen.findByText('Xin chào, Test. Chọn phân hệ để bắt đầu công việc.');
    expect(screen.queryByRole('link', { name: /Quản lý kinh doanh/ }) !== null).toBe(sales);
    expect(screen.queryByRole('link', { name: /Kiểm soát mua hàng/ }) !== null).toBe(procurement);
    expect(fetch).toHaveBeenCalledTimes(1);
  });
test('shows safe error without rendering provider response', async () => {
  vi.stubGlobal('fetch', vi.fn(async () => new Response('private-provider-detail', { status: 500 })));
  await expect(getHealth('/health/live')).rejects.toBeInstanceOf(ApiError);
  showHome();
  expect(await screen.findByRole('alert')).toHaveTextContent('Chưa xác minh được phiên đăng nhập');
  expect(screen.queryByText('private-provider-detail')).not.toBeInTheDocument();
});
