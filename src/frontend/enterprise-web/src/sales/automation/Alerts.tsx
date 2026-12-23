import { useState } from 'react';
import { Link as RouterLink, Outlet, useSearchParams } from 'react-router-dom';
import { Box, Button, Chip, Stack, Typography } from '@mui/material';
import { openRecordDetails, recordDetailsStyle } from '../../recordDetails';
import { queryString, useCapabilities, useSalesQuery } from '../api';
import type { Page } from '../contracts';
import { businessDate } from '../money';
import { DataTable, DetailLink, Heading, Pager, Panel, QueryState, Stage, useNames } from '../shared';

interface Outstanding {
  id: string; name: string; ownerId: string; stage: string; nextAction: string;
  nextDate: string | null; closeDate: string | null; overdueFollowup: boolean;
  overdueClose: boolean; inactive: boolean; stale: boolean; dueSoon: boolean;
  missingPlan: boolean; notEvaluated: boolean;
}
type Kind = 'over' | 'due' | 'stale' | 'none';
const size = 10;
const groups: Record<Kind, string> = { over: 'Quá hạn & chậm', due: 'Sắp đến hạn', stale: 'Đứng giai đoạn lâu', none: 'Thiếu kế hoạch hoặc đánh giá' };
const labels: Record<string, string> = { overdue_followup: 'Hẹn quá hạn', overdue_close: 'Quá ngày chốt', inactive: 'Chậm xử lý', stale: 'Đứng giai đoạn lâu', due: 'Sắp đến hạn', missing_plan: 'Thiếu kế hoạch', not_evaluated: 'Chưa đánh giá', unassigned: 'Người phụ trách không còn hiệu lực' };
const tags = [
  ['overdueFollowup', 'Hẹn quá hạn'], ['overdueClose', 'Quá ngày chốt'], ['inactive', 'Chậm cập nhật'],
  ['stale', 'Đứng giai đoạn lâu'], ['dueSoon', 'Sắp đến hạn'], ['missingPlan', 'Rà soát kế hoạch hoặc người phụ trách'], ['notEvaluated', 'Chưa đánh giá'],
] as const;

function AlertGroup({ kind, scope }: { kind: Kind; scope: string }) {
  const [page, setPage] = useState(1);
  const names = useNames();
  const query = useSalesQuery<Page<Outstanding>>(['alert-actions', kind, scope, page], `/actions?${scope}${scope ? '&' : ''}kind=${kind}&page=${page}&size=${size}`);
  return <Panel title={groups[kind]} action={query.data && <Chip size="small" label={query.data.total} sx={{ bgcolor: kind === 'over' ? 'error.light' : 'warning.light', color: kind === 'over' ? 'error.main' : 'text.primary' }}/> }>
    <QueryState pending={query.isPending} error={query.error} retry={query.refetch}/>
    {query.data && <>
      {!query.data.items.length && <Typography color="text.secondary" py={2}>Không có cơ hội trong nhóm này.</Typography>}
      {query.data.items.map(row => <Stack gap={.5} key={row.id} onClick={openRecordDetails} sx={{ ...recordDetailsStyle, p: 1.25, borderTop: '1px solid', borderColor: 'divider' }}>
        <DetailLink to={'/sales/alerts/' + row.id + (scope ? '?' + scope : '')}>{row.name}</DetailLink>
        <Stack direction="row" alignItems="center" gap={.75} flexWrap="wrap"><Stage value={row.stage}/><Typography variant="caption" color="text.secondary">{names.person(row.ownerId)}</Typography></Stack>
        {!!row.nextAction && <Typography variant="body2">{row.nextAction}{row.nextDate && ` · ${businessDate(row.nextDate)}`}</Typography>}
        <Stack direction="row" gap={.5} flexWrap="wrap">{tags.filter(([key]) => row[key]).map(([key, text]) => <Chip key={key} label={text} size="small" sx={{ bgcolor: kind === 'over' ? 'error.light' : 'warning.light', color: kind === 'over' ? 'error.main' : 'text.primary' }}/>)}</Stack>
      </Stack>)}
      {query.data.total > size && <Pager page={page} size={size} total={query.data.total} onPage={setPage}/>}
    </>}
  </Panel>;
}

function AlertHistory({ scope }: { scope: string }) {
  const [page, setPage] = useState(1);
  const history = useSalesQuery<Page<{ id: string; code: string; active: boolean; episode: number; opportunityId: string; lastSeen: string }>>(['alert-history', page], '/alerts/history' + queryString({ page, size }));
  return <Panel title="Lịch sử đối soát">
    <QueryState pending={history.isPending} error={history.error} retry={history.refetch}/>
    {history.data && <>
      <DataTable label="Lịch sử đối soát" rows={history.data.items} columns={[
        { label: 'Loại vấn đề', render: row => labels[row.code] || row.code },
        { label: 'Điều kiện', render: row => row.active ? 'Còn tồn tại' : 'Đã hết điều kiện' },
        { label: 'Lần xuất hiện', render: row => row.episode },
        { label: 'Đối soát gần nhất', render: row => businessDate(row.lastSeen) },
        { label: 'Hồ sơ', render: row => <DetailLink to={'/sales/alerts/' + row.opportunityId + (scope ? '?' + scope : '')}>Mở cơ hội</DetailLink> },
      ]}/>
      {history.data.total > size && <Pager page={page} size={size} total={history.data.total} onPage={setPage}/>}
    </>}
  </Panel>;
}

export default function Alerts() {
  const [params] = useSearchParams();
  const [additional, setAdditional] = useState(false);
  const [history, setHistory] = useState(false);
  const caps = useCapabilities();
  const scope = queryString({ companyId: params.get('companyId'), businessUnitId: params.get('businessUnitId'), ownerId: params.get('ownerId') }).slice(1);
  const layout = { display: 'grid', gridTemplateColumns: { xs: '1fr', lg: 'repeat(2,minmax(0,1fr))' }, gap: 2, alignItems: 'start' };
  return <Stack gap={2}>
    <Heading title="Cảnh báo & việc cần làm" actions={caps.data?.canManageTargets && <Button component={RouterLink} to="/sales/settings/alerts" variant="outlined">Cài đặt ngưỡng</Button>}/>
    <Box sx={layout}><AlertGroup key={'over:' + scope} kind="over" scope={scope}/><AlertGroup key={'due:' + scope} kind="due" scope={scope}/></Box>
    <Stack direction="row" gap={1} flexWrap="wrap">
      <Button variant="outlined" aria-expanded={additional} onClick={() => setAdditional(!additional)}>Việc cần rà soát</Button>
      <Button variant="outlined" aria-expanded={history} onClick={() => setHistory(!history)}>Lịch sử đối soát</Button>
    </Stack>
    {additional && <Box sx={layout}><AlertGroup key={'stale:' + scope} kind="stale" scope={scope}/><AlertGroup key={'none:' + scope} kind="none" scope={scope}/></Box>}
    {history && <AlertHistory scope={scope}/>}
    <Outlet/>
  </Stack>;
}
