import { OpportunityRegister, StageNavigation, type RegisterPage } from './OpportunityRegister';
import { classificationLabel } from '../classification';
import ListFilters from '../ListFilters';
import { useState } from 'react';
import { Link as RouterLink, Outlet, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { Alert, Box, Button, Collapse, Divider, Drawer, MenuItem, Stack, Tab, Tabs, TextField, Typography } from '@mui/material';
import { useCapabilities, useCatalogs, useSalesQuery, queryString } from '../api';
import type { Opportunity, OpportunityDetail, Page } from '../contracts';
import { DetailLink, Heading, HistoryPanel, Pager, Panel, QueryState, RecordActions, Stage, stageLabels, useNames } from '../shared';
import { money, businessDate } from '../money';
import OpportunityEditor from './OpportunityEditor';
import { IntakeSection, SurveySection, QuoteSection, CareSection, NegotiationSection, ResultSection, TransitionControls } from './WorkflowSections';

export default function Opportunities() {
  const [params, setParams] = useSearchParams();
  const page = Math.max(1, Number(params.get('page')) || 1);
  const [search, setSearch] = useState<string | null>(null);
  const catalog = useCatalogs();
  const caps = useCapabilities();
  const board = params.get('view') === 'board';
  const advancedKeys = ['businessUnitId', 'classification', 'service', 'closeFrom', 'closeTo', 'archived'];
  const activeFilters = advancedKeys.filter(key => key === 'archived' ? params.get(key) === 'true' : !!params.get(key)).length;
  const [advanced, setAdvanced] = useState(activeFilters > 0);
  const filters = { ...Object.fromEntries(params), page, size: 15 };
  for (const key of ['view', 'draft', 'fresh', 'tab']) delete (filters as Record<string, unknown>)[key];
  const query = useSalesQuery<RegisterPage>(['opportunities', filters], '/opportunities' + queryString({ ...filters, includeSummary: true }));
  const filter = (key: string, value: string) => {
    const next = new URLSearchParams(params);
    if (value) next.set(key, value); else next.delete(key);
    next.delete('page');
    setParams(next);
  };
  return <Stack gap={2}>
    <Panel>
      <Stack gap={1.5}>
        <Heading title="Cơ hội & chăm sóc" actions={
          <Stack direction="row" gap={1} flexWrap="wrap" alignItems="center">
            <Stack component="form" direction="row" gap={.5} onSubmit={event => {
              event.preventDefault();
              filter('search', (search ?? params.get('search') ?? '').trim());
              setSearch(null);
            }}>
              <TextField label="Tìm cơ hội" placeholder="Dự án, khách hàng, sale" value={search ?? params.get('search') ?? ''} onChange={event => setSearch(event.target.value)} sx={{ width: { xs: 170, sm: 245 } }}/>
              <Button type="submit" variant="outlined" sx={{ minWidth: 44 }}>Tìm</Button>
            </Stack>
            <TextField select label="Sắp xếp" value={params.get('sort') || 'updated'} onChange={event => filter('sort', event.target.value)} sx={{ minWidth: 150 }}>
              <MenuItem value="updated">Mới cập nhật</MenuItem><MenuItem value="value">Giá trị giảm dần</MenuItem><MenuItem value="close">Ngày chốt</MenuItem>
            </TextField>
            {caps.data?.canCreate && <Button variant="contained" color="success" component={RouterLink} to={{ pathname: 'new', search: params.toString() }}>Thêm cơ hội</Button>}
          </Stack>
        }/>
        {!board && query.data && <StageNavigation groups={query.data.stages} selected={params.get('stage') || ''} onSelect={stage => filter('stage', stage)}/>}
        <Stack direction="row" gap={1} flexWrap="wrap">
          <Button variant={activeFilters ? 'outlined' : 'text'} aria-expanded={advanced} aria-controls="opportunity-filters" onClick={() => setAdvanced(!advanced)}>
            Bộ lọc khác{activeFilters ? ` (${activeFilters})` : ''}
          </Button>
          <Button onClick={() => filter('view', board ? '' : 'board')}>{board ? 'Danh sách' : 'Pipeline'}</Button>
        </Stack>
        <Collapse in={advanced} id="opportunity-filters">
          <Stack gap={1}>
            <ListFilters kind="opportunities"/>
            <Stack direction="row" gap={1} alignItems="center" flexWrap="wrap">
              <TextField select label="Trạng thái hồ sơ" value={params.get('archived') || 'false'} onChange={event => filter('archived', event.target.value === 'true' ? 'true' : '')} sx={{ minWidth: 160 }}>
                <MenuItem value="false">Chưa lưu trữ</MenuItem><MenuItem value="true">Đã lưu trữ</MenuItem>
              </TextField>
              {activeFilters > 0 && <Button onClick={() => {
                const next = new URLSearchParams(params);
                for (const key of [...advancedKeys, 'page']) next.delete(key);
                setParams(next);
              }}>Xóa bộ lọc khác</Button>}
            </Stack>
          </Stack>
        </Collapse>
        {!board && <>
          <QueryState pending={query.isPending} error={query.error} retry={query.refetch}/>
          {query.data && <><OpportunityRegister data={query.data}/><Pager page={page} size={15} total={query.data.total} onPage={value => {
            const next = new URLSearchParams(params);
            next.set('page', String(value));
            setParams(next);
          }}/></>}
        </>}
      </Stack>
    </Panel>
    {board && <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', md: 'repeat(3,minmax(0,1fr))' }, gap: 2 }}>{catalog.data?.stages.map(stage => <PipelineColumn key={stage} stage={stage} filters={filters}/>)}</Box>}
    <Outlet/>
  </Stack>;
}
function PipelineColumn({ stage, filters }: { stage: string; filters: Record<string, string | number> }) { const query = useSalesQuery<Page<Opportunity>>(['pipeline', stage, filters], '/opportunities' + queryString({ ...filters, stage, page: 1, size: 5 })); return <Panel title={`${stageLabels[stage]}${query.data ? ' · ' + query.data.total : ''}`}><QueryState pending={query.isPending} error={query.error}/>{query.data?.items.map(d => <Box key={d.id} sx={{ py: 1, borderBottom: '1px solid', borderColor: 'divider' }}><DetailLink to={d.id}>{d.name}</DetailLink><Typography variant="caption" display="block">{classificationLabel(d.classification)}</Typography><Stack direction="row" justifyContent="space-between" gap={1}><Typography variant="caption">{money(d.value)}</Typography><Typography variant="caption" color="text.secondary">{businessDate(d.closeDate)}</Typography></Stack></Box>)}{query.data?.total === 0 && <Typography color="text.secondary" variant="body2">Chưa có cơ hội ở giai đoạn này.</Typography>}<Button component={RouterLink} to={queryString({ ...filters, view: 'list', stage, page: 1 })}>Xem danh sách</Button></Panel>; }
export function OpportunityDrawer({ create = false, returnTo = '/sales/opportunities' }: { create?: boolean; returnTo?: string }) {
  const { id = '' } = useParams(); const navigate = useNavigate(); const [params, setParams] = useSearchParams(); const selected = params.get('tab') || 'overview'; const [editing, setEditing] = useState(false); const caps = useCapabilities(create ? undefined : 'opportunities', create ? undefined : id); const query = useSalesQuery<OpportunityDetail>(['opportunity', id], '/opportunities/' + id, !create); const names = useNames(); const detail = query.data; const d = detail?.opportunity;
  const close = () => {
    const filters = new URLSearchParams(params);
    for (const key of ['draft', 'fresh', 'tab']) filters.delete(key);
    void navigate({ pathname: returnTo, search: filters.toString() });
  }; const tabs = [['overview', 'Tổng quan'], ['intake', 'Tiếp nhận'], ['survey', 'Khảo sát'], ['quotes', 'Báo giá'], ['care', 'Chăm sóc'], ['negotiation', 'Thương thảo'], ['results', 'Kết quả'], ['history', 'Lịch sử']];
  if (create && !caps.data) return <QueryState pending error={caps.error}/>;
  return <Drawer anchor="right" open onClose={close} slotProps={{ paper: { sx: { width: { xs: '100%', md: 760 }, bgcolor: 'background.default' } } }}><Box sx={{ position: 'sticky', top: 0, zIndex: 2, bgcolor: 'white', borderBottom: '1px solid', borderColor: 'divider', p: 2 }}><Stack direction="row" justifyContent="space-between" alignItems="flex-start" gap={1}><Box><Typography component="h2" variant="h6">{create ? 'Tiếp nhận cơ hội mới' : d?.name || 'Chi tiết cơ hội'}</Typography>{d && <Typography variant="caption" color="text.secondary">{names.person(d.ownerId)} · {names.company(d.companyId)} · {businessDate(d.updatedAt)}</Typography>}</Box><Button onClick={close}>Đóng</Button></Stack>{(create || d) && <Box mt={1}><Stage value={d?.stage || 'moi'}/></Box>}{!create && <Tabs value={selected} variant="scrollable" scrollButtons="auto" allowScrollButtonsMobile onChange={(_, value: string) => { setEditing(false); const next = new URLSearchParams(params); next.set('tab', value); setParams(next); }} aria-label="Nghiệp vụ cơ hội">{tabs.map(([value, label]) => <Tab key={value} value={value} label={label}/>)}</Tabs>}</Box><Stack p={2} gap={2}><QueryState pending={!create && query.isPending} error={query.error || caps.error}/>{create && caps.data && !caps.data.canCreate ? <Alert severity="error">Bạn chỉ có quyền xem; không thể tạo cơ hội.</Alert> : create ? <OpportunityEditor key={params.get('fresh') || 'default'} onSaved={close}/> : d && detail && caps.data && <>
      {selected === 'overview' && <>{editing ? <><OpportunityEditor opportunity={d} onSaved={() => setEditing(false)}/><Button onClick={() => { setEditing(false); void query.refetch(); }}>Đóng biểu mẫu</Button></> : <Panel title="Thông tin cơ hội" action={caps.data.canEdit && <Button onClick={() => setEditing(true)}>Sửa cơ hội</Button>}><Box component="dl" sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', sm: '1fr 1fr' }, gap: 2, m: 0 }}>{[['Phân loại dự án',classificationLabel(d.classification)],['Giá trị dự kiến', money(d.value)], ['Ngày chốt', businessDate(d.closeDate)], ['Dịch vụ', d.service], ['Đội kinh doanh', d.team], ['Đầu mối', d.contactName], ['Chức vụ', d.contactPosition], ['Điện thoại', d.contactPhone], ['Email', d.contactEmail], ['Yêu cầu', d.request], ['Ghi chú', d.note], ['Việc tiếp theo', d.nextAction], ['Hạn tiếp theo', businessDate(d.nextDate)]].map(([label, value]) => <Box key={label} sx={{ overflowWrap: 'anywhere' }}><Typography component="dt" variant="caption" color="text.secondary">{label}</Typography><Typography component="dd" sx={{ m: 0, fontSize: 14 }}>{value || '—'}</Typography></Box>)}</Box>{d.customerId && <Button component={RouterLink} to={'/sales/customers/' + d.customerId}>Mở khách hàng liên quan</Button>}<Divider sx={{ my: 1 }}/><RecordActions kind="opportunities" id={d.id} ownerId={d.ownerId} version={d.version} caps={caps.data}/></Panel>}<TransitionControls opportunity={d} capabilities={caps.data}/></>}
      {selected === 'intake' && <IntakeSection detail={detail} capabilities={caps.data}/>}{selected === 'survey' && <SurveySection opportunity={d} capabilities={caps.data}/>}{selected === 'quotes' && <QuoteSection detail={detail} capabilities={caps.data}/>}{selected === 'care' && <CareSection detail={detail} capabilities={caps.data}/>}{selected === 'negotiation' && <NegotiationSection opportunity={d} capabilities={caps.data}/>}{selected === 'results' && <><ResultSection opportunity={d} capabilities={caps.data}/><TransitionControls opportunity={d} capabilities={caps.data}/></>}{selected === 'history' && <HistoryPanel kind="opportunities" id={d.id}/>}
    </>}</Stack></Drawer>;
}
