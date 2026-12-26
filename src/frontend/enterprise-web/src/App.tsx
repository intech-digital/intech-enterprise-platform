import { Alert, Box, Button, ButtonBase, Paper, Stack, Typography } from '@mui/material';
import { Link as RouterLink } from 'react-router-dom';
import { CoreError } from './core-api';
import { useSession } from './session';
import { WorkspaceIcon } from './WorkspaceIcon';
export { Layout } from './Shell';

const modules = [
  { title: 'Quản lý kinh doanh', description: 'Theo dõi khách hàng, cơ hội, chăm sóc và kết quả kinh doanh.', to: '/sales', icon: 'sales' },
] as const;

export function Home() {
  const session = useSession();
  const access = session.data?.moduleAccess;
  const availableModules = [
    ...(access?.sales ? modules : []),
    ...(access?.procurement ? [{ title: 'Kiểm soát mua hàng', description: 'Công trình, định mức, đề xuất, giao nhận và công nợ.', to: '/procurement', icon: 'data' as const }] : []),
  ];
  const user = session.data?.user;
  const destination = user?.mustChangePassword ? '/password' : '/login';
  const sessionUnavailable = session.isError && !(session.error instanceof CoreError && session.error.status === 401);

  return <Stack spacing={{ xs: 3, sm: 4 }} sx={{ maxWidth: 1200, mx: 'auto' }}>
    <Paper component="section" aria-labelledby="workspace-title" elevation={0} sx={{
      position: 'relative', overflow: 'hidden', isolation: 'isolate', color: '#fff',
      background: 'linear-gradient(115deg, #102b33 0%, #10433f 65%, #12554d 100%)',
      borderRadius: 3, p: { xs: 3, sm: 5, lg: 7 },
      '&::after': {
        content: '""', position: 'absolute', zIndex: -1, width: 'min(55%, 520px)', aspectRatio: '1',
        right: '-6%', top: '-36%', borderRadius: '28%', transform: 'rotate(32deg)',
        border: '1px solid rgba(155,237,216,.25)', boxShadow: '0 0 0 32px rgba(155,237,216,.07), 0 0 0 65px rgba(155,237,216,.05)',
        pointerEvents: 'none',
      },
    }}>
      <Typography id="workspace-title" component="h1" sx={{ fontWeight: 800, fontSize: { xs: '2.2rem', sm: '3rem', lg: '3.75rem' }, lineHeight: 1.13, letterSpacing: '-.045em' }}>
        Không gian làm việc INTECH
      </Typography>
      <Typography sx={{ color: '#d5eae5', mt: 1.75, maxWidth: 560, lineHeight: 1.65 }}>
        {user ? `Xin chào, ${user.displayName}. Chọn phân hệ để bắt đầu công việc.` : 'Đăng nhập bằng tài khoản INTECH để truy cập các phân hệ nghiệp vụ của bạn.'}
      </Typography>
      {(!user || user.mustChangePassword) && <Button component={RouterLink} to={destination} variant="contained" endIcon={<WorkspaceIcon name="arrow"/>} sx={{
        mt: 3, px: 2.25, bgcolor: '#d5f5e8', color: '#123b34', '&:hover': { bgcolor: '#fff' },
      }}>{user ? 'Đổi mật khẩu' : 'Đăng nhập vào ERP'}</Button>}
    </Paper>
    {sessionUnavailable && <Alert severity="warning" action={<Button color="inherit" onClick={() => { void session.refetch(); }}>Thử lại</Button>}>
      Chưa xác minh được phiên đăng nhập. Bạn có thể thử lại hoặc đăng nhập lại.
    </Alert>}
    {user && !user.mustChangePassword && <Box component="section" aria-labelledby="modules-title">
      <Typography id="modules-title" component="h2" variant="h5" mb={1.5}>Phân hệ nghiệp vụ</Typography>
      {availableModules.length === 0 && <Alert severity="info">Tài khoản chưa được cấp quyền vào phân hệ nghiệp vụ.</Alert>}
      <Box sx={{ display: 'grid', gridTemplateColumns: { xs: 'minmax(0, 1fr)', sm: 'repeat(auto-fill, minmax(295px, 1fr))' }, gap: 2 }}>
        {availableModules.map(module => <ButtonBase key={module.to} component={RouterLink} to={user?.mustChangePassword ? destination : module.to}
          sx={{ display: 'block', textAlign: 'left', borderRadius: 2, '&.Mui-focusVisible': { outline: '2px solid', outlineColor: 'primary.main', outlineOffset: 3 },
            '&:hover .module-card': { borderColor: 'primary.main', bgcolor: '#f6fbf9' } }}>
          <Paper className="module-card" variant="outlined" sx={{ p: { xs: 2, sm: 2.5 }, height: '100%', borderRadius: 2 }}>
            <Stack direction="row" gap={1.5} alignItems="flex-start">
              <Box sx={{ p: 1.1, display: 'flex', borderRadius: 1.5, bgcolor: 'primary.light', color: 'primary.dark' }}><WorkspaceIcon name={module.icon}/></Box>
              <Box sx={{ flex: 1 }}>
                <Typography component="h3" variant="h6">{module.title}</Typography>
                <Typography color="text.secondary" variant="body2" mt={.5}>{module.description}</Typography>
              </Box>
              <Box sx={{ mt: .4, color: 'primary.main' }}><WorkspaceIcon name="chevron"/></Box>
            </Stack>
          </Paper>
        </ButtonBase>)}
      </Box>
    </Box>}
  </Stack>;
}
