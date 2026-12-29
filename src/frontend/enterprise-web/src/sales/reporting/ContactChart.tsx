import { Box, Stack, Typography } from '@mui/material';
import type { Dashboard } from '../contracts';
import { DataTable } from '../shared';
import { series } from '../../ui';

const groups = [
  { key: 'customers', name: 'Khách hàng mới', color: series[0] },
  { key: 'opportunities', name: 'Cơ hội mới tiếp nhận', color: series[2] },
] as const;

export default function ContactChart({ dashboard }: { dashboard: Dashboard }) {
  const rows = Array.from({ length: 12 }, (_, i) => {
    const key = String(i + 1);
    return { key, customers: dashboard.customerMonths.find(group => group.key === key)?.count ?? 0, opportunities: dashboard.opportunityMonths.find(group => group.key === key)?.count ?? 0 };
  });
  const maximum = Math.max(1, ...rows.flatMap(row => [row.customers, row.opportunities]));
  return <>
    <Stack direction="row" flexWrap="wrap" gap={1.5} mb={1.5}>
      {groups.map(item => <Stack key={item.key} direction="row" gap={.5} alignItems="center">
        <Box sx={{ width: 10, height: 10, borderRadius: .25, bgcolor: item.color }}/>
        <Typography variant="caption">{item.name} ({rows.reduce((sum, row) => sum + row[item.key], 0)})</Typography>
      </Stack>)}
    </Stack>
    <Box role="img" aria-label="Biểu đồ khách hàng và cơ hội mới theo 12 tháng. Bảng số liệu có thể mở phía dưới." sx={{ display: 'grid', gridTemplateColumns: 'repeat(12,minmax(0,1fr))', gap: .35, height: 220, mb: 1 }}>
      {rows.map(row => <Stack key={row.key} minWidth={0}>
        <Stack direction="row" alignItems="flex-end" justifyContent="center" gap={.25} sx={{ flex: 1, borderBottom: '1px solid', borderColor: 'divider' }}>
          {groups.map(item => <Box key={item.key} title={`${item.name}: ${row[item.key]}`} sx={{ position: 'relative', bgcolor: item.color, width: '45%', maxWidth: 20, borderRadius: '3px 3px 0 0', height: row[item.key] / maximum * 90 + '%' }}>
            {row[item.key] > 0 && <Typography component="span" fontSize={10} sx={{ position: 'absolute', textAlign: 'center', left: '50%', transform: 'translateX(-50%)', bottom: '100%', display: { xs: 'none', sm: 'block' } }}>{row[item.key]}</Typography>}
          </Box>)}
        </Stack>
        <Typography textAlign="center" fontSize={10} mt={.5}>T{row.key}</Typography>
      </Stack>)}
    </Box>
    <Box component="details">
      <Box component="summary" sx={{ cursor: 'pointer', fontSize: 13, color: 'primary.main', py: .5 }}>Xem số liệu từng tháng</Box>
      <DataTable label="Contact mới theo tháng" rows={rows} columns={[
        { label: 'Tháng', render: row => 'T' + row.key },
        { label: 'Khách hàng mới', render: row => row.customers, right: true },
        { label: 'Cơ hội mới', render: row => row.opportunities, right: true },
      ]}/>
    </Box>
  </>;
}
