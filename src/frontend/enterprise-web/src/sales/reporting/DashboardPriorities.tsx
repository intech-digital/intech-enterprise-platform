import { Link as RouterLink, useSearchParams } from 'react-router-dom';
import { Box, Button, Chip, Stack, Typography } from '@mui/material';
import { queryString, useSalesQuery } from '../api';
import type { Dashboard, Opportunity, Page } from '../contracts';
import { businessDate, compactMoney, money } from '../money';
import { DataTable, DetailLink, Panel, QueryState, Stage, useNames } from '../shared';
import { openRecordDetails, recordDetailsStyle } from '../../recordDetails';
import ContactChart from './ContactChart';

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
    { label: 'Đang theo, chưa chốt', display: compactMoney(dashboard.activePipeline), full: money(dashboard.activePipeline), detail: `${['moi', 'khao_sat', 'bao_gia', 'cham_soc', 'thuong_thao'].reduce((total, stage) => total + stageCount(stage), 0)} cơ hội`, border: '#0f6b5c' },
    { label: 'Chờ xác nhận Trúng / Mất', display: compactMoney(dashboard.waitingValue), full: money(dashboard.waitingValue), detail: `${stageCount('ket_thuc')} cơ hội`, border: '#a86100' },
    { label: 'Trúng năm ' + dashboard.year, display: compactMoney(dashboard.explicitWonYear), full: money(dashboard.explicitWonYear), detail: 'Giá trị cơ hội trúng', border: '#15803d' },
    { label: 'Quá hạn', display: over.data?.total.toString() ?? '—', detail: 'Cơ hội cần xử lý', color: 'error.main', border: '#b42318' },
    { label: 'Sắp đến hạn', display: due.data?.total.toString() ?? '—', detail: 'Theo ngưỡng của đơn vị', border: '#dde3eb' },
  ];
  return <>
    <Box sx={{ display: 'grid', gridTemplateColumns: { xs: 'minmax(0,1fr)', sm: 'repeat(2,minmax(0,1fr))', lg: 'repeat(5,minmax(0,1fr))' }, gap: 1 }}>
      {cards.map(card => <Box key={card.label} sx={{ bgcolor: 'background.paper', border: '1px solid', borderColor: 'divider', borderInlineStart: '4px solid', borderInlineStartColor: card.border, borderRadius: 1, p: 1.5 }}>
        <Typography variant="caption" color="text.secondary">{card.label}</Typography>
        <Typography fontSize={23} fontWeight={700} color={card.color} title={card.full} sx={{ overflowWrap: 'anywhere' }}>{card.display}</Typography>
        <Typography variant="caption" color="text.secondary">{card.detail}</Typography>
      </Box>)}
    </Box>
    <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', lg: 'repeat(2,minmax(0,1fr))' }, gap: 2, alignItems: 'start' }}>
    <Panel title={`Khách hàng và cơ hội mới · ${dashboard.year}`}>
      <Typography variant="caption" color="text.secondary" display="block" mb={1}>{dashboard.customerCount} khách hàng trong phạm vi</Typography>
      <ContactChart dashboard={dashboard}/>
    </Panel>
    <Panel title="Việc cần làm ngay" action={<Button component={RouterLink} to={'/sales/alerts' + queryString(scope)}>Xem tất cả</Button>}>
      <QueryState pending={over.isPending || due.isPending} error={over.error || due.error}/>
      {over.data && due.data && <>
        {!over.data.total && !due.data.total && <Typography color="text.secondary">Không có cơ hội quá hạn hoặc sắp đến hạn.</Typography>}
        {[...over.data.items, ...due.data.items.filter(row => !over.data.items.some(item => item.id === row.id))].slice(0, 6).map(row => {
          const late = row.overdueClose || row.overdueFollowup || row.inactive;
          return <Stack key={row.id} onClick={openRecordDetails} sx={{ ...recordDetailsStyle, py: .5, px: .75, borderTop: '1px solid', borderColor: 'divider' }}>
            <Stack direction="row" gap={1} alignItems="center" justifyContent="space-between">
              <DetailLink to={'/sales/opportunities/' + row.id}>{row.name}</DetailLink>
              <Chip size="small" label={late ? 'Quá hạn / chậm' : 'Sắp đến hạn'} sx={{ bgcolor: late ? 'error.light' : 'warning.light', color: late ? 'error.main' : 'text.primary' }}/>
            </Stack>
            <Typography variant="caption" color="text.secondary">{names.person(row.ownerId)} · {row.nextAction || 'Chưa có kế hoạch'} · {businessDate(row.nextDate || row.closeDate)}</Typography>
          </Stack>;
        })}
      </>}
    </Panel>
    </Box>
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
