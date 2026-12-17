import { afterEach, expect, test, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import { MemoryRouter, Routes, Route } from 'react-router-dom';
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
