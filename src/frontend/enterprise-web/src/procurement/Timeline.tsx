import { useState } from 'react';
import { Alert, Button, Chip, Stack, Tab, Tabs, TextField } from '@mui/material';
import { permits, query, useProcurement, type Page } from './api';
import { useSearchParams } from 'react-router-dom';
import { isFromDashboard, useKept } from '../ui';
import { choice, date, DetailDrawer, number, PageHeader, Pagination, Pending, Pick, Register } from './shared';
import { useProcurementContext } from './Workspace';
import OrderTimeline from './OrderTimeline';
import { opensOrders } from './orderModel';
import SigningTimeline from './SigningTimeline';
import { stages, timelineStatuses, type TimelineItem } from './timelineLabels';
import { ProposalDeliveryLines, ProposalReference } from './Proposals';

type Surface = 'orders' | 'fulfillment' | 'signing';

export default function Timeline() {
  const { project, projects, company, unit, projectType } = useProcurementContext();
  const [params] = useSearchParams();
  const linked = isFromDashboard(params);
  const none = linked ? '' : undefined;
  const [status, setStatus] = useKept('timeline.status', '', none);
  const [search, setSearch] = useKept('timeline.search', '', none);
  const [term, setTerm] = useKept('timeline.term', '', none);
  const [offset, paginate] = useState(0);
  const [timelineView, setView] = useState(linked && params.get('step') === 'receive' ? 'receive' : 'open');
  const [expanded, expand] = useState('');
  const canSignRead = (project ? [project] : projects).some(row => permits(row, 'report.read', true));
  const canRead = (project ? [project] : projects).some(row => permits(row, 'report.read', true) && permits(row, 'proposal.read'));
  const showOrders = (project ? [project] : projects).some(opensOrders);
  // What people follow every day comes first; a link to a signing round or from the dashboard opens its own tab.
  const [chosen, setSurface] = useState<Surface | undefined>(linked ? 'fulfillment' : params.get('round') ? 'signing' : undefined);
  const surface = chosen === 'orders' && !showOrders || !chosen ? showOrders ? 'orders' : 'signing' : chosen;
  const result = useProcurement<Page<TimelineItem> & { asOf: string }>(canRead && surface === 'fulfillment' ? '/reports/dashboard' + query({
    timelineOnly: true, timelineStatus: status, projectId: project?.id, companyId: company, unitId: unit, projectType, timelineView, search: term, offset,
  }) : null);

  const selected = result.data?.items.find(row => row.id === expanded);
  return <Stack gap={2}>
    <PageHeader title="Timeline">{surface === 'fulfillment' && result.data && 'Tiến độ tính đến ' + date(result.data.asOf)}</PageHeader>
    {canSignRead && <Tabs value={surface} onChange={(_, value: typeof surface) => setSurface(value)} aria-label="Theo dõi mua hàng" variant="scrollable">
      {showOrders && <Tab value="orders" label="Theo đơn hàng"/>}
      {canRead && <Tab value="fulfillment" label="Tiến độ mua hàng"/>}
      <Tab value="signing" label="Quy trình ký duyệt"/>
    </Tabs>}
    {canSignRead && surface === 'orders' && <OrderTimeline/>}
    {canSignRead && surface === 'signing' && <SigningTimeline/>}
    {surface === 'fulfillment' && canRead && <>
      <Tabs value={timelineView} onChange={(_, value: string) => { setView(value); paginate(0); }} variant="scrollable" scrollButtons="auto" aria-label="Trạng thái xử lý">
        <Tab value="mine" label="Chờ tôi xử lý"/><Tab value="open" label="Đang xử lý"/><Tab value="receive" label="Chờ xác nhận nhận hàng"/>
        <Tab value="done" label="Đã nhận đủ hàng"/><Tab value="all" label="Tất cả"/>
      </Tabs>
      <Stack component="form" direction={{ xs: 'column', sm: 'row' }} gap={2} flexWrap="wrap" onSubmit={event => {
        event.preventDefault();
        setTerm(search.trim());
        paginate(0);
      }}>
        <TextField label="Tìm công trình hoặc số đề xuất" type="search" size="small" value={search} onChange={event => {
          setSearch(event.target.value);
          if (!event.target.value) { setTerm(''); paginate(0); }
        }} slotProps={{ htmlInput: { maxLength: 120 } }}/>
        <Button type="submit" variant="outlined">Tìm kiếm</Button>
        <Pick label="Tình trạng" value={status} set={value => { setStatus(value); paginate(0); }}
          choices={Object.entries(timelineStatuses).map(([key, [label]]) => choice(key, label))} all="Tất cả tình trạng"/>
      </Stack>
      <Pending loading={result.isPending} error={result.error} retry={() => void result.refetch()}/>
      {result.data && <>
        <Register sticky title="Đề xuất theo công đoạn" rows={result.data.items} rowKey={row => row.id}
          headings={['Đề xuất', 'Dự án', 'Ngày đề xuất', 'Người lập', 'Mua hàng', 'Công đoạn hiện tại', 'Tiến độ', 'Đã giao / số dòng', 'Ngày cần gần nhất', 'Chi tiết']}
          render={row => {
            const state = timelineStatuses[row.status];
            const tab = row.stage === 'CompareSuppliers' || row.stage === 'ApprovePrices' ? 'quote'
              : ['PlaceOrder', 'AwaitDelivery', 'ConfirmReceipt', 'Complete'].includes(row.stage) ? 'tracking' : undefined;
            return [<ProposalReference key="proposal" id={row.id} revision={row.revisionId} tab={tab} label={row.number ?? 'Xem đề xuất'}/>,
              row.projectName, date(row.businessDate), row.author, row.buyers?.join(', ') || '—', stages[row.stage],
              <Chip key="status" size="small" label={state[0]} color={state[1]} variant="outlined"/>, number(row.deliveredCount) + '/' + number(row.lineCount), date(row.neededOn),
              <Button size="small" aria-expanded={expanded === row.id} onClick={() => expand(expanded === row.id ? '' : row.id)}>Dòng vật tư</Button>];
          }}/>
        <DetailDrawer open={Boolean(selected)} title={'Vật tư của ' + (selected?.number ?? 'đề xuất')} close={() => expand('')} wide>
          {selected && <ProposalDeliveryLines key={selected.id} id={selected.id} revision={selected.revisionId}/>}
        </DetailDrawer>
        <Pagination count={result.data.count} offset={offset} change={paginate}/>
      </>}
    </>}
    {!canSignRead && <Alert severity="info">Chưa có công trình được cấp quyền xem tiến độ.</Alert>}
  </Stack>;
}
