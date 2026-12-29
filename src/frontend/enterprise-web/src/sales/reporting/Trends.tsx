import { useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Box, MenuItem, Stack, TextField, Typography } from '@mui/material';
import { queryString, useSalesQuery } from '../api';
import { vietnamToday } from '../money';
import { DataTable, DetailLink, Heading, Money, Panel, QueryState, sourceLabels, useNames } from '../shared';
import ReportFilters from './ReportFilters';
import TrendChart, { type TrendRow } from './TrendChart';

interface Group { key: string; customers: number; newCustomers: number; opportunities: number; won: number; openValue: string; wonValue: string }
interface RankedCustomer { id: string; name: string; industry: string; region: string; source: string; newOpportunities: number; opportunities: number; won: number; value: string }
const dimensions: Record<string, string> = { industry: 'Lĩnh vực (ngành nghề)', source: 'Nguồn khách hàng', region: 'Khu vực', company: 'Công ty', line: 'Ngành hàng', location: 'Địa điểm' };

export default function Trends() {
  const [params] = useSearchParams();
  const [dimension, setDimension] = useState('industry');
  const [months, setMonths] = useState(12);
  const today = vietnamToday();
  const year = Number(params.get('year') || today.slice(0, 4));
  const month = Number(params.get('month') || today.slice(5, 7));
  const filters = { year, month, companyId: params.get('companyId'), businessUnitId: params.get('businessUnitId'), ownerId: params.get('ownerId'), months, dimension };
  const rows = useSalesQuery<TrendRow[]>(['trends', filters], '/trends' + queryString(filters));
  const summary = useSalesQuery<{ groups: Group[]; topCustomers: RankedCustomer[] }>(['trend-summary', filters], '/trends/summary' + queryString(filters));
  const names = useNames();
  const label = (key: string) => dimension === 'company' ? names.company(key) : key === 'unassigned' || !key ? 'Chưa phân loại' : sourceLabels[key] || key;
  return <Stack gap={2}>
    <Heading title="Xu hướng khách hàng"/>
    <Panel title="Khách hàng mới theo tháng">
      <Stack direction={{ xs: 'column', sm: 'row' }} alignItems={{ sm: 'center' }} justifyContent="space-between" gap={1} mb={1.5}>
        <Typography color="text.secondary" variant="body2">{rows.data ? `${rows.data.reduce((count, row) => count + row.count, 0)} khách hàng mới trong ${months} tháng` : `Kỳ kết thúc ${month}/${year}`}</Typography>
        <Stack direction="row" gap={1} flexWrap="wrap">
          <TextField select label="Phân loại theo" value={dimension} onChange={event => setDimension(event.target.value)} sx={{ minWidth: 185 }}>
            {Object.entries(dimensions).map(([key, text]) => <MenuItem key={key} value={key}>{text}</MenuItem>)}
          </TextField>
          <TextField select label="Khoảng thời gian" value={months} onChange={event => setMonths(Number(event.target.value))} sx={{ minWidth: 150 }}>
            {[6, 12, 24].map(value => <MenuItem key={value} value={value}>{value} tháng</MenuItem>)}
          </TextField>
        </Stack>
      </Stack>
      <QueryState pending={rows.isPending} error={rows.error} retry={rows.refetch}/>
      {rows.data && <TrendChart rows={rows.data} year={year} month={month} months={months} label={label}/>}
      <Box component="details"><Box component="summary" sx={{ cursor: 'pointer', color: 'primary.main', fontSize: 13 }}>Đổi kỳ kết thúc hoặc đơn vị</Box><Box mt={1.5}><ReportFilters/></Box></Box>
    </Panel>
    <QueryState pending={summary.isPending} error={summary.error} retry={summary.refetch}/>
    {summary.data && <>
      <Panel title={'Theo ' + dimensions[dimension].toLocaleLowerCase('vi')}>
        <DataTable label="Tổng hợp khách hàng theo nhóm" rows={summary.data.groups} columns={[
          { label: dimensions[dimension], render: row => label(row.key) },
          { label: 'Tổng khách hàng', right: true, render: row => row.customers },
          { label: 'Khách mới', right: true, render: row => row.newCustomers },
          { label: 'Số cơ hội', right: true, render: row => row.opportunities },
          { label: 'Giá trị đang theo', right: true, render: row => <Money value={row.openValue}/> },
          { label: 'Trúng', right: true, render: row => row.won },
          { label: 'Giá trị trúng', right: true, render: row => <Money value={row.wonValue}/> },
        ]}/>
      </Panel>
      <Panel title={`Khách hàng có nhiều cơ hội nhất · ${months} tháng`}>
        <DataTable label="Khách hàng có nhiều cơ hội nhất" rows={summary.data.topCustomers} columns={[
          { label: 'Khách hàng', render: row => <><DetailLink to={'/sales/customers/' + row.id}>{row.name}</DetailLink><Typography variant="caption" color="text.secondary" display="block">{row.region}</Typography></> },
          { label: 'Lĩnh vực', render: row => row.industry || '—' },
          { label: 'Nguồn', render: row => sourceLabels[row.source] || row.source || '—' },
          { label: 'Cơ hội mới', right: true, render: row => row.newOpportunities },
          { label: 'Tổng cơ hội', right: true, render: row => row.opportunities },
          { label: 'Trúng', right: true, render: row => row.won },
          { label: 'Giá trị đang theo + trúng', right: true, render: row => <Money value={row.value}/> },
        ]}/>
      </Panel>
    </>}
  </Stack>;
}
