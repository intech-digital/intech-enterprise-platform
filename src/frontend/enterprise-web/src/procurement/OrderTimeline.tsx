import { useState } from 'react';
import { Box, Button, Stack, TextField, Typography } from '@mui/material';
import { permits, query, useProcurement, type Page } from './api';
import { number, Pagination, Pending, Register, Section } from './shared';
import { useProcurementContext } from './Workspace';
import { Mark } from './OrderChecklist';
import { OrderDrawer, OrderTitle, useOrderParam } from './SupplierOrders';
import { orderKey, orderSteps, type OrderStep, type SupplierOrder } from './orderModel';
import { StatTile, TileGrid, useKept, type Tone } from '../ui';

const views = {
  all: 'Tất cả đơn hàng', papers: 'Chưa đủ hợp đồng', payment: 'Chưa trả đủ tiền', delivery: 'Chưa giao đủ', late: 'Trễ giao hàng',
  receiving: 'Chờ kỹ sư nhận', closing: 'Chưa xong hồ sơ', finished: 'Hoàn tất',
};
const explained: Partial<Record<keyof typeof views, string>> = { papers: 'Chưa ghi đủ hợp đồng hoặc báo giá có dấu', closing: 'Đã nhận đủ hàng, hồ sơ chưa xong' };
type View = keyof typeof views;
const tones: Partial<Record<View, Tone>> = { late: 'danger', payment: 'warning', receiving: 'warning', closing: 'warning', finished: 'success' };
const headings = ['Đơn hàng', '1. Hợp đồng', '2. Thanh toán', '3. Giao hàng', '4. Kỹ sư nhận', '5. Hồ sơ, CO/CQ'];
const stateText: Record<OrderStep['state'], string> = { done: 'Xong', current: 'Đang vướng', rejected: 'Trễ', waiting: 'Chưa tới' };

function StepCell({ step }: { step: OrderStep }) {
  return <Stack direction="row" gap={1} alignItems="center" sx={{ minWidth: 104 }} title={step.title + ': ' + stateText[step.state]}>
    <Mark state={step.state}/>
    <Box><Typography variant="body2" sx={{ lineHeight: 1.35, fontWeight: step.state === 'current' || step.state === 'rejected' ? 600 : 400,
      color: step.state === 'rejected' ? 'error.main' : step.state === 'waiting' ? 'text.secondary' : 'text.primary' }}>{step.detail}</Typography>
      {step.note && <Typography variant="caption" component="div" sx={{ lineHeight: 1.35, whiteSpace: 'nowrap', color: step.state === 'rejected' ? 'error.main' : 'text.secondary' }}>{step.note}</Typography>}</Box>
  </Stack>;
}

/** Every supplier order with the five steps the director follows. A tile shows only the orders that wait for that step. */
export default function OrderTimeline() {
  const { project, company, unit, projectType, projects } = useProcurementContext();
  const [view, setView] = useKept<View>('order-timeline.view', 'all');
  const [search, setSearch] = useKept('order-timeline.search', '');
  const [term, setTerm] = useKept('order-timeline.term', '');
  const [offset, setOffset] = useState(0);
  const [open, setOpen] = useOrderParam();
  const result = useProcurement<Page<SupplierOrder> & { summary: Record<View, number> }>('/supplier-orders' + query({ projectId: project?.id, companyId: company,
    unitId: unit, projectType, search: term, view, offset }), true, { keepPrevious: true });
  const money = (project ? [project] : projects).some(row => permits(row, 'price.read') && permits(row, 'payment.read'));
  const rows = result.data?.items ?? [];
  const choose = (value: View) => { setView(value === view ? 'all' : value); setOffset(0); };
  return <Section title="Tiến độ từng đơn hàng">
    <Pending loading={result.isPending} error={result.error} retry={() => void result.refetch()}/>
    {result.data && <TileGrid label="Đơn hàng đang vướng ở đâu" columns={money ? 8 : 6}>
      {(Object.keys(views) as View[]).filter(key => money || key !== 'payment' && key !== 'finished').map(key => <StatTile key={key} minor label={views[key]} value={result.data!.summary[key]}
        tone={result.data!.summary[key] ? tones[key] : undefined} selected={view === key} onClick={() => choose(key)}/>)}
    </TileGrid>}
    <Stack component="form" direction={{ xs: 'column', sm: 'row' }} gap={1.5} alignItems={{ sm: 'center' }} sx={{ mt: .5 }} onSubmit={event => { event.preventDefault(); setTerm(search.trim()); setOffset(0); }}>
      <TextField size="small" type="search" label="Tìm mã đơn, NCC, dự án" value={search} sx={{ minWidth: { sm: 320 } }} slotProps={{ htmlInput: { maxLength: 120 } }}
        onChange={event => { setSearch(event.target.value); if (!event.target.value) { setTerm(''); setOffset(0); } }}/>
      <Button type="submit" variant="outlined">Tìm kiếm</Button>
      {result.data && <Typography variant="body2" color="text.secondary" role="status">{explained[view] ?? views[view]}: {number(result.data.summary[view])} đơn. Bấm vào đơn để xem chi tiết.</Typography>}
    </Stack>
    {result.data && <>
      <Register title="Tiến độ đơn hàng" sticky compact rows={rows} rowKey={orderKey} headings={headings}
        render={row => [<OrderTitle key="order" order={row} open={() => setOpen(orderKey(row))}>
          {row.finished && <Typography variant="caption" color="success.main" fontWeight={650}>Hoàn tất</Typography>}</OrderTitle>,
          ...orderSteps(row).map(step => <StepCell key={step.key} step={step}/>)]}/>
      <Box component="p" sx={{ m: 0 }}><Typography component="span" variant="caption" color="text.secondary">Các bước độc lập với nhau: thiếu hợp đồng không chặn thanh toán hay giao hàng.
        {money && ' “Hoàn tất” là đã trả đủ tiền, nhận đủ hàng và xong hồ sơ.'}</Typography></Box>
      <Pagination count={result.data.count} offset={offset} change={setOffset}/>
    </>}
    <OrderDrawer open={open} close={() => setOpen('')} rows={rows}/>
  </Section>;
}
