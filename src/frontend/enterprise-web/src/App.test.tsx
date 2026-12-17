import { render, screen } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { afterEach, expect, test, vi } from 'vitest';
import { Home } from './App';
import { ApiError, getHealth } from './api';
afterEach(() => vi.unstubAllGlobals());
test('shows actual dependency health, including unconfigured database', async () => {
  vi.stubGlobal('fetch', vi.fn(async (url: string) => new Response(JSON.stringify(url.endsWith('live') ? { status: 'Healthy' } : { status: 'Unhealthy', postgres: 'NotConfigured', redis: 'Disabled' }), { status: url.endsWith('live') ? 200 : 503 })));
  render(<QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}><Home/></QueryClientProvider>);
  expect(await screen.findByText('NotConfigured')).toBeInTheDocument();
  expect(await screen.findByText('Đang hoạt động')).toBeInTheDocument();
  expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Nền tảng');
});
test('shows safe error without rendering provider response', async () => {
  vi.stubGlobal('fetch', vi.fn(async () => new Response('private-provider-detail', { status: 500 })));
  await expect(getHealth('/health/live')).rejects.toBeInstanceOf(ApiError);
  render(<QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}><Home/></QueryClientProvider>);
  expect(await screen.findByRole('alert')).toHaveTextContent('Không thể kết nối API');
  expect(screen.queryByText('private-provider-detail')).not.toBeInTheDocument();
});
