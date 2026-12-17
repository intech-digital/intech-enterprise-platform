import { useQuery } from '@tanstack/react-query';
import { Alert, Box, Button, LinearProgress, Paper, Stack, Typography } from '@mui/material';
import { getHealth } from './api';
export { Layout } from './Shell';

export function Home() {
  const live = useQuery({ queryKey: ['health', 'live'], queryFn: ({ signal }) => getHealth('/health/live', signal), retry: false, refetchInterval: 30000 });
  const ready = useQuery({ queryKey: ['health', 'ready'], queryFn: ({ signal }) => getHealth('/health/ready', signal), retry: false, refetchInterval: 30000 });
  return <Stack spacing={4}>
    <Box>
      <Typography variant="h3" component="h1" sx={{ fontSize: { xs: 32, md: 46 }, mt: 1 }}>Nền tảng cho bước tiếp theo.</Typography>
      <Typography color="text.secondary" sx={{ mt: 2, maxWidth: 620, lineHeight: 1.8 }}>Không gian phát triển độc lập của INTECH. Theo dõi trạng thái dịch vụ trước khi triển khai các phân hệ nghiệp vụ.</Typography></Box>
    <Paper variant="outlined" sx={{ p: { xs: 2, md: 3 } }}>
      <Stack direction="row" alignItems="center" justifyContent="space-between" mb={2}><Typography variant="h6" component="h2">Kết nối hệ thống</Typography><Button onClick={() => { void live.refetch(); void ready.refetch(); }}>Kiểm tra lại</Button></Stack>
      {(live.isPending || ready.isPending) && <LinearProgress aria-label="Đang kiểm tra kết nối"/>}
      {(live.isError || ready.isError) && <Alert severity="error" sx={{ mt: 2 }}>Không thể kết nối API. Kiểm tra dịch vụ Local và thử lại.</Alert>}
      <Stack component="dl" spacing={2} sx={{ m: 0, mt: 2 }}>
        {[['API', live.data?.status === 'Healthy' ? 'Đang hoạt động' : live.data ? 'Chưa sẵn sàng' : 'Chưa có kết quả'], ['PostgreSQL', ready.data?.postgres ?? 'Chưa có kết quả'], ['Redis', ready.data?.redis ?? 'Chưa có kết quả']].map(([label, value]) => <Box key={label} sx={{ display: 'flex', justifyContent: 'space-between', gap: 2 }}><Typography component="dt">{label}</Typography><Typography component="dd" sx={{ m: 0, overflowWrap: 'anywhere' }}>{value}</Typography></Box>)}
      </Stack>
      {ready.data?.status === 'Unhealthy' && <Alert severity="warning" sx={{ mt: 3 }}>Hạ tầng chưa sẵn sàng. Kết quả bên trên được đọc từ API thực tế.</Alert>}
    </Paper>
    <Box><Typography variant="h6" component="h2">Phạm vi hiện tại</Typography><Typography color="text.secondary" sx={{ mt: 1, lineHeight: 1.8 }}>Core Platform cung cấp đăng nhập, tài khoản, tổ chức và nhật ký kiểm toán. Sales có khách hàng, cơ hội, báo giá, chăm sóc và chỉ tiêu. Mở mục Tổng quan sau khi đăng nhập để làm việc với dữ liệu trong phạm vi được cấp.</Typography></Box>
    <Typography variant="caption" color="text.secondary">Môi trường Local · Không kết nối hệ thống Production</Typography>
  </Stack>;
}
