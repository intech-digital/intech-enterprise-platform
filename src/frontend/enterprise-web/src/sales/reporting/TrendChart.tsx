import { Box, Stack, Typography } from '@mui/material';

export type TrendRow = { key: string; year: number; month: number; count: number };
const colors = ['#1f8057', '#3268a3', '#ac701e', '#a34c46', '#785397', '#207c72', '#9a4f79', '#606d7c'];

export default function TrendChart({ rows, year, month, months, label }: {
  rows: TrendRow[]; year: number; month: number; months: number; label: (key: string) => string;
}) {
  const totals = new Map<string, number>();
  const monthly = new Map<number, Map<string, number>>();
  for (const row of rows) {
    totals.set(row.key, (totals.get(row.key) ?? 0) + row.count);
    const index = row.year * 12 + row.month - 1;
    const values = monthly.get(index) ?? new Map<string, number>();
    values.set(row.key, (values.get(row.key) ?? 0) + row.count);
    monthly.set(index, values);
  }
  const ranked = [...totals].sort((a, b) => b[1] - a[1] || a[0].localeCompare(b[0], 'vi'));
  const labels = ranked.slice(0, 7).map(([key, count]) => ({ key, count, name: label(key) }));
  const other = ranked.slice(7);
  const buckets = Array.from({ length: months }, (_, index) => {
    const serial = year * 12 + month - months + index;
    const values = monthly.get(serial);
    const counts = labels.map(item => values?.get(item.key) ?? 0);
    if (other.length) counts.push(other.reduce((total, [key]) => total + (values?.get(key) ?? 0), 0));
    return { serial, name: `${serial % 12 + 1}/${Math.floor(serial / 12)}`, counts, total: counts.reduce((sum, count) => sum + count, 0) };
  });
  const legend = [...labels.map(item => ({ name: item.name, count: item.count })), ...(other.length ? [{ name: 'Nhóm còn lại', count: other.reduce((total, [, count]) => total + count, 0) }] : [])];
  const max = Math.max(1, ...buckets.map(bucket => bucket.total));
  return <Stack gap={1.5} mb={2}>
    <Stack direction="row" flexWrap="wrap" gap={1.25}>
      {legend.map((item, index) => <Stack key={index} direction="row" alignItems="center" gap={.5}>
        <Box sx={{ width: 10, height: 10, borderRadius: .25, bgcolor: colors[index] }}/>
        <Typography variant="caption">{item.name} ({item.count})</Typography>
      </Stack>)}
    </Stack>
    <Box role="region" aria-label="Biểu đồ khách hàng mới theo tháng" tabIndex={0} sx={{ overflowX: 'auto', pb: .5, borderBottom: '1px solid', borderColor: 'divider' }}>
      <Box sx={{ display: 'grid', gridTemplateColumns: `repeat(${months},minmax(43px,1fr))`, gap: .5, minWidth: months * 47 }}>
        {buckets.map(bucket => <Stack key={bucket.serial} alignItems="center" gap={.25} title={bucket.counts.map((count, i) => `${legend[i].name}: ${count}`).join(' · ')}>
          <Stack height={150} justifyContent="flex-end" alignItems="center" width="100%">
            <Typography variant="caption">{bucket.total}</Typography>
            {bucket.counts.map((count, i) => count > 0 && <Box key={i} sx={{ width: '65%', maxWidth: 36, height: 118 * count / max, bgcolor: colors[i] }}/>) }
          </Stack>
          <Typography variant="caption" sx={{ fontSize: 10 }}>{bucket.name}</Typography>
        </Stack>)}
      </Box>
    </Box>
  </Stack>;
}
