import { useEffect, useState, type ReactNode } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Box, Button, Checkbox, Chip, Stack, TextField, Typography } from '@mui/material';
import { permits, query, useProcurement, type Page } from './api';
import { choice, CommandForm, DetailButton, DetailDrawer, ExportButton, money, number, Pagination, Pending, Pick, procLink, Register, Section } from './shared';
import { useProcurementContext } from './Workspace';
import { Mark, OrderView, PaperCommands, type OrderDetail } from './OrderChecklist';
import { checkStates, orderKey, orderLink, orderName, paperActions, paperStates, paperSummary, payments, progress, shortName, shownChecks, type CheckStatus, type SupplierOrder } from './orderModel';
import { useKept } from '../ui';
import { StatusIndicator } from '../ui/feedback';
import type { StepState } from '../ui/progress';
import { srOnly } from '../ui/tokens';

const views = { all: 'Tất cả', mine: 'Chờ tôi xác nhận', missing: 'Thiếu chứng từ', nofile: 'Đã có, chưa có tệp', receiving: 'Chờ kỹ sư nhận đủ', unsent: 'Chưa bàn giao', accounting: 'Chờ kế toán', records: 'Chờ admin', returned: 'Bị trả lại', done: 'Hoàn tất hồ sơ' };
type View = keyof typeof views;
const marks: Record<CheckStatus, StepState> = { have: 'done', missing: 'current', later: 'waiting', none: 'waiting', optional: 'waiting' };

export function Papers({ order }: { order: { checklist: SupplierOrder['checklist']; missing: string[] } }) {
  return <Stack gap={.5} sx={{ minWidth: 250 }}>
    <Typography variant="body2" fontWeight={650} color={order.missing.length ? 'warning.dark' : undefined}>
      {paperSummary(order)}</Typography>
    <Box component="ul" sx={{ m: 0, p: 0, listStyle: 'none', display: 'flex', flexWrap: 'wrap', columnGap: 1.25, rowGap: .25 }}>
      {shownChecks(order).map(row => <Stack component="li" key={row.kind} direction="row" gap={.5} alignItems="center" title={row.name + ': ' + checkStates[row.status][0]}>
        <Mark state={marks[row.status]} size={16}/>
        <Typography component="span" variant="caption" sx={{ whiteSpace: 'nowrap', fontWeight: row.status === 'missing' ? 650 : 400, color: row.status === 'missing' ? 'warning.dark' : row.status === 'have' ? 'text.primary' : 'text.secondary' }}>
          {shortName(row)}<Box component="span" sx={srOnly}>: {checkStates[row.status][0]}</Box></Typography>
      </Stack>)}
    </Box>
  </Stack>;
}

/** The open order lives in the address, so other screens can link to it and "back" keeps the list. */
export function useOrderParam(): [string, (key: string) => void] {
  const [params, setParams] = useSearchParams();
  const wanted = params.get('order') ?? '';
  return [/^[\da-f-]{36}:[\da-f-]{36}$/i.test(wanted) ? wanted : '', key => {
    const next = new URLSearchParams(params);
    if (key) next.set('order', key); else next.delete('order');
    setParams(next, { replace: true, preventScrollReset: true });
  }];
}

export function OrderDrawer({ open, close, rows }: { open: string; close: () => void; rows: SupplierOrder[] }) {
  const [proposal, supplier] = open.split(':');
  const detail = useProcurement<OrderDetail>(open ? '/supplier-orders/' + proposal + '/' + supplier : null);
  // The title follows the newest data, for example right after the order number is saved.
  const shown = open ? rows.find(row => orderKey(row) === open) ?? detail.data?.order : undefined;
  return <DetailDrawer open={Boolean(open)} wide title={shown ? orderName(shown) : 'Đơn hàng'} subtitle={shown?.projectName} close={close}>
    {open && <OrderView key={open} proposal={proposal} supplier={supplier}/>}
  </DetailDrawer>;
}

/** Says for many orders at once whether they need a kind of paper. */
function BulkNeed({ orders, done }: { orders: SupplierOrder[]; done: () => void }) {
  const [kind, setKind] = useState('contract');
  const [needed, setNeeded] = useState('true');
  return <CommandForm label={`Áp dụng cho ${orders.length} đơn`} inline onDone={done} disabled={!kind || !needed}
    request={() => ({ path: '/supplier-orders/needs', method: 'PUT', body: { kind, needed: needed === 'true',
      orders: orders.map(row => ({ proposalId: row.proposalId, supplierId: row.supplierId, expectedVersion: row.version })) } })}>
    <Pick label="Loại chứng từ" value={kind} set={setKind} choices={orders[0].checklist.map(row => choice(row.kind, row.name))}/>
    <Pick label="Các đơn đã chọn" value={needed} set={setNeeded} choices={[choice('true', 'Cần có'), choice('false', 'Không áp dụng')]}/>
  </CommandForm>;
}

export function OrderTitle({ order, open, children }: { order: SupplierOrder; open: () => void; children?: ReactNode }) {
  return <Stack alignItems="flex-start" sx={{ minWidth: { xs: 150, md: 190 } }}><DetailButton onClick={open}>{orderName(order)}</DetailButton>
    <Typography variant="caption" color="text.secondary">{order.projectName}{order.code && ' · ' + order.supplier}</Typography>{children}</Stack>;
}

/** The supplier orders of one proposal, so a buyer can go straight from the lines to the checklist. */
export function ProposalOrders({ id }: { id: string }) {
  const [offset, setOffset] = useState(0);
  const result = useProcurement<Page<SupplierOrder>>('/supplier-orders' + query({ proposalId: id, offset }));
  if (result.data?.count === 0) return null;
  return <Section title="Đơn hàng và chứng từ">
    <Pending loading={result.isPending} error={result.error} retry={() => void result.refetch()}/>
    {result.data && <>
      <Register title="Đơn hàng của đề xuất" compact rows={result.data.items} rowKey={orderKey} headings={['Đơn hàng', 'Chứng từ', 'Giao / nhận', '']}
        render={row => [<Stack key="order" sx={{ minWidth: 160 }}><Typography variant="body2" fontWeight={650}>{orderName(row)}</Typography>
          {row.code && <Typography variant="caption" color="text.secondary">{row.supplier}</Typography>}</Stack>,
          <Papers key="papers" order={row}/>, progress(row), procLink(orderLink(row), 'Mở bảng kiểm', true)]}/>
      <Pagination count={result.data.count} offset={offset} change={setOffset}/>
    </>}
  </Section>;
}

function Confirmation({ label, value, none }: { label: string; value: string; none?: boolean }) {
  const [text, tone] = none ? ['Không áp dụng', 'neutral' as const] : paperStates[value] ?? [value, 'neutral' as const];
  return <Stack direction="row" gap={.75} alignItems="center"><Typography component="span" variant="caption" color="text.secondary" sx={{ width: 46, flex: 'none' }}>{label}</Typography>
    <StatusIndicator tone={tone}>{text}</StatusIndicator></Stack>;
}

export default function SupplierOrders() {
  const { project, company, unit, projectType, projects } = useProcurementContext();
  const [view, setView] = useKept<View>('orders.view', 'all');
  const [missing, setMissing] = useKept('orders.missing', '');
  const [search, setSearch] = useKept('orders.search', '');
  const [term, setTerm] = useKept('orders.term', '');
  const [offset, setOffset] = useState(0);
  const [selected, select] = useState<string[]>([]);
  const [open, setOpen] = useOrderParam();
  const [params, setParams] = useSearchParams();
  // A message about several orders opens the list on exactly those orders.
  const show = params.get('show');
  useEffect(() => {
    if (!show) return;
    if (show in views) { setView(show as View); setMissing(''); setSearch(''); setTerm(''); setOffset(0); }
    const next = new URLSearchParams(params);
    next.delete('show');
    setParams(next, { replace: true });
  }, [show, params, setParams, setView, setMissing, setSearch, setTerm]);
  const scope = { projectId: project?.id, companyId: company, unitId: unit, projectType };
  const result = useProcurement<Page<SupplierOrder> & { summary: Record<View, number>; missingKinds: { key: string; name: string; count: number }[] }>(
    '/supplier-orders' + query({ ...scope, search: term, view, missing, offset }), true, { keepPrevious: true });
  const rows = result.data?.items ?? [];
  const actionable = (order: SupplierOrder) => order.canWrite || Object.values(paperActions([order])).some(list => list.length > 0);
  const picking = rows.some(actionable);
  const chosen = rows.filter(row => selected.includes(orderKey(row)));
  const writable = chosen.filter(row => row.canWrite);
  const move = (value: number) => { setOffset(value); select([]); };
  const lacking = (result.data?.missingKinds ?? []).map(row => choice(row.key, `${row.name} (${number(row.count)})`));
  if (missing && !lacking.some(row => row.id === missing)) lacking.push(choice(missing, 'Loại đã chọn (0)'));
  return <Section title="Theo đơn hàng">
    <Stack component="form" direction={{ xs: 'column', sm: 'row' }} gap={1.5} flexWrap="wrap" onSubmit={event => { event.preventDefault(); setTerm(search.trim()); move(0); }}>
      <TextField size="small" type="search" label="Tìm mã đơn, NCC, dự án, số chứng từ" value={search} sx={{ minWidth: { sm: 320 } }} slotProps={{ htmlInput: { maxLength: 120 } }}
        onChange={event => { setSearch(event.target.value); if (!event.target.value) { setTerm(''); move(0); } }}/>
      <Button type="submit" variant="outlined">Tìm kiếm</Button>
      <Box sx={{ minWidth: { sm: 230 }, display: 'grid' }}><Pick label="Thiếu loại chứng từ" value={missing} set={value => { setMissing(value); move(0); }} choices={lacking} all="Mọi loại"/></Box>
      {(project ? [project] : projects).some(row => permits(row, 'report.export')) &&
        <ExportButton path={'/supplier-orders/export' + query(scope)} name="Don hang va chung tu.xlsx">Xuất Excel</ExportButton>}
    </Stack>
    {result.data && <Stack direction="row" flexWrap="wrap" gap={.75} aria-label="Lọc đơn hàng">
      {(Object.keys(views) as View[]).filter(key => key === 'all' || key === 'missing' || key === view || result.data!.summary[key] > 0).map(key => <Chip key={key} size="small" label={`${views[key]} (${number(result.data!.summary[key])})`} aria-pressed={view === key}
        variant={view === key ? 'filled' : 'outlined'} color={view === key ? 'primary' : 'default'} onClick={() => { setView(key); move(0); }}/>)}
    </Stack>}
    <Pending loading={result.isPending} error={result.error} retry={() => void result.refetch()}/>
    {chosen.length > 0 && <Stack gap={1} sx={{ p: 1.25, borderRadius: 1, bgcolor: 'action.hover' }}>
      <Typography variant="body2" role="status">Đã chọn {chosen.length} đơn hàng</Typography>
      <PaperCommands key={chosen.map(orderKey).join()} papers={paperActions(chosen)} done={() => select([])}/>
      {writable.length > 0 && <BulkNeed orders={writable} done={() => select([])}/>}
    </Stack>}
    {result.data && <>
      <Register title="Tổng hợp đơn hàng" sticky compact rows={rows} rowKey={orderKey} stickyFirst={!picking}
        headings={[...(picking ? ['Chọn'] : []), 'Đơn hàng', 'Chứng từ', 'Giao / nhận', 'Xác nhận hồ sơ', 'Thanh toán']}
        render={row => [
          ...(picking ? [<Checkbox key="pick" size="small" checked={selected.includes(orderKey(row))} disabled={!actionable(row)}
            slotProps={{ input: { 'aria-label': 'Chọn đơn ' + orderName(row) } }}
            onChange={event => select(list => event.target.checked ? [...list, orderKey(row)] : list.filter(item => item !== orderKey(row)))}/>] : []),
          <OrderTitle key="code" order={row} open={() => setOpen(orderKey(row))}>
            {!row.code && <Typography variant="caption" color="text.secondary">Chưa đủ thông tin tạo mã</Typography>}
            {row.duplicate && <Typography variant="caption" color="error.main">Trùng mã với đơn khác</Typography>}</OrderTitle>,
          <Papers key="papers" order={row}/>, progress(row),
          <Stack key="confirm" gap={.5}><Confirmation label="Kế toán" value={row.accounting}/>
            <Confirmation label="Admin" value={row.records} none={row.records === 'empty' && row.checklist.some(item => item.kind === 'quality' && item.status === 'none')}/></Stack>,
          !row.moneyVisible || !row.payment ? '—' : <Stack key="payment"><StatusIndicator tone={payments[row.payment][1]}>{payments[row.payment][0]}</StatusIndicator>
            {row.payment !== 'paid' && <Typography variant="caption" color="text.secondary">Còn {money((row.total ?? 0) - (row.paid ?? 0))}</Typography>}</Stack>,
        ]}/>
      <Pagination count={result.data.count} offset={offset} change={move}/>
    </>}
    <OrderDrawer open={open} close={() => setOpen('')} rows={rows}/>
  </Section>;
}
