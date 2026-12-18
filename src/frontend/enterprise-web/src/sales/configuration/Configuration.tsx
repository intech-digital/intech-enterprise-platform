import { Link as RouterLink } from 'react-router-dom';
import { Alert, Box, Button, Chip, Stack, Typography } from '@mui/material';
import { useCapabilities, useCatalogs } from '../api';
import { DataTable, Heading, Panel, QueryState, sourceLabels, useNames } from '../shared';

export function CatalogPage() {
  const query = useCatalogs(); const caps = useCapabilities(); const names = useNames();
  const groups: [string, string[] | undefined][] = [['Lĩnh vực', query.data?.industries], ['Khu vực', query.data?.regions], ['Nguồn khách hàng', query.data?.sources], ['Dịch vụ', query.data?.services], ['Đội kinh doanh', query.data?.teams], ['Hoạt động chăm sóc', query.data?.activities], ['Lý do mất', query.data?.lossReasons]];
  return <Stack gap={2}><Heading title="Danh mục kinh doanh" description="Danh mục dùng chung cho công việc kinh doanh."/><QueryState pending={query.isPending} error={query.error}/><Alert severity="info">Các danh mục này chỉ cho phép xem. Liên hệ quản trị khi cần thay đổi danh mục hoặc ngưỡng cảnh báo.</Alert><Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', lg: '1fr 1fr' }, gap: 2 }}>{groups.map(([title, values]) => <Panel title={title} key={title}><Stack direction="row" flexWrap="wrap" gap={.75}>{values?.map(value => <Chip key={value} label={sourceLabels[value] || value} variant="outlined" size="small"/>)}</Stack></Panel>)}</Box><Panel title="Tổ chức và nhân sự"><Typography mb={2}>Công ty và đơn vị có hiệu lực theo phạm vi được cấp.</Typography><DataTable rows={names.lookup.data?.companies || []} columns={[{ label: 'Mã công ty', render: c => c.code }, { label: 'Tên công ty', render: c => c.name }]}/>{caps.data?.canTransfer && <Stack direction="row" flexWrap="wrap" gap={1} mt={2}><Button component={RouterLink} to="/organization">Quản lý công ty & đơn vị</Button><Button component={RouterLink} to="/users">Quản lý tài khoản</Button></Stack>}</Panel></Stack>;
}
export {default as AlertsPage} from '../automation/Alerts';
