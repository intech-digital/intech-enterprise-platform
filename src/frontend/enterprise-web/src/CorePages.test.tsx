import { afterEach, expect, test, vi } from 'vitest';
import { fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter, Routes, Route, useLocation } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { CoreGuard } from './CorePages';
import { coreApi, clearCsrf, CoreError } from './core-api';
afterEach(() => { vi.unstubAllGlobals(); clearCsrf(); });
test.each(['viewer', 'forced', 'expired'])('protected routes handle %s without trusting UI role input', async scenario => {
  vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify({ user: { role: 'viewer', mustChangePassword: scenario === 'forced' }, memberships: [] }), { status: scenario === 'expired' ? 401 : 200 })));
  render(<QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}><MemoryRouter initialEntries={['/users']}><Routes><Route element={<CoreGuard admin/>}><Route path="/users" element={<span>Restricted users</span>}/></Route><Route path="/login" element={<span>Login required</span>}/><Route path="/password" element={<span>Password required</span>}/></Routes></MemoryRouter></QueryClientProvider>);
  expect(await screen.findByText(scenario === 'viewer' ? 'Bạn không có quyền truy cập trang này.' : scenario === 'forced' ? 'Password required' : 'Login required')).toBeInTheDocument();
  expect(screen.queryByText('Restricted users')).not.toBeInTheDocument();
});
test('mutating client acquires CSRF, reports concurrency and hides raw provider content', async () => {
  const calls: string[] = []; vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => { calls.push(url); if (url.endsWith('/csrf')) return new Response(JSON.stringify({ token: 'synthetic-csrf-fixture' })); expect(Boolean((init?.headers as Record<string, string>)['X-CSRF-TOKEN'])).toBe(true); return new Response('private-provider-error', { status: 412 }); }));
  await expect(coreApi('/api/core/users/fixture', 'PUT', {}, 1)).rejects.toBeInstanceOf(CoreError);
  expect(calls).toEqual(['/api/auth/csrf', '/api/core/users/fixture']);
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
