import {clearNotificationClient} from './notifications/pwa';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link as RouterLink, Navigate, Outlet, useNavigate } from 'react-router-dom';
import { useState } from 'react';
import { Alert, Avatar, Box, Button, Menu, MenuItem, SvgIcon, Typography } from '@mui/material';
import { coreApi, clearCsrf, CoreError, type AdministrationAccess, type Session } from './core-api';
import LoadingState from './LoadingState';
import { forgetKept } from './ui/preferences';
export const useSession = () => useQuery({ queryKey: ['session'], queryFn: async () => {
  try { return await coreApi<Session>('/api/auth/me'); }
  catch (error) {
    if (error instanceof CoreError && error.status === 401) return null;
    throw error;
  }
}, retry: false, staleTime: 0, refetchOnWindowFocus: true });
export function SessionLinks({ beforeLogout, roleName }: { beforeLogout?: () => boolean; roleName?: string | null } = {}) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const close = () => setAnchor(null);
  const session = useSession(); const cache = useQueryClient(); const navigate = useNavigate();
  const cleared = () => { clearCsrf(); forgetKept(); cache.clear(); navigate('/login'); };
  const logout = useMutation({ mutationFn: async () => { await clearNotificationClient(); return coreApi('/api/auth/logout', 'POST'); }, onSuccess: cleared, onError: e => { if (e instanceof CoreError && e.status === 401) cleared(); } });
  const name = session.data?.user.displayName ?? '';
  const initials = name.trim().split(/\s+/).slice(-2).map(word => word[0]).join('').toLocaleUpperCase('vi');
  if (!session.data) return <Button color="inherit" component={RouterLink} to="/login">Đăng nhập</Button>;
  return <>
    <Button color="inherit" aria-haspopup="menu" aria-expanded={Boolean(anchor)} onClick={event => setAnchor(event.currentTarget)}
      sx={{ px: .75, gap: 1, textAlign: 'left', minWidth: 0 }}>
      <Avatar aria-hidden sx={{ width: 30, height: 30, fontSize: 12, fontWeight: 700, bgcolor: 'primary.main' }}>{initials}</Avatar>
      <Box component="span" sx={{ display: { xs: 'none', lg: 'block' }, maxWidth: 180, minWidth: 0 }}>
        <Typography component="span" display="block" noWrap sx={{ fontSize: 13, fontWeight: 600, lineHeight: 1.3 }}>{name}</Typography>
        {roleName && <Typography component="span" display="block" noWrap sx={{ fontSize: 11.5, lineHeight: 1.3, color: 'text.secondary' }}>{roleName}</Typography>}
      </Box>
      <Box component="span" sx={{ position: 'absolute', width: 1, height: 1, overflow: 'hidden', clipPath: 'inset(50%)', display: { lg: 'none' } }}>{name}</Box>
      <SvgIcon aria-hidden sx={{ width: 16, height: 16, display: { xs: 'none', sm: 'block' } }} viewBox="0 0 24 24"><path d="m7 10 5 5 5-5" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"/></SvgIcon>
    </Button>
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
