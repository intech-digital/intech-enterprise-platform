import { useState } from 'react';
import { Link as RouterLink } from 'react-router-dom';
import { Alert, Box, Button, Chip, Stack, TextField, Typography } from '@mui/material';
import { useCapabilities, useCatalogs } from '../api';
import { normalizeVietnamese } from '../liveFilters';
import { DataTable, Heading, Panel, QueryState, sourceLabels, useNames } from '../shared';

export function CatalogPage() {
  const query = useCatalogs(); const caps = useCapabilities(); const names = useNames();
  const [search, setSearch] = useState('');
  const term = normalizeVietnamese(search);
  const groups: [string, string[] | undefined][] = [['Lĩnh vực', query.data?.industries], ['Khu vực', query.data?.regions], ['Nguồn khách hàng', query.data?.sources], ['Dịch vụ', query.data?.services], ['Đội kinh doanh', query.data?.teams], ['Hoạt động chăm sóc', query.data?.activities], ['Lý do mất', query.data?.lossReasons]];
  const visible = groups.map(([title, values]) => ({
    title, values: values?.filter(value => normalizeVietnamese(title + ' ' + (sourceLabels[value] || value)).includes(term)) ?? [],
  })).filter(group => group.values.length);
  return <Stack gap={2}>
    <Heading title="Danh mục kinh doanh" description="Tra cứu các giá trị dùng khi nhập khách hàng và cơ hội."
      actions={<Button component={RouterLink} to="/sales/settings">Về Cài đặt</Button>}/>
    <TextField type="search" label="Tìm trong danh mục" value={search} onChange={e=>setSearch(e.target.value)} sx={{ maxWidth: 420 }}/>
    <QueryState pending={query.isPending} error={query.error} retry={query.refetch}/>
    {query.isSuccess && !visible.length && <Alert severity="info">Không thấy mục phù hợp.</Alert>}
    <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', md: '1fr 1fr' }, gap: 2 }}>
      {visible.map(({ title, values }) => <Panel title={title} key={title}><Stack direction="row" flexWrap="wrap" gap={.75}>{values.map(value => <Chip key={value} label={sourceLabels[value] || value} variant="outlined" size="small"/>)}</Stack></Panel>)}
    </Box>
    {!term && <Panel title="Công ty và đơn vị"><Typography mb={2}>Các công ty trong phạm vi được cấp.</Typography><DataTable rows={names.lookup.data?.companies || []} columns={[{ label: 'Mã công ty', render: c => c.code }, { label: 'Tên công ty', render: c => c.name }]}/>{caps.data?.canTransfer && <Stack direction="row" flexWrap="wrap" gap={1} mt={2}><Button component={RouterLink} to="/organization">Quản lý công ty & đơn vị</Button><Button component={RouterLink} to="/users">Quản lý tài khoản</Button></Stack>}</Panel>}
  </Stack>;
}
export {default as AlertsPage} from '../automation/Alerts';
