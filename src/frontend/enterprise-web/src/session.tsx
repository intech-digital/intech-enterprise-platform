import {clearNotificationClient} from './notifications/pwa';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link as RouterLink, Navigate, Outlet, useNavigate } from 'react-router-dom';
import { useState } from 'react';
import { Alert, Button, Menu, MenuItem } from '@mui/material';
import { coreApi, clearCsrf, CoreError, type AdministrationAccess, type Session } from './core-api';
import LoadingState from './LoadingState';
export const useSession = () => useQuery({ queryKey: ['session'], queryFn: async () => {
  try { return await coreApi<Session>('/api/auth/me'); }
  catch (error) {
    if (error instanceof CoreError && error.status === 401) return null;
    throw error;
  }
}, retry: false, staleTime: 0, refetchOnWindowFocus: true });
export function SessionLinks({ beforeLogout }: { beforeLogout?: () => boolean } = {}) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const close = () => setAnchor(null);
  const session = useSession(); const cache = useQueryClient(); const navigate = useNavigate();
  const cleared = () => { clearCsrf(); cache.clear(); navigate('/login'); };
  const logout = useMutation({ mutationFn: async () => { await clearNotificationClient(); return coreApi('/api/auth/logout', 'POST'); }, onSuccess: cleared, onError: e => { if (e instanceof CoreError && e.status === 401) cleared(); } });
  if (!session.data) return <Button color="inherit" component={RouterLink} to="/login">Đăng nhập</Button>;
  return <>
    <Button color="inherit" aria-haspopup="menu" aria-expanded={Boolean(anchor)} onClick={event => setAnchor(event.currentTarget)}
      endIcon={<span aria-hidden="true">⌄</span>}>{session.data.user.displayName}</Button>
    <Menu open={Boolean(anchor)} anchorEl={anchor} onClose={close} anchorOrigin={{ vertical: 'bottom', horizontal: 'right' }}
      transformOrigin={{ vertical: 'top', horizontal: 'right' }} slotProps={{ list: { 'aria-label': 'Tài khoản' } }}>
      {!session.data.user.mustChangePassword && <MenuItem component={RouterLink} to="/account" onClick={close}>Hồ sơ của tôi</MenuItem>}
      <MenuItem component={RouterLink} to="/account/password" onClick={close}>Đổi mật khẩu</MenuItem>
      <MenuItem divider disabled={logout.isPending} onClick={() => { close(); if (beforeLogout?.() !== false) logout.mutate(); }}>Đăng xuất</MenuItem>
    </Menu>
    {logout.isError && <Alert severity="error">{errorText(logout.error)}</Alert>}
  </>;
}
export function CoreGuard({ admin = false, capability }: { admin?: boolean; capability?: keyof AdministrationAccess | 'any' }) {
  const s = useSession();
  if (s.isPending) return <LoadingState label="Đang tải phiên"/>;
  if (!s.data && s.error && !(s.error instanceof CoreError && s.error.status === 401))
    return <Alert severity="error" action={<Button color="inherit" onClick={() => { void s.refetch(); }}>Thử lại phiên</Button>}>Chưa xác minh được phiên đăng nhập. Kiểm tra kết nối và thử lại.</Alert>;
  if (!s.data) return <Navigate to="/login" replace/>;
  if (s.data.user.mustChangePassword) return <Navigate to="/account/password" replace/>;
  if (admin && !['director', 'admin'].includes(s.data.user.role)) return <Alert severity="error">Bạn không có quyền truy cập trang này.</Alert>;
  const access = s.data.administration;
  if (capability && !(capability === 'any' ? Object.values(access ?? {}).some(Boolean) : access?.[capability]))
    return <Alert severity="error">Bạn không có quyền truy cập trang này.</Alert>;
  return <Outlet/>;
}
const errorText = (e: Error | null) => e instanceof CoreError ? e.message : 'Request failed';
