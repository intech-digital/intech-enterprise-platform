import { OpportunityRegister, StageNavigation, type AlertRow, type RegisterPage } from './OpportunityRegister';
import { classificationLabel } from '../classification';
import ListFilters from '../ListFilters';
import { useEffect, useRef, useState } from 'react';
import { Link as RouterLink, Outlet, useNavigate, useOutletContext, useParams, useSearchParams } from 'react-router-dom';
import { Alert, Box, Button, Chip, Collapse, Divider, Drawer, MenuItem, Stack, Tab, Tabs, TextField, Typography } from '@mui/material';
import { useCapabilities, useCatalogs, useSalesQuery, queryString } from '../api';
import { openRecordDetails, recordDetailsStyle } from '../../recordDetails';
import type { Opportunity, OpportunityDetail, Page } from '../contracts';
import { DetailLink, Heading, HistoryPanel, Money, Pager, Panel, QueryState, RecordActions, sourceLabels, Stage, stageLabels, useNames } from '../shared';
import LoadingState from '../../LoadingState';
import { money, businessDate } from '../money';
import { useUrlFilter } from '../liveFilters';
import OpportunityEditor from './OpportunityEditor';
import AttachmentPanel from './AttachmentPanel';
import { IntakeSection, SurveySection, QuoteSection, CareSection, NegotiationSection, ResultSection, TransitionControls } from './WorkflowSections';

export default function Opportunities() {
  const [params, setParams] = useSearchParams();
  const page = Math.max(1, Number(params.get('page')) || 1);
  const search = useUrlFilter('search');
  const catalog = useCatalogs();
  const caps = useCapabilities();
  const board = params.get('view') === 'board';
  const advancedKeys = ['businessUnitId', 'classification', 'service', 'closeFrom', 'closeTo', 'archived'];
  const activeFilters = advancedKeys.filter(key => key === 'archived' ? params.get(key) === 'true' : !!params.get(key)).length;
  const [advanced, setAdvanced] = useState(activeFilters > 0);
  const listAnchor = useRef<HTMLDivElement>(null);
  const filters = { ...Object.fromEntries(params), page, size: 15 };
  for (const key of ['view', 'draft', 'fresh', 'tab']) delete (filters as Record<string, unknown>)[key];
  const recordParams = new URLSearchParams(params);
  for (const key of ['draft', 'fresh', 'tab']) recordParams.delete(key);
  const recordSearch = recordParams.size ? `?${recordParams}` : '';
  const registerSearch = new URLSearchParams(queryString({ ...filters, includeSummary: true }));
  registerSearch.delete('page');
  registerSearch.sort();
  const criteria = registerSearch.toString();
  const query = useSalesQuery<RegisterPage>(['opportunities', criteria, page], `/opportunities?${criteria}&page=${page}`,
    !board, false, key => key[2] === 'opportunities' && key[3] === criteria);
  const filter = (key: string, value: string) => {
    const next = new URLSearchParams(params);
    if (value) next.set(key, value); else next.delete(key);
    next.delete('page');
    setParams(next);
  };
  return <Stack gap={2}>
    <Heading title="Cơ hội & chăm sóc" actions={caps.data?.canCreate && <Button variant="contained" component={RouterLink} to={{ pathname: 'new', search: params.toString() }}>Thêm cơ hội</Button>}/>
    <Panel>
      <Stack gap={1.5}>
          <Stack direction="row" gap={1} flexWrap="wrap" alignItems="center">
            <TextField type="search" label="Tìm cơ hội" placeholder="Dự án, khách hàng, sale" value={search.value}
              onChange={event => search.setValue(event.target.value)} sx={{ width: { xs: '100%', sm: 255 } }}/>
            <TextField select label="Sắp xếp" value={params.get('sort') || 'updated'} onChange={event => filter('sort', event.target.value)} sx={{ minWidth: 150 }}>
              <MenuItem value="updated">Mới cập nhật</MenuItem><MenuItem value="value">Giá trị giảm dần</MenuItem><MenuItem value="close">Ngày chốt</MenuItem>
            </TextField>
          <Button variant="outlined" aria-expanded={advanced} aria-controls="opportunity-filters" onClick={() => setAdvanced(!advanced)}>
            Bộ lọc khác{activeFilters ? ` (${activeFilters})` : ''}
          </Button>
          <Button variant="outlined" onClick={() => filter('view', board ? '' : 'board')} sx={{ ml: { md: 'auto' } }}>{board ? 'Danh sách' : 'Pipeline'}</Button>
        </Stack>
        <Collapse in={advanced} id="opportunity-filters" unmountOnExit sx={{ pt: .5 }}>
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
        {!board && query.data && <StageNavigation groups={query.data.stages} selected={params.get('stage') || ''} onSelect={stage => {
          const next = new URLSearchParams(params);
          if (stage) next.set('stage', stage); else next.delete('stage');
          next.delete('activeOnly'); next.delete('page');
          setParams(next);
        }}/>}
        {!board && params.get('activeOnly') === 'true' && <Chip size="small" sx={{ alignSelf: 'flex-start' }} label="Đang theo, gồm chờ xác nhận" onDelete={() => filter('activeOnly', '')}/>}
        {!board && <>
          <QueryState pending={query.isPending} error={query.error} retry={query.refetch}/>
          {query.data && <Box ref={listAnchor} sx={{ position: 'relative', scrollMarginTop: { xs: 112, md: 72 } }}>
            {query.isPlaceholderData && <Box sx={{ position: 'absolute', zIndex: 1, top: 48, insetInline: 0, display: 'grid', justifyItems: 'center', pointerEvents: 'none' }}>
              <Box sx={{ px: 2, bgcolor: 'background.paper', borderRadius: 2, boxShadow: 2 }}><LoadingState compact label="Đang tải trang"/></Box>
            </Box>}
            <Box inert={query.isPlaceholderData} aria-busy={query.isPlaceholderData || undefined}
              sx={{ opacity: query.isPlaceholderData ? .55 : 1, transition: 'opacity 160ms ease',
                '@media (prefers-reduced-motion: reduce)': { transition: 'none' } }}>
              <OpportunityRegister data={query.data} search={recordSearch}/>
            </Box>
            <Pager page={query.data.pageNumber} size={query.data.pageSize} total={query.data.total} pending={query.isPlaceholderData} onPage={value => {
              const next = new URLSearchParams(params);
              next.set('page', String(value));
              setParams(next);
              listAnchor.current?.scrollIntoView({
                block: 'start', behavior: window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth',
              });
            }}/>
          </Box>}
        </>}
      </Stack>
    </Panel>
    {board && <>
      <QueryState pending={catalog.isPending} error={catalog.error} retry={catalog.refetch}/>
      <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', md: 'repeat(3,minmax(0,1fr))' }, gap: 2 }}>{catalog.data?.stages.map(stage => <PipelineColumn key={stage} stage={stage} filters={filters} search={recordSearch}/>)}</Box>
    </>}
    <Outlet context={!query.isPlaceholderData ? query.data?.alerts : undefined}/>
  </Stack>;
}
function PipelineColumn({ stage, filters, search }: { stage: string; filters: Record<string, string | number>; search: string }) {
  const query = useSalesQuery<Page<Opportunity>>(['pipeline', stage, filters], '/opportunities' + queryString({ ...filters, stage, page: 1, size: 5 }));
  return <Panel title={`${stageLabels[stage]}${query.data ? ' · ' + query.data.total : ''}`}>
    <QueryState pending={query.isPending} error={query.error} retry={query.refetch}/>
    {query.data?.items.map(d => <Box key={d.id} onClick={openRecordDetails} sx={{ ...recordDetailsStyle, py: 1, px: .75, borderBottom: '1px solid', borderColor: 'divider' }}>
      <DetailLink to={d.id + search}>{d.name}</DetailLink>
      <Typography variant="caption" display="block">{classificationLabel(d.classification)}</Typography>
      <Stack direction="row" justifyContent="space-between" gap={1}><Typography variant="caption"><Money value={d.value}/></Typography><Typography variant="caption" color="text.secondary">{businessDate(d.closeDate)}</Typography></Stack>
    </Box>)}
    {query.data?.total === 0 && <Typography color="text.secondary" variant="body2">Chưa có cơ hội ở giai đoạn này.</Typography>}
    <Button component={RouterLink} to={queryString({ ...filters, view: 'list', stage, page: 1 })}>Xem danh sách</Button>
  </Panel>;
}
const detailTabs = [['overview', 'Tổng quan'], ['intake', 'Tiếp nhận'], ['survey', 'Khảo sát'], ['quotes', 'Báo giá'], ['care', 'Chăm sóc'], ['negotiation', 'Thương thảo'], ['results', 'Kết quả'], ['history', 'Lịch sử']];
const attachmentStages: Record<string, string> = { intake: 'moi', survey: 'khao_sat', quotes: 'bao_gia', care: 'cham_soc', negotiation: 'thuong_thao', results: 'ket_thuc' };

export function OpportunityDrawer({ create = false, returnTo = '/sales/opportunities' }: { create?: boolean; returnTo?: string }) {
  const { id = '' } = useParams();
  const navigate = useNavigate();
  const [params, setParams] = useSearchParams();
  const selected = detailTabs.find(([value]) => value === params.get('tab'))?.[0] ?? 'overview';
  const [editing, setEditing] = useState(false);
  const paper = useRef<HTMLDivElement>(null);
  const historyTab = useRef<HTMLButtonElement>(null);
  const caps = useCapabilities(create ? undefined : 'opportunities', create ? undefined : id);
  const query = useSalesQuery<OpportunityDetail>(['opportunity', id], '/opportunities/' + id, !create);
  const names = useNames();
  const detail = query.data;
  const d = detail?.opportunity;
  const alerts = useOutletContext<AlertRow[] | undefined>()?.filter(alert => alert.opportunityId === id);
  useEffect(() => { if (paper.current) paper.current.scrollTop = 0; }, [id, selected]);
  const selectTab = (tab: string) => {
    setEditing(false);
    const next = new URLSearchParams(params);
    if (tab === 'overview') next.delete('tab'); else next.set('tab', tab);
    setParams(next);
  };
  const close = () => {
    const filters = new URLSearchParams(params);
    for (const key of ['draft', 'fresh', 'tab']) filters.delete(key);
    void navigate({ pathname: returnTo, search: filters.toString() });
  };
  if (create && !caps.data) return <QueryState pending error={caps.error}/>;
  return <Drawer anchor="right" open onClose={close} slotProps={{ paper: { ref: paper, sx: { width: { xs: '100%', md: 760 }, bgcolor: 'background.default' } } }}>
    <Box sx={{ position: 'sticky', top: 0, zIndex: 2, bgcolor: 'white', borderBottom: '1px solid', borderColor: 'divider', p: 2 }}>
      <Stack direction="row" justifyContent="space-between" alignItems="flex-start" gap={1}>
        <Box><Typography component="h2" variant={create ? 'h5' : 'h6'}>{create ? 'Tiếp nhận cơ hội mới' : d?.name || 'Chi tiết cơ hội'}</Typography>
          {d && <Typography variant="caption" color="text.secondary">{names.person(d.ownerId)} · {names.company(d.companyId)} · {businessDate(d.updatedAt)}</Typography>}
        </Box><Button onClick={close}>Đóng</Button>
      </Stack>
      {(create || d) && <Box mt={1}><Stage value={d?.stage || 'moi'}/></Box>}
      {!create && <Tabs value={selected} variant="scrollable" scrollButtons="auto" allowScrollButtonsMobile onChange={(_, tab: string) => selectTab(tab)} aria-label="Nghiệp vụ cơ hội">
        {detailTabs.map(([value, label]) => <Tab component="button" key={value} value={value} label={label} ref={value === 'history' ? historyTab : undefined}/>)}
      </Tabs>}
    </Box>
    <Stack p={2} gap={2}><QueryState pending={!create && query.isPending} error={query.error || caps.error}/>{create && caps.data && !caps.data.canCreate ? <Alert severity="error">Bạn chỉ có quyền xem; không thể tạo cơ hội.</Alert> : create ? <OpportunityEditor key={params.get('fresh') || 'default'} onSaved={close}/> : d && detail && caps.data && <>
      {selected === 'overview' && (editing ? <>
        <OpportunityEditor opportunity={d} onSaved={() => setEditing(false)}/>
        <Button onClick={() => { setEditing(false); void query.refetch(); }}>Đóng biểu mẫu</Button>
      </> : <Panel title="Thông tin cơ hội" action={caps.data.canEdit && <Button onClick={() => setEditing(true)}>Sửa cơ hội</Button>}>
        <Box component="dl" sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', sm: '1fr 1fr' }, gap: 2, m: 0 }}>
          {[['Khách hàng khi tiếp nhận', detail.intake?.customerName], ['Phân loại dự án', classificationLabel(d.classification)], ['Giá trị dự kiến', money(d.value)],
            ['Ngày chốt', businessDate(d.closeDate)], ['Dịch vụ', d.service], ['Đội kinh doanh', d.team],
            ['Nguồn cơ hội', sourceLabels[d.source] || d.source], ['Chi tiết nguồn', d.sourceDetail],
            ['Đầu mối', d.contactName], ['Chức vụ', d.contactPosition], ['Điện thoại', d.contactPhone],
            ['Email', d.contactEmail], ['Yêu cầu', d.request], ['Ghi chú', d.note],
            ['Việc tiếp theo', d.nextAction], ['Hạn tiếp theo', businessDate(d.nextDate)]].map(([label, value]) => <Box key={label} sx={{ overflowWrap: 'anywhere' }}>
            <Typography component="dt" variant="caption" color="text.secondary">{label}</Typography>
            <Typography component="dd" sx={{ m: 0, fontSize: 14 }}>{value || '—'}</Typography>
          </Box>)}
        </Box>
        {d.customerId && <Button component={RouterLink} to={'/sales/customers/' + d.customerId}>Mở khách hàng liên quan</Button>}
        <Divider sx={{ my: 1 }}/>
        <RecordActions kind="opportunities" id={d.id} companyId={d.companyId} businessUnitId={d.businessUnitId} ownerId={d.ownerId} version={d.version} caps={caps.data}/>
      </Panel>)}
      {selected === 'overview' && !editing && !!alerts?.length && <Panel title="Cảnh báo cần xử lý">
        <Stack component="ul" gap={.5} sx={{ m: 0, pl: 2.5 }}>
          {alerts.map(alert => <Typography component="li" key={alert.issueId} variant="body2">{alert.action}</Typography>)}
        </Stack>
      </Panel>}
      {selected === 'overview' && !editing && <HistoryPanel key={d.id + '-preview'} kind="opportunities" id={d.id} cares={detail.cares} onShowAll={() => {
        historyTab.current?.focus();
        selectTab('history');
      }}/>}
      {selected === 'overview' && <TransitionControls opportunity={d} capabilities={caps.data}/>}
      {selected === 'intake' && <IntakeSection detail={detail} capabilities={caps.data}/>}
      {selected === 'survey' && <SurveySection opportunity={d} capabilities={caps.data}/>}
      {selected === 'quotes' && <QuoteSection detail={detail} capabilities={caps.data}/>}
      {selected === 'care' && <CareSection detail={detail} capabilities={caps.data}/>}
      {selected === 'negotiation' && <NegotiationSection opportunity={d} capabilities={caps.data}/>}
      {selected === 'results' && <><ResultSection opportunity={d} capabilities={caps.data}/><TransitionControls opportunity={d} capabilities={caps.data}/></>}
      {selected === 'history' && <HistoryPanel key={d.id + '-history'} kind="opportunities" id={d.id} cares={detail.cares}/>}
      {!editing && selected !== 'history' && <AttachmentPanel key={d.id + ':' + selected}
        id={d.id} stage={attachmentStages[selected]} canEdit={caps.data.canEdit}
        uploadStage={attachmentStages[selected] ?? (Object.values(attachmentStages).includes(d.stage) ? d.stage : 'ket_thuc')}/>}
    </>}</Stack></Drawer>;
}
