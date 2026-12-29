import { Link as RouterLink } from 'react-router-dom';
import { Box, Button, Stack, Typography } from '@mui/material';
import LoadingState from '../LoadingState';
import { useSession } from '../session';
import { Card, ErrorState, LinkRow, PageHeader, StatusIndicator } from '../ui';
import { WorkspaceIcon } from '../WorkspaceIcon';
import { errorText, matchesModule } from './model';
import { useAccountDirectory, useAdminCatalog } from './queries';

type Item = { to: string; label: string; text: string; core?: boolean };
const settings: Record<string, Item[]> = {
  sales: [
    { to: '/sales/catalogs', label: 'Danh mục kinh doanh', text: 'Trạng thái, nguồn khách, sản phẩm và các danh mục dùng khi nhập cơ hội.' },
    { to: '/sales/settings/alerts', label: 'Ngưỡng cảnh báo', text: 'Số ngày chưa chăm sóc và các điều kiện cảnh báo.' },
    { to: '/sales/reports', label: 'Báo cáo định kỳ', text: 'Lịch gửi và người nhận báo cáo.' },
    { to: '/sales/targets', label: 'Chỉ tiêu doanh số', text: 'Chỉ tiêu theo nhân viên và kỳ.' },
    { to: '/sales/transfer', label: 'Xuất & nhập dữ liệu', text: 'Xuất dữ liệu kinh doanh và nhập từ tệp.', core: true },
  ],
  procurement: [
    { to: '/admin/procurement-projects', label: 'Quyền theo dự án', text: 'Người, vai trò và quyền trên từng dự án.' },
    { to: '/procurement/projects', label: 'Dự án & định mức', text: 'Thông tin dự án, danh mục vật tư và định mức. Nhập, xuất Excel tại từng dự án.' },
    { to: '/procurement/suppliers', label: 'Nhà cung cấp', text: 'Danh sách nhà cung cấp dùng khi so sánh giá.' },
    { to: '/procurement/signatures', label: 'Chữ ký', text: 'Ảnh chữ ký dùng trên chứng từ.' },
  ],
};
export default function ModulesPage() {
  const session = useSession().data;
  const catalog = useAdminCatalog();
  const users = useAccountDirectory();
  const core = session?.user.role === 'director' || session?.user.role === 'admin';
  return <Stack gap={2}>
    <PageHeader title="Cấu hình phân hệ">Cài đặt nghiệp vụ của từng phân hệ và cài đặt chung của ERP.</PageHeader>
    {catalog.isPending && <LoadingState label="Đang tải phân hệ"/>}
    {catalog.error && <ErrorState message={errorText(catalog.error)} retry={() => catalog.refetch()}/>}
    <Box sx={{ display: 'grid', gap: 2, alignItems: 'start', gridTemplateColumns: { xs: 'minmax(0,1fr)', lg: '1fr 1fr' } }}>
      {catalog.data?.modules.map(module => { const code = module.application.code; const allowed = session?.moduleAccess?.[code] === true; return <Card key={code} title={module.application.name}
        action={<StatusIndicator tone={module.active ? 'success' : 'neutral'}>{module.active ? 'Đang hoạt động' : 'Đang tắt'}</StatusIndicator>}>
        <Stack gap={2}>
          <Typography variant="body2" color="text.secondary">{users.data ? users.data.filter(user => matchesModule(user, code)).length + ' tài khoản có quyền vào. ' : ''}Phạm vi dữ liệu theo {module.scopes.join(', ').toLocaleLowerCase('vi')}.</Typography>
          {allowed && module.active ? (settings[code] ?? []).filter(item => !item.core || core).map(item => <Entry key={item.to} {...item}/>) : <Typography>Bạn chưa có quyền nghiệp vụ trong phân hệ này nên không mở được cài đặt.</Typography>}
          <Button component={RouterLink} to={'/admin/users?module=' + code} variant="outlined" sx={{ alignSelf: 'flex-start' }}>Xem người dùng</Button>
        </Stack></Card>; })}
      {catalog.data && <Card title="Dùng chung"><Stack gap={2}>
        <Entry to="/notifications/settings" label="Thông báo" text="Kênh nhận và chính sách thông báo theo công ty."/>
        {core && <Entry to="/admin/file-policy" label="Chính sách tệp" text="Dung lượng và định dạng tệp được tải lên."/>}
        {session?.administration?.backups && <Entry to="/admin/backups?tab=policy" label="Lịch sao lưu" text="Giờ chạy và thời gian lưu bản sao lưu."/>}
      </Stack></Card>}
    </Box>
  </Stack>;
}
const Entry = ({ to, label, text }: Item) => <Box sx={{ mx: -2, my: -.75 }}><LinkRow to={to}>
  <Box component="span" sx={{ flex: 1, minWidth: 0 }}><Typography component="span" display="block" fontWeight={600} color="primary">{label}</Typography><Typography component="span" display="block" variant="body2" color="text.secondary">{text}</Typography></Box>
  <WorkspaceIcon name="chevron" size={16}/></LinkRow></Box>;
