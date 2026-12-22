import { useRef, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { Box, Button, ButtonBase, Chip, Stack, TextField, Typography } from '@mui/material';
import type { Customer, History, Opportunity, Page } from '../contracts';
import { queryString, useSalesQuery } from '../api';
import { historyActions, historyText } from '../historyLabels';
import { businessDate, compactMoney, money } from '../money';
import { DataTable, DetailLink, Heading, Pager, Panel, QueryState, Stage, stageLabels, useNames } from '../shared';

type Scope = { companyId: string | null; businessUnitId: string | null; ownerId: string | null };
type TimelineRow = { category: string; history: History & { opportunityId: string | null }; opportunityName: string | null };
type Timeline = { total: number; counts: { category: string; count: number }[]; items: TimelineRow[] };
type CustomerSummary = { id: string; name: string; projects: number; open: number; care: number; lastActivity: string };
const categories = [['', 'Tất cả'], ['care', 'Chăm sóc'], ['opportunity', 'Cơ hội'], ['customer', 'Thông tin KH']];

export default function CustomerHistoryPage() {
  const [params] = useSearchParams();
  const scope = { companyId: params.get('companyId'), businessUnitId: params.get('businessUnitId'), ownerId: params.get('ownerId') };
  return <HistoryWorkspace key={JSON.stringify(scope)} scope={scope}/>;
}

function HistoryWorkspace({ scope }: { scope: Scope }) {
  const [search, setSearch] = useState('');
  const [applied, setApplied] = useState('');
  const [selection, setSelection] = useState('');
  const [page, setPage] = useState(1);
  const list = useRef<HTMLUListElement>(null);
  const args = { ...scope, page, size: 15, search: applied };
  const query = useSalesQuery<{ total: number; items: CustomerSummary[] }>(['history-customers', args], '/customers/history-index' + queryString(args));
  const current = query.data?.items.find(customer => customer.id === selection) ?? query.data?.items[0];
  return <Stack gap={2}>
    <Heading title="Lịch sử khách hàng"/>
    <Box sx={{ display: 'grid', gridTemplateColumns: { xs: 'minmax(0,1fr)', md: 'minmax(235px, 320px) minmax(0,1fr)' }, gap: 2, alignItems: 'start' }}>
      <Panel title="Khách hàng">
        <Stack component="form" direction="row" gap={.75} mb={1} onSubmit={event => {
          event.preventDefault(); setPage(1); setSelection(''); setApplied(search.trim());
          if (list.current) list.current.scrollTop = 0;
        }}>
          <TextField fullWidth label="Tìm khách hàng" placeholder="Tên, dự án, mã số thuế" value={search} onChange={event => setSearch(event.target.value)} sx={{ minWidth: 0 }}/>
          <Button type="submit" variant="outlined" sx={{ flexShrink: 0, minWidth: 46 }}>Tìm</Button>
        </Stack>
        <QueryState pending={query.isPending} error={query.error} retry={query.refetch}/>
        {query.data && <>
          <Typography variant="caption" color="text.secondary">{query.data.total} khách hàng</Typography>
          {query.data.items.length === 0 && <Typography variant="body2" color="text.secondary" mt={1}>Không có khách hàng phù hợp.</Typography>}
          <Box component="ul" aria-label="Danh sách khách hàng có lịch sử" ref={list} sx={{
            display: 'grid', alignContent: 'start', gridAutoRows: 'max-content', gap: .5,
            maxHeight: { xs: 300, md: '65vh' }, overflowY: 'auto', listStyle: 'none', mx: 0, my: .75, p: .25, scrollbarGutter: 'stable',
          }}>
            {query.data.items.map(customer => <Box component="li" key={customer.id} sx={{ minWidth: 0 }}>
              <ButtonBase type="button" aria-pressed={current?.id === customer.id} onClick={() => setSelection(customer.id)} sx={{
                display: 'block', textAlign: 'left', width: '100%', px: 1, py: .85, borderRadius: .75, minHeight: 44,
                border: '1px solid', borderColor: 'divider', borderInlineStart: '3px solid transparent', overflowWrap: 'anywhere',
                '&:hover': { bgcolor: 'background.default' },
                '&[aria-pressed="true"]': { bgcolor: 'primary.light', borderInlineStartColor: '#0f6b5c' },
                '&.Mui-focusVisible': { outline: '2px solid #0f6b5c', outlineOffset: -2 },
              }}>
                <Typography component="span" variant="body2" display="block" fontWeight={700}>{customer.name}</Typography>
                <Typography component="span" display="block" variant="caption" color="text.secondary" mt={.25}>
                  {customer.projects} dự án · {customer.open} đang theo · {customer.care} lần chăm sóc
                </Typography>
                {customer.lastActivity && <Typography component="span" display="block" variant="caption" color="text.secondary">{businessDate(customer.lastActivity)}</Typography>}
              </ButtonBase>
            </Box>)}
          </Box>
          {query.data.total > 15 && <Pager page={page} size={15} total={query.data.total} onPage={value => {
            setPage(value); setSelection('');
            if (list.current) list.current.scrollTop = 0;
          }}/>}
        </>}
      </Panel>
      {current && <CustomerTimeline key={current.id} id={current.id} scope={scope}/>}
    </Box>
  </Stack>;
}

function CustomerTimeline({ id, scope }: { id: string; scope: Scope }) {
  const [category, setCategory] = useState('');
  const [historyPage, setHistoryPage] = useState(1);
  const [projectPage, setProjectPage] = useState(1);
  const names = useNames();
  const customer = useSalesQuery<Customer>(['customer', id], '/customers/' + id);
  const projectArgs = { ...scope, customerId: id, page: projectPage, size: 10 };
  const projects = useSalesQuery<Page<Opportunity>>(['history-projects', projectArgs], '/opportunities' + queryString(projectArgs));
  const timelineArgs = { ...scope, category, page: historyPage, size: 20 };
  const timeline = useSalesQuery<Timeline>(['customer-timeline', id, timelineArgs], '/customers/' + id + '/timeline' + queryString(timelineArgs));
  const customerData = customer.data;
  const days = new Map<string, TimelineRow[]>();
  for (const row of timeline.data?.items ?? []) {
    const day = row.history.businessDate || row.history.at.slice(0, 10);
    days.set(day, [...(days.get(day) ?? []), row]);
  }
  const count = (key: string) => key ? timeline.data?.counts.find(row => row.category === key)?.count ?? 0
    : timeline.data?.counts.reduce((total, row) => total + row.count, 0) ?? 0;
  return <Stack gap={2} minWidth={0}>
    <QueryState pending={customer.isPending} error={customer.error}/>
    {customerData && <Panel title={customerData.name} action={<Button component={Link} to={'/sales/customers/' + id}>Mở khách hàng</Button>}>
      <Typography variant="body2" color="text.secondary">
        {[names.company(customerData.companyId), customerData.industry, customerData.region, customerData.taxCode, customerData.contactName, names.person(customerData.ownerId)].filter(Boolean).join(' · ')}
      </Typography>
    </Panel>}
    <Panel title={projects.data ? `Dự án theo (${projects.data.total})` : 'Dự án theo'}>
      <QueryState pending={projects.isPending} error={projects.error}/>
      {projects.data && <>
        <DataTable rows={projects.data.items} columns={[
          { label: 'Dự án', render: row => <><DetailLink to={'/sales/opportunities/' + row.id}>{row.name}</DetailLink><Typography display="block" variant="caption">{row.service}</Typography></> },
          { label: 'Giai đoạn', render: row => <Stage value={row.stage}/> },
          { label: 'Sale', render: row => names.person(row.ownerId) },
          { label: 'Giá trị', right: true, render: row => { const value = row.stage === 'trung' && row.contractValue && !/^0(?:\.0+)?$/.test(row.contractValue) ? row.contractValue : row.value; return <Box component="span" title={money(value)} sx={{ whiteSpace: 'nowrap' }}>{compactMoney(value)}</Box>; } },
          { label: 'Cập nhật', render: row => <Box component="span" sx={{ whiteSpace: 'nowrap' }}>{businessDate(row.updatedAt)}</Box> },
        ]}/>
        <Pager page={projectPage} size={10} total={projects.data.total} onPage={setProjectPage}/>
      </>}
    </Panel>
    <Panel title="Timeline chăm sóc">
      <Stack direction="row" flexWrap="wrap" gap={.75} mb={1}>
        {categories.map(([key, label]) => <Button key={key} size="small" aria-pressed={category === key} variant={category === key ? 'contained' : 'outlined'}
          onClick={() => { setCategory(key); setHistoryPage(1); }}>{label} ({count(key)})</Button>)}
      </Stack>
      <QueryState pending={timeline.isPending} error={timeline.error}/>
      {timeline.data?.total === 0 && <Typography color="text.secondary">Chưa có hoạt động trong nhóm này.</Typography>}
      {[...days].map(([day, rows]) => <Box component="section" key={day} my={1}>
        <Typography component="h3" variant="subtitle2" fontWeight={700}>{businessDate(day)}</Typography>
        <Stack component="ul" gap={1} sx={{ m: 0, my: .75, pl: 1.5, borderLeft: '2px solid', borderColor: 'divider', listStyle: 'none' }}>
          {rows.map(({ category, history, opportunityName }) => <Box component="li" key={history.id}>
            <Stack direction="row" gap={.75} alignItems="center" flexWrap="wrap">
              <Chip size="small" label={categories.find(([key]) => key === category)?.[1]} color={category === 'care' ? 'success' : 'default'}/>
              <Typography variant="body2" fontWeight={700}>{historyActions[history.action] || history.action}</Typography>
              <Typography variant="caption" color="text.secondary">{history.actorLabel || names.person(history.actorId ?? '')}</Typography>
              {opportunityName && history.opportunityId && <DetailLink to={'/sales/opportunities/' + history.opportunityId}>{opportunityName}</DetailLink>}
            </Stack>
            <Typography variant="body2" sx={{ overflowWrap: 'anywhere' }}>{history.text ? historyText(history.text) : stageLabels[history.newStage] || ''}</Typography>
          </Box>)}
        </Stack>
      </Box>)}
      {timeline.data && <Pager page={historyPage} size={20} total={timeline.data.total} onPage={setHistoryPage}/>}
    </Panel>
  </Stack>;
}
