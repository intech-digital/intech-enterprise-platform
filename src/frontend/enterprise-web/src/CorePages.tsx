import { useState, type FormEvent } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Link as RouterLink, Navigate, useNavigate } from 'react-router-dom';
import { Alert, Button, Paper, Stack, TextField, Typography } from '@mui/material';
import { coreApi, clearCsrf, CoreError, type User } from './core-api';
import LoadingState from './LoadingState';
import { forgetKept } from './ui/preferences';
import { PageHeader, RecordFacts } from './procurement/shared';

export { CoreGuard, SessionLinks, useSession } from './session';
import { useSession } from './session';
import { roleLabels } from './accounts/model';
const errorText = (e: Error | null) => e instanceof CoreError ? e.message : 'Không thể xử lý yêu cầu. Vui lòng thử lại.';
export function LoginPage() {
  const [username, setUsername] = useState(''); const [password, setPassword] = useState(''); const cache = useQueryClient(); const navigate = useNavigate();
  const login = useMutation({ mutationFn: () => coreApi<User>('/api/auth/login', 'POST', { username, password }), onSuccess: async u => { setPassword(''); clearCsrf(); forgetKept(); await cache.cancelQueries(); cache.clear(); await cache.fetchQuery({ queryKey: ['session'], queryFn: () => coreApi('/api/auth/me') }); navigate(u.mustChangePassword ? '/account/password' : '/', { replace: true }); } });
  return <Paper variant="outlined" sx={{ p: { xs: 2.5, sm: 4 }, mt: { xs: 2, sm: 4 }, maxWidth: 440, mx: 'auto' }}><Stack component="form" spacing={3} onSubmit={(e: FormEvent) => { e.preventDefault(); login.mutate(); }}><Typography component="h1" variant="h4">Đăng nhập</Typography><Typography color="text.secondary">Sử dụng tài khoản INTECH của bạn để truy cập ERP.</Typography>
    <TextField label="Tên đăng nhập" autoComplete="username" required value={username} onChange={e => setUsername(e.target.value)} inputProps={{ maxLength: 80 }}/><TextField label="Mật khẩu" type="password" autoComplete="current-password" required value={password} onChange={e => setPassword(e.target.value)} inputProps={{ maxLength: 128 }}/>
    {login.isError && <Alert severity="error">{errorText(login.error)}</Alert>}<Button variant="contained" type="submit" loading={login.isPending}>Đăng nhập</Button></Stack></Paper>;
}
export function ProfilePage() {
  const s = useSession(); const u = s.data?.user;
  const profile = s.data?.profile;
  return <Stack spacing={2}>
    <PageHeader title="Hồ sơ của tôi" actions={<Button variant="outlined" component={RouterLink} to="/account/password">Đổi mật khẩu</Button>}/>
    {u && <Paper variant="outlined" sx={{ p: 2 }}>
      <RecordFacts fields={[[ 'Họ tên', u.displayName ], [ 'Tên đăng nhập', u.username ], [ 'Vai trò ERP', roleLabels[u.role] ?? u.role ],
        [ 'Mã nhân viên', profile?.employeeCode ], [ 'Email', profile?.email ], [ 'Số điện thoại', profile?.phone ], [ 'Chức vụ', profile?.position ]]}/>
    </Paper>}
  </Stack>;
}
export function PasswordPage() {
  const s = useSession(); const [oldPassword, setOld] = useState(''); const [password, setNew] = useState(''); const cache = useQueryClient(); const navigate = useNavigate();
  const [confirmation, confirm] = useState('');
  const mismatch = confirmation !== password;
  const change = useMutation({ mutationFn: () => coreApi('/api/auth/password', 'POST', { oldPassword, password }), onSuccess: () => { setOld(''); setNew(''); confirm(''); clearCsrf(); cache.clear(); navigate('/login'); } });
  if (s.isPending) return <LoadingState label="Đang tải phiên"/>;
  if (!s.data) return <Navigate to="/login" replace/>;
  return <Paper variant="outlined" sx={{ p: 3, maxWidth: 520, mx: 'auto' }}>
    <Stack component="form" spacing={2.5} onSubmit={event => { event.preventDefault(); if (!mismatch && !change.isPending) change.mutate(); }}>
      <Typography variant="h4" component="h1">Đổi mật khẩu</Typography>
      {s.data.user.mustChangePassword && <Alert severity="warning">Bạn cần đổi mật khẩu ban đầu trước khi tiếp tục.</Alert>}
      <TextField required label="Mật khẩu hiện tại" type="password" autoComplete="current-password" value={oldPassword} onChange={e => setOld(e.target.value)}/>
      <TextField required label="Mật khẩu mới" type="password" autoComplete="new-password" helperText="Từ 12 đến 128 ký tự. Sau khi đổi, đăng nhập lại."
        slotProps={{ htmlInput: { minLength: 12, maxLength: 128 } }} value={password} onChange={e => setNew(e.target.value)}/>
      <TextField required label="Nhập lại mật khẩu mới" type="password" autoComplete="new-password"
        error={Boolean(confirmation && mismatch)} helperText={confirmation && mismatch ? 'Hai mật khẩu mới phải giống nhau.' : undefined}
        value={confirmation} onChange={event => confirm(event.target.value)} slotProps={{ htmlInput: { maxLength: 128 } }}/>
      {change.isError && <Alert severity="error">{errorText(change.error)}</Alert>}
      <Button type="submit" variant="contained" loading={change.isPending} disabled={mismatch}>Lưu mật khẩu mới</Button>
      {!s.data.user.mustChangePassword && <Button component={RouterLink} to="/account">Hủy</Button>}
    </Stack>
  </Paper>;
}
