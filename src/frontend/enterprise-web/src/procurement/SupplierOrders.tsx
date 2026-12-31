import { useEffect, useState, type ReactNode } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Box, Button, Checkbox, Chip, Dialog, DialogActions, DialogContent, DialogTitle, Stack, TextField, Typography } from '@mui/material';
import { permits, query, useProcurement, type Page } from './api';
import { choice, CommandForm, date, DetailButton, DetailDrawer, ExportButton, money, number, Pagination, Pending, Pick, procLink, Register, Section } from './shared';
import { useProcurementContext } from './Workspace';
import { Mark, OrderView, PaperCommands, type OrderDetail } from './OrderChecklist';
import { checkStates, lacksReceiver, orderKey, orderLink, orderName, paperActions, paperState, paperSummary, partyName, type PaperReceivers, type Party, payments, progress, shortName, shownChecks, type CheckStatus, type SupplierOrder } from './orderModel';
import { useKept } from '../ui';
import { StatusIndicator, useToast } from '../ui/feedback';
import type { StepState } from '../ui/progress';
import { srOnly } from '../ui/tokens';

const views = { all: 'Tất cả', mine: 'Chờ tôi xác nhận', missing: 'Thiếu chứng từ', nofile: 'Đã có, chưa có tệp', receiving: 'Chờ kỹ sư nhận đủ', unsent: 'Chờ mua hàng bàn giao', accounting: 'Chờ kế toán xác nhận', records: 'Chờ admin xác nhận', returned: 'Bị trả lại', done: 'Hoàn tất hồ sơ' };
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

function Confirmation({ party, value, none, lonely }: { party: Party; value: string; none?: boolean; lonely: boolean }) {
  const [text, tone] = none ? ['Không áp dụng', 'neutral' as const] : paperState(value, party);
  return <Stack direction="row" gap={.75} alignItems="flex-start"><Typography component="span" variant="caption" color="text.secondary" sx={{ width: 46, flex: 'none', lineHeight: '22px' }}>{partyName[party]}</Typography>
    <Box><StatusIndicator tone={tone}>{text}</StatusIndicator>
      {lonely && <Typography variant="caption" color="error.main" component="div">Chưa có người nhận</Typography>}</Box></Stack>;
}

type PaperStep = 'send' | 'confirm';
const stepPapers = (order: SupplierOrder, step: PaperStep) => {
  const papers = paperActions([order]);
  return step === 'send' ? { ...papers, accounting: [], records: [] } : { ...papers, send: [] };
};

/** Shows what is handed over or confirmed before it is saved, because a confirmation cannot be taken back. */
function PaperDialog({ order, step, receivers, close }: { order: SupplierOrder; step: PaperStep; receivers: PaperReceivers[]; close: () => void }) {
  const notify = useToast();
  const papers = stepPapers(order, step);
  const all = [...papers.send, ...papers.accounting, ...papers.records];
  if (!all.length) return null;
  return <Dialog open onClose={close} fullWidth maxWidth="sm" aria-labelledby="order-papers-title">
    <DialogTitle id="order-papers-title">{step === 'send' ? 'Bàn giao chứng từ' : 'Xác nhận đã nhận chứng từ'}
      <Typography variant="body2" color="text.secondary">{orderName(order)} · {order.projectName}</Typography></DialogTitle>
    <DialogContent><Stack gap={2}>
      {(['accounting', 'records'] as const).filter(party => all.some(row => row.party === party)).map(party => {
        const names = receivers.find(row => row.projectId === order.projectId && row.party === party)?.names;
        return <Box key={party}>
          <Typography variant="body2" fontWeight={650}>{partyName[party]} nhận</Typography>
          {step === 'send' && names && <Typography variant="body2" color={names.length ? 'text.secondary' : 'error.main'}>
            {names.length ? 'Người nhận: ' + names.join(', ') + '.' : 'Chưa có người nhận. Quản trị ERP cần cấp quyền xác nhận ở dự án này. Vẫn bàn giao trước được.'}</Typography>}
          <Box component="ul" sx={{ m: 0, mt: .5, pl: 2.5 }}>{all.filter(row => row.party === party).map(row => <Typography key={row.id} component="li" variant="body2" sx={{ overflowWrap: 'anywhere' }}>
            {[row.kindName, row.number, row.issuedOn && date(row.issuedOn), row.amount != null && money(row.amount), row.files ? `${row.files} tệp` : 'Chưa có tệp', row.state === 'returned' && 'Đã bị trả lại'].filter(Boolean).join(' · ')}</Typography>)}</Box>
        </Box>;
      })}
      <PaperCommands reviewed papers={papers} done={() => { close(); notify(step === 'send' ? 'Đã bàn giao chứng từ.' : 'Đã lưu kết quả nhận chứng từ.'); }}/>
    </Stack></DialogContent>
    <DialogActions><Button onClick={close}>Đóng</Button></DialogActions>
  </Dialog>;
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
  const result = useProcurement<Page<SupplierOrder> & { summary: Record<View, number>; missingKinds: { key: string; name: string; count: number }[]; receivers: PaperReceivers[] }>(
    '/supplier-orders' + query({ ...scope, search: term, view, missing, offset }), true, { keepPrevious: true });
  const rows = result.data?.items ?? [];
  const receivers = result.data?.receivers ?? [];
  const [acting, setActing] = useState<{ key: string; step: PaperStep }>();
  const target = acting && rows.find(row => orderKey(row) === acting.key);
  const actionable = (order: SupplierOrder) => order.canWrite || Object.values(paperActions([order])).some(list => list.length > 0);
  const lonely = (order: SupplierOrder, party: Party) => lacksReceiver(order, party, receivers) && order.canWrite
    && order.documents.some(row => row.party === party && row.state !== 'received');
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
          <Stack key="confirm" gap={.5}><Confirmation party="accounting" value={row.accounting} lonely={lonely(row, 'accounting')}/>
            <Confirmation party="records" value={row.records} lonely={lonely(row, 'records')} none={row.records === 'empty' && row.checklist.some(item => item.kind === 'quality' && item.status === 'none')}/>
            <Stack direction="row" flexWrap="wrap" gap={.75}>{(['send', 'confirm'] as const).map(step => {
              const count = Object.values(stepPapers(row, step)).flat().length;
              return count > 0 && <Button key={step} size="small" variant="outlined" sx={{ whiteSpace: 'nowrap' }} onClick={() => setActing({ key: orderKey(row), step })}>
                {step === 'send' ? 'Bàn giao' : 'Xác nhận'} {count} chứng từ</Button>;
            })}</Stack></Stack>,
          !row.moneyVisible || !row.payment ? '—' : <Stack key="payment"><StatusIndicator tone={payments[row.payment][1]}>{payments[row.payment][0]}</StatusIndicator>
            {row.payment !== 'paid' && <Typography variant="caption" color="text.secondary">Còn {money((row.total ?? 0) - (row.paid ?? 0))}</Typography>}</Stack>,
        ]}/>
      <Pagination count={result.data.count} offset={offset} change={move}/>
    </>}
    <OrderDrawer open={open} close={() => setOpen('')} rows={rows}/>
    {target && <PaperDialog order={target} step={acting.step} receivers={receivers} close={() => setActing(undefined)}/>}
  </Section>;
}
