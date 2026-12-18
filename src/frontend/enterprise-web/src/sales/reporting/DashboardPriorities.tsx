import { useSearchParams } from 'react-router-dom';
import { Box, Stack, Typography } from '@mui/material';
import { queryString, useSalesQuery } from '../api';
import type { Dashboard, Opportunity, Page } from '../contracts';
import { businessDate, compactMoney, money } from '../money';
import { DataTable, DetailLink, Panel, QueryState, Stage, useNames } from '../shared';

type Action = { id: string; name: string; stage: string; ownerId: string; nextAction: string; nextDate: string | null; closeDate: string | null; overdueFollowup: boolean; overdueClose: boolean; inactive: boolean; dueSoon: boolean };

export default function DashboardPriorities({ dashboard }: { dashboard: Dashboard }) {
  const [params] = useSearchParams();
  const names = useNames();
  const scope = { companyId: params.get('companyId'), businessUnitId: params.get('businessUnitId'), ownerId: params.get('ownerId') };
  const over = useSalesQuery<Page<Action>>(['dashboard-actions', 'over', scope], '/actions' + queryString({ ...scope, kind: 'over', size: 6 }));
  const due = useSalesQuery<Page<Action>>(['dashboard-actions', 'due', scope], '/actions' + queryString({ ...scope, kind: 'due', size: 6 }));
  const top = useSalesQuery<Page<Opportunity & { customerName: string }>>(['dashboard-biggest', scope], '/opportunities' + queryString({ ...scope, size: 6, activeOnly: true, sort: 'value' }));
  const stageCount = (stage: string) => dashboard.stages.find(row => row.key === stage)?.count ?? 0;
  const cards = [
    { label: 'Đang theo, chưa chốt', display: compactMoney(dashboard.activePipeline), full: money(dashboard.activePipeline), detail: `${['moi', 'khao_sat', 'bao_gia', 'cham_soc', 'thuong_thao'].reduce((total, stage) => total + stageCount(stage), 0)} cơ hội` },
    { label: 'Chờ xác nhận', display: compactMoney(dashboard.waitingValue), full: money(dashboard.waitingValue), detail: `${stageCount('ket_thuc')} cơ hội` },
    { label: 'Trúng trong năm', display: compactMoney(dashboard.explicitWonYear), full: money(dashboard.explicitWonYear), detail: `Năm ${dashboard.year}` },
    { label: 'Quá hạn', display: over.data?.total.toString() ?? '—', detail: 'Cơ hội cần xử lý', color: 'error.main' },
    { label: 'Đến hạn', display: due.data?.total.toString() ?? '—', detail: 'Theo ngưỡng của đơn vị', color: 'warning.dark' },
  ];
  return <>
    <Box sx={{ display: 'grid', gridTemplateColumns: { xs: 'minmax(0,1fr)', sm: 'repeat(2,minmax(0,1fr))', lg: 'repeat(5,minmax(0,1fr))' }, gap: 1 }}>
      {cards.map(card => <Box key={card.label} sx={{ bgcolor: 'background.paper', border: '1px solid', borderColor: 'divider', borderRadius: 1, p: 1.5 }}>
        <Typography variant="caption" color="text.secondary">{card.label}</Typography>
        <Typography variant="h6" fontWeight={700} color={card.color} title={card.full} sx={{ overflowWrap: 'anywhere' }}>{card.display}</Typography>
        <Typography variant="caption" color="text.secondary">{card.detail}</Typography>
      </Box>)}
    </Box>
    <Panel title="Việc cần làm ngay">
      <QueryState pending={over.isPending || due.isPending} error={over.error || due.error}/>
      {over.data && due.data && <DataTable rows={[...new Map([...due.data.items, ...over.data.items].map(row => [row.id, row])).values()]
        .sort((a, b) => Number(b.overdueClose || b.overdueFollowup || b.inactive) - Number(a.overdueClose || a.overdueFollowup || a.inactive))}
        columns={[
          { label: 'Cơ hội', render: row => <DetailLink to={'/sales/opportunities/' + row.id}>{row.name}</DetailLink> },
          { label: 'Sale', render: row => names.person(row.ownerId) },
          { label: 'Việc tiếp theo', render: row => <>{row.nextAction || '—'}<Typography variant="caption" display="block">{businessDate(row.nextDate || row.closeDate)}</Typography></> },
          { label: 'Cảnh báo', render: row => <Stack>{[row.overdueFollowup && 'Quá hạn chăm sóc', row.overdueClose && 'Quá ngày chốt', row.inactive && 'Chậm cập nhật', row.dueSoon && 'Đến hạn'].filter(Boolean).map(label => <Typography variant="caption" key={String(label)}>{label}</Typography>)}</Stack> },
        ]}/>}
    </Panel>
    <Panel title="Cơ hội lớn nhất đang theo">
      <QueryState pending={top.isPending} error={top.error}/>
      {top.data && <DataTable rows={top.data.items} columns={[
        { label: 'Dự án / cơ hội', render: row => <DetailLink to={'/sales/opportunities/' + row.id}>{row.name}</DetailLink> },
        { label: 'Khách hàng', render: row => row.customerName || '—' },
        { label: 'Giai đoạn', render: row => <Stage value={row.stage}/> },
        { label: 'Sale', render: row => names.person(row.ownerId) },
        { label: 'Giá trị', right: true, render: row => <span title={money(row.value)}>{compactMoney(row.value)}</span> },
        { label: 'Việc tiếp theo', render: row => <>{businessDate(row.nextDate)}<Typography display="block" variant="caption">{row.nextAction}</Typography></> },
      ]}/>}
    </Panel>
  </>;
}
