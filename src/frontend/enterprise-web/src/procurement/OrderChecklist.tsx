import { useRef, useState, type ReactNode } from 'react';
import { Alert, Box, Button, Checkbox, Chip, FormControlLabel, IconButton, Stack, SvgIcon, Tab, Tabs, TextField, Tooltip, Typography } from '@mui/material';
import { useIsMutating, useMutation, useQueryClient } from '@tanstack/react-query';
import { command, query, uploadDocument, useProcurement } from './api';
import { fitFile, PickFiles } from './uploads';
import { ImagePreview, isPreviewImage } from '../ImagePreview';
import { CommandForm, date, DecimalField, ExportButton, money, number, Pending, procLink, RecordFacts, Register, Section } from './shared';
import { Documents } from './Documents';
import { ConfirmDialog, EmptyState, StatusIndicator, useToast } from '../ui/feedback';
import { ActivityTimeline, type StepState } from '../ui/progress';
import { color } from '../ui/tokens';
import { when } from '../accounts/audit-labels';
import { checkCount, checkStates, eventText, haveLock, lacksFile, orderSteps, paperActions, paperState, partyName, progress, shownChecks,
  type OrderCheck, type OrderEvent, type OrderPaper, type Party, type SupplierOrder } from './orderModel';

export interface OrderDetail {
  order: SupplierOrder; history: OrderEvent[]; receivers: Record<Party, string[]> | null;
  lines: { id: string; code: string | null; description: string; unit: string | null; requested: number | null; received: number | null; complete: boolean; orderedOn: string | null; deliveredOn: string | null }[];
  receipts: { id: string; confirmedAt: string | null; confirmedBy: string | null; note: string | null; files: number; lines: number;
    evidence: { id: string; targetId: string; name: string; contentType: string }[] }[];
}
type Receipts = OrderDetail['receipts'];
type Request = Parameters<typeof command>[0];

function State({ value, party }: { value: string; party: Party }) {
  const [label, tone] = paperState(value, party);
  return <StatusIndicator tone={tone}>{label}</StatusIndicator>;
}

export function PaperCommands({ papers, done, reviewed }: { papers: ReturnType<typeof paperActions>; done?: () => void; /** The papers are listed next to the button, so it does not ask again. */ reviewed?: boolean }) {
  const [reason, setReason] = useState('');
  const [returning, setReturning] = useState<Party | ''>('');
  const ids = (rows: OrderPaper[]) => rows.map(row => row.id);
  const parties = (['accounting', 'records'] as const).filter(party => papers[party].length > 0);
  if (!papers.send.length && !parties.length) return null;
  return <Stack gap={1}>
    <Stack direction="row" flexWrap="wrap" gap={1.5} alignItems="flex-start">
      {papers.send.length > 0 && <CommandForm label={`Bàn giao ${papers.send.length} chứng từ`} disabled={papers.send.length > 200} onDone={done}
        confirm={reviewed ? undefined : 'Hồ sơ CO, CQ được chuyển cho admin. Các chứng từ còn lại được chuyển cho kế toán.'}
        request={() => ({ path: '/supplier-orders/handover', body: { documentIds: ids(papers.send) } })}/>}
      {parties.map(party => <Stack key={party} direction="row" gap={1} flexWrap="wrap" alignItems="flex-start">
        <CommandForm label={`${partyName[party]} xác nhận đã nhận ${papers[party].length} chứng từ`} disabled={papers[party].length > 200} onDone={done}
          request={() => ({ path: '/supplier-orders/decision', body: { party, documentIds: ids(papers[party]), approve: true } })}/>
        <Button color="inherit" aria-expanded={returning === party} onClick={() => setReturning(returning === party ? '' : party)}>Trả lại…</Button>
      </Stack>)}
    </Stack>
    {returning && papers[returning].length > 0 && <CommandForm label={`Trả lại ${papers[returning].length} chứng từ`} disabled={!reason.trim() || papers[returning].length > 200}
      onDone={() => { setReason(''); setReturning(''); done?.(); }}
      request={() => ({ path: '/supplier-orders/decision', body: { party: returning, documentIds: ids(papers[returning]), approve: false, reason: reason.trim() } })}>
      <TextField size="small" label="Lý do trả lại" required value={reason} onChange={event => setReason(event.target.value)} slotProps={{ htmlInput: { maxLength: 1200 } }}/>
    </CommandForm>}
  </Stack>;
}

/** Photos and records the engineer sent when confirming the goods. */
function ReceiptFiles({ project, receipts }: { project: string; receipts: Receipts }) {
  return <Stack direction="row" flexWrap="wrap" gap={1} alignItems="center">
    {receipts.flatMap(row => row.evidence).map(file => {
      const path = '/projects/' + project + '/documents/receipt/' + file.targetId + '/' + file.id + '/content';
      return isPreviewImage(file.contentType) ? <ImagePreview key={file.id} compact alt={file.name} src={'/api/procurement' + path + '?inline=true'}/>
        : <ExportButton key={file.id} path={path} name={file.name}>{file.name}</ExportButton>;
    })}
  </Stack>;
}

/** Choosing files is enough: the paper is recorded when needed, then every file is attached to it. */
function useUpload(path: string, project: string) {
  const cache = useQueryClient();
  const notify = useToast();
  return useMutation({
    mutationKey: ['procurement', 'command'],
    mutationFn: async ({ row, paper, files }: { row: OrderCheck; paper?: OrderPaper; files: File[] }) => {
      const ready: File[] = [];
      const failed: string[] = [];
      for (const file of files) try { ready.push(await fitFile(file)); } catch (error) { failed.push((error as Error).message); }
      let saved = 0;
      if (ready.length) {
        const id = paper?.id ?? (await command({ path: path + '/documents', body: { kind: row.kind } }, crypto.randomUUID())).id;
        const target = '/projects/' + project + '/documents/order/' + id;
        for (const file of ready) try {
          const reserved = await command({ path: target, body: { name: file.name, contentType: file.type, bytes: file.size } }, crypto.randomUUID());
          await uploadDocument(target + '/' + reserved.id + '/content', file, crypto.randomUUID());
          saved++;
        } catch (error) { failed.push(file.name + ': ' + (error as Error).message); }
      }
      return { saved, failed };
    },
    onSuccess: ({ saved, failed }, { row }) => {
      if (saved) notify(`Đã tải ${saved} tệp cho ${row.name}.`);
      if (failed.length) notify(failed.join(' '), 'error');
    },
    onError: error => notify(error.message, 'error'),
    onSettled: () => cache.invalidateQueries({ queryKey: ['procurement'] }),
  });
}

/** One tick is one command. The same request keeps its key, so a retry after a lost answer cannot record a paper twice. */
function useTick() {
  const cache = useQueryClient();
  const notify = useToast();
  const last = useRef<{ text: string; key: string } | null>(null);
  const busy = useIsMutating({ mutationKey: ['procurement', 'command'] }) > 0;
  const run = useMutation({
    mutationKey: ['procurement', 'command'],
    mutationFn: ({ request }: { request: Request; message: string }) => {
      const text = JSON.stringify(request);
      if (last.current?.text !== text) last.current = { text, key: crypto.randomUUID() };
      return command(request, last.current.key);
    },
    onSuccess: async (_, { message }) => {
      last.current = null;
      await cache.invalidateQueries({ queryKey: ['procurement'] });
      notify(message);
    },
    onError: error => { notify(error.message, 'error'); void cache.invalidateQueries({ queryKey: ['procurement'] }); },
  });
  return { busy, send: (request: Request, message: string) => { if (!busy) run.mutate({ request, message }); } };
}

const stepLook: Record<StepState, { ink: string; bg: string; mark: string }> = {
  done: { ink: color.success, bg: color.successSoft, mark: 'm6 12 4 4 8-9' }, current: { ink: color.warning, bg: color.warningSoft, mark: 'M12 7v6M12 16.5v.5' },
  rejected: { ink: color.danger, bg: color.dangerSoft, mark: 'M7 7l10 10M17 7 7 17' }, waiting: { ink: color.textMuted, bg: color.neutralSoft, mark: 'M8 12h8' },
};
export function Mark({ state, size = 22 }: { state: StepState; size?: number }) {
  const look = stepLook[state];
  return <Box component="span" aria-hidden sx={{ display: 'grid', placeItems: 'center', flex: 'none', width: size, height: size, borderRadius: '50%', color: look.ink, bgcolor: look.bg }}>
    <svg width={size - 6} height={size - 6} viewBox="0 0 24 24"><path d={look.mark} fill="none" stroke="currentColor" strokeWidth="2.6" strokeLinecap="round" strokeLinejoin="round"/></svg>
  </Box>;
}

function OrderProgress({ order }: { order: SupplierOrder }) {
  return <Box component="ol" aria-label="Tiến độ đơn hàng" sx={{ m: 0, p: 0, listStyle: 'none', display: 'grid', gridTemplateColumns: { xs: 'repeat(2, minmax(0, 1fr))', sm: 'repeat(5, minmax(0, 1fr))' }, gap: '1px', border: 1, borderColor: 'divider', borderRadius: 2, bgcolor: 'divider', overflow: 'hidden' }}>
    {orderSteps(order).map(step => <Stack component="li" key={step.key} direction="row" gap={1} sx={{ px: 1.5, py: 1.25, minWidth: 0, bgcolor: 'background.paper', '&:last-of-type': { gridColumn: { xs: '1 / -1', sm: 'auto' } } }}>
      <Mark state={step.state}/>
      <Box sx={{ minWidth: 0 }}><Typography variant="body2" fontWeight={650}>{step.title}</Typography>
        <Typography variant="caption" component="div" color={step.state === 'rejected' ? 'error.main' : 'text.secondary'} sx={{ lineHeight: 1.4 }}>{step.detail}{step.note && <Box component="span" display="block">{step.note}</Box>}</Typography></Box>
    </Stack>)}
  </Box>;
}

export function OrderView({ proposal, supplier }: { proposal: string; supplier: string }) {
  const path = '/supplier-orders/' + proposal + '/' + supplier;
  const result = useProcurement<OrderDetail>(path);
  const [tab, setTab] = useState('papers');
  const [about, setAbout] = useState('');
  if (!result.data) return <Pending loading={result.isPending} error={result.error} retry={() => void result.refetch()}/>;
  const { order, lines, receipts, history, receivers } = result.data;
  const tracking = '/procurement/proposals/' + proposal + query({ project: order.projectId, revision: order.revisionId, tab: 'tracking' });
  return <>
    <OrderProgress order={order}/>
    {!order.code && tab !== 'info' && <Stack direction="row" gap={1} alignItems="center" flexWrap="wrap" sx={{ my: -.5 }}>
      <Typography variant="body2" color="text.secondary">Chưa có mã đơn: cần {[!order.orderNumber && 'số lệnh', !order.shortName && 'tên viết tắt dự án'].filter(Boolean).join(' và ')}.</Typography>
      {order.canWrite && <Button size="small" onClick={() => setTab('info')}>Bổ sung</Button>}</Stack>}
    {order.duplicate && <Alert severity="warning">Mã này trùng với một đơn khác. Kiểm tra lại số lệnh.</Alert>}
    <Tabs value={tab} onChange={(_, value: string) => setTab(value)} variant="scrollable" allowScrollButtonsMobile aria-label="Nội dung đơn hàng" sx={{ borderBottom: 1, borderColor: 'divider' }}>
      <Tab value="papers" label="Chứng từ"/><Tab value="history" label={`Lịch sử (${history.length})`}/><Tab value="goods" label="Vật tư và giao nhận"/><Tab value="info" label="Thông tin đơn"/>
    </Tabs>
    {tab === 'papers' && <Checklist order={order} receivers={receivers} receipts={receipts} path={path} openHistory={kind => { setAbout(kind); setTab('history'); }}/>}
    {tab === 'history' && <History order={order} events={history} about={about} setAbout={setAbout}/>}
    {tab === 'goods' && <Section title="Vật tư và giao nhận">
      <Register title="Vật tư của đơn" compact rows={lines} rowKey={row => row.id} headings={['Vật tư', 'Đề xuất', 'Đã nhận', 'Ngày đặt', 'Ngày giao', 'Tình trạng']}
        render={row => [[row.code, row.description].filter(Boolean).join(' · '), [number(row.requested), row.unit].filter(Boolean).join(' '), number(row.received), date(row.orderedOn), date(row.deliveredOn),
          row.complete ? 'Đã nhận đủ' : row.received ? 'Nhận một phần' : row.deliveredOn ? 'Chờ nhận' : 'Chưa giao']}/>
      {receipts.length > 0 && <Register title="Các lần nhận hàng" compact rows={receipts} rowKey={row => row.id} headings={['Ngày nhận', 'Người nhận', 'Số dòng', 'Tệp kèm', 'Ghi chú']}
        render={row => [date(row.confirmedAt), row.confirmedBy, row.lines, row.evidence.length ? <ReceiptFiles key="files" project={order.projectId} receipts={[row]}/> : row.files, row.note]}/>}
      <Typography variant="body2" color="text.secondary">Ghi ngày giao và xác nhận nhận hàng kèm biên bản hoặc ảnh ở {procLink(tracking, 'Theo dõi giao nhận')}.</Typography>
    </Section>}
    {tab === 'info' && <Section title="Thông tin đơn">
      <RecordFacts fields={[
        ['Mã đơn', order.code ?? 'Chưa đủ thông tin'], ['Nhà cung cấp', order.supplier], ['Đề xuất', procLink(tracking, order.proposalNumber ?? 'Mở đề xuất')], ['Giao / nhận', progress(order)],
        ['Tên viết tắt dự án', order.shortName ?? procLink('/procurement/projects' + query({ project: order.projectId }), 'Bổ sung tên viết tắt dự án')],
        ['Giá trị sau thuế', order.moneyVisible ? money(order.total) : 'Cần quyền xem thanh toán'], ['Đã thanh toán', order.moneyVisible ? money(order.paid) : 'Cần quyền xem thanh toán'],
        ['Hạn thanh toán', order.moneyVisible ? date(order.dueOn) : 'Cần quyền xem thanh toán'],
        ...(order.canWrite ? [] : [['Số lệnh', order.orderNumber], ['Ghi chú', order.note]] as [string, ReactNode][]),
      ]}/>
      {order.canWrite && <Box sx={{ display: 'grid', gap: 2.5, gridTemplateColumns: { xs: '1fr', sm: 'repeat(2, minmax(0, 1fr))' }, alignItems: 'start', pt: 2, borderTop: 1, borderColor: 'divider' }}>
        <OrderNumber key={'number' + order.proposalVersion} order={order}/><OrderNote key={'note' + order.version} order={order} path={path}/></Box>}
    </Section>}
  </>;
}

const columns = { xs: '40px minmax(0, 1fr) auto', sm: '48px minmax(0, 1fr) 132px 96px 40px' };
const partyTitle: Record<Party, string> = { accounting: 'Chuyển kế toán', records: 'Chuyển admin' };

function Checklist({ order, receivers, receipts, path, openHistory }: { order: SupplierOrder; receivers: OrderDetail['receivers']; receipts: Receipts; path: string; openHistory: (kind: string) => void }) {
  const [more, setMore] = useState(false);
  const [open, setOpen] = useState('');
  const [removing, setRemoving] = useState<OrderPaper>();
  const tick = useTick();
  const upload = useUpload(path, order.projectId);
  const usual = shownChecks(order);
  const rows = more ? order.checklist : usual;
  const count = checkCount(order);
  const others = order.checklist.length - usual.length;
  const lacking = order.checklist.filter(row => row.status === 'missing');
  const actions = paperActions([order]);
  const remove = (paper: OrderPaper) => tick.send({ path: path + '/documents/' + paper.id + '/remove', method: 'PUT', body: { expectedVersion: paper.version } }, 'Đã bỏ tích ' + paper.kindName + '.');
  const have = (row: OrderCheck, papers: OrderPaper[]) => {
    if (row.status !== 'have') tick.send({ path: path + '/documents', body: { kind: row.kind } }, 'Đã ghi nhận có ' + row.name + '.');
    else if (!papers.length) tick.send({ path: path + '/unmark', method: 'PUT', body: { expectedVersion: order.version, kind: row.kind } }, 'Đã bỏ tích ' + row.name + '.');
    else if (papers[0].number || papers[0].issuedOn || papers[0].amount || papers[0].note || papers[0].files || papers[0].state === 'returned') setRemoving(papers[0]);
    else remove(papers[0]);
  };
  return <Section title="Bảng kiểm chứng từ">
    <Stack direction="row" flexWrap="wrap" gap={1} alignItems="center" role="status">
      <StatusIndicator tone={lacking.length ? 'warning' : 'success'}>{lacking.length ? `Còn thiếu ${lacking.length} loại` : 'Không thiếu chứng từ'}</StatusIndicator>
      <Typography variant="body2" color="text.secondary">{count.due ? `Đã có ${count.have}/${count.due} loại đến hạn cần có.` : 'Chưa có loại nào đến hạn cần có.'}{lacking.length > 0 && ' Thiếu: ' + lacking.map(row => row.name).join(', ') + '.'}</Typography>
    </Stack>
    {order.canWrite && <Typography variant="body2" color="text.secondary">Tích khi đã nhận được chứng từ, hoặc tải tệp lên. Thiếu loại nào cũng không chặn bước khác.</Typography>}
    <Box sx={{ border: 1, borderColor: 'divider', borderRadius: 1.5, overflow: 'hidden' }}>
      <Box aria-hidden sx={{ display: 'grid', gridTemplateColumns: columns, alignItems: 'center', px: 1, py: .75, bgcolor: color.sunken, borderBottom: 1, borderColor: 'divider', '& span': { fontSize: 12, fontWeight: 650, color: 'text.secondary' } }}>
        <Box component="span" sx={{ textAlign: 'center' }}>Đã có</Box><Box component="span" sx={{ pl: 1 }}>Loại chứng từ</Box><Box component="span" sx={{ display: { xs: 'none', sm: 'block' } }}>Tình trạng</Box>
      </Box>
      {(['accounting', 'records'] as const).filter(party => rows.some(row => row.party === party)).map(party => <Box key={party} sx={{ '&:not(:first-of-type)': { borderTop: 1, borderColor: 'divider' } }}>
      <Typography id={'papers-' + party} variant="caption" component="h3" fontWeight={650} color="text.secondary" sx={{ m: 0, px: 2, py: .5, borderBottom: 1, borderColor: 'divider', bgcolor: color.brandTint }}>{partyTitle[party]}</Typography>
      <Box component="ul" aria-labelledby={'papers-' + party} sx={{ m: 0, p: 0, listStyle: 'none' }}>
        {rows.filter(row => row.party === party).map(row => {
          const papers = order.documents.filter(item => item.kind === row.kind);
          const lock = haveLock(row, papers);
          const proof = row.kind === 'delivery_note' ? receipts.reduce((sum, item) => sum + item.evidence.length, 0) : 0;
          const expanded = open === row.kind;
          const [label, tone] = checkStates[row.status];
          const states = [...new Set(papers.map(item => item.state))];
          const caption = papers.length ? papers.map(item => [item.number, item.issuedOn && date(item.issuedOn), item.files ? `${item.files} tệp` : 'Chưa có tệp'].filter(Boolean).join(' · ')).join('; ')
            : proof ? `${proof} tệp kỹ sư gửi khi nhận hàng` : row.status === 'have' ? lock ?? 'Chưa có tệp' : '';
          const uploading = upload.isPending && upload.variables.row.kind === row.kind;
          return <Box component="li" key={row.kind} sx={{ '&:not(:first-of-type)': { borderTop: 1, borderColor: 'divider' }, ...(row.status === 'missing' && { bgcolor: color.warningSoft, boxShadow: `inset 3px 0 0 ${color.warningFill}` }) }}>
            <Box sx={{ display: 'grid', gridTemplateColumns: columns, alignItems: 'center', minHeight: 48, px: 1, py: .25, '&:hover': { bgcolor: row.status === 'missing' ? undefined : 'action.hover' } }}>
              <Tooltip title={order.canWrite && lock ? lock : ''}><Box component="span" sx={{ justifySelf: 'center' }}>
                <Checkbox color="success" checked={row.status === 'have'} disabled={!order.canWrite || tick.busy || lock !== null}
                  slotProps={{ input: { 'aria-label': 'Đã có ' + row.name } }} onChange={() => have(row, papers)}/></Box></Tooltip>
              <Box sx={{ pl: 1, minWidth: 0 }}><Typography variant="body2" fontWeight={600}>{row.name}</Typography>
                {caption && <Typography variant="caption" color={lacksFile(order, row.kind) ? 'warning.dark' : 'text.secondary'} component="div" sx={{ overflowWrap: 'anywhere' }}>{caption}</Typography>}</Box>
              <Stack gap={.25} alignItems="flex-start" sx={{ gridColumn: { xs: '2', sm: 'auto' }, gridRow: { xs: 2, sm: 'auto' }, pl: { xs: 1, sm: 0 } }}>
                {states.length ? states.map(state => <State key={state} value={state} party={row.party}/>) : row.status !== 'optional' && <StatusIndicator tone={tone}>{label}</StatusIndicator>}</Stack>
              <Stack direction="row" gap={.5} flexWrap="wrap" sx={{ gridColumn: { xs: '2', sm: 'auto' }, gridRow: { xs: 3, sm: 'auto' }, pl: { xs: 1, sm: 0 }, justifySelf: { sm: 'end' } }}>
                {order.canWrite && !expanded && [true, false].map(camera => <PickFiles key={String(camera)} size="small" variant="text" camera={camera} multiple disabled={tick.busy} label={(camera ? 'Chụp ' : 'Tải tệp ') + row.name}
                  pick={files => upload.mutate({ row, paper: papers.at(-1), files })}>{camera ? 'Chụp ảnh' : uploading ? 'Đang tải…' : 'Tải tệp'}</PickFiles>)}</Stack>
              <Box sx={{ gridColumn: { xs: '3', sm: 'auto' }, gridRow: { xs: 1, sm: 'auto' }, justifySelf: 'end' }}><DetailToggle name={row.name} expanded={expanded} toggle={() => setOpen(expanded ? '' : row.kind)}/></Box>
            </Box>
            {expanded && <Stack gap={1.5} sx={{ p: 2, borderTop: 1, borderColor: 'divider', bgcolor: color.sunken }}>
              {proof > 0 && <Stack gap={.75}><Typography variant="body2" fontWeight={650}>Kỹ sư gửi khi nhận hàng</Typography><ReceiptFiles project={order.projectId} receipts={receipts}/></Stack>}
              {papers.map(paper => <PaperCard key={paper.id} order={order} paper={paper} path={path} framed={papers.length > 1} remove={() => setRemoving(paper)}/>)}
              {!papers.length && !proof && <Typography variant="body2" color="text.secondary">Chưa ghi nhận chứng từ loại này.</Typography>}
              <Stack direction="row" columnGap={1} flexWrap="wrap" alignItems="center" sx={{ pt: 1, borderTop: 1, borderColor: 'divider' }}>
                <FormControlLabel disabled={!order.canWrite || tick.busy} label="Nhắc khi còn thiếu loại này" slotProps={{ typography: { variant: 'body2' } }} sx={{ mr: 'auto' }}
                  control={<Checkbox size="small" checked={row.needed === true} slotProps={{ input: { 'aria-label': 'Cần ' + row.name } }}
                    onChange={() => tick.send({ path: path + '/needs', method: 'PUT', body: { expectedVersion: order.version, kind: row.kind, needed: row.needed !== true } },
                      row.name + (row.needed === true ? ': không nhắc nữa.' : ': sẽ nhắc khi còn thiếu.'))}/>}/>
                {order.canWrite && <Button size="small" disabled={tick.busy} onClick={() => tick.send({ path: path + '/documents', body: { kind: row.kind } }, 'Đã thêm ' + row.name + '.')}>
                  {papers.length ? 'Thêm chứng từ cùng loại' : 'Thêm chứng từ'}</Button>}
                <Button size="small" onClick={() => openHistory(row.kind)}>Lịch sử</Button>
              </Stack>
            </Stack>}
          </Box>;
        })}
      </Box></Box>)}
    </Box>
    {(others > 0 || more) && <Button size="small" sx={{ alignSelf: 'flex-start' }} aria-expanded={more} onClick={() => setMore(!more)}>{more ? 'Thu gọn' : `Thêm loại chứng từ khác (${others})`}</Button>}
    {Object.values(actions).some(list => list.length > 0) && <Stack direction={{ sm: 'row' }} columnGap={2} rowGap={1} alignItems={{ sm: 'center' }} sx={{ position: { sm: 'sticky' }, bottom: 8, zIndex: 2, px: 1.5, py: 1, borderRadius: 1.5, border: 1, borderColor: 'primary.main', bgcolor: color.brandTint, boxShadow: 2 }}>
      <PaperCommands papers={actions}/>
      {receivers && actions.send.length > 0 && <Typography variant="caption" color="text.secondary" sx={{ minWidth: 0, lineHeight: 1.4 }}>
        {(['accounting', 'records'] as const).filter(party => actions.send.some(row => row.party === party)).map(party => receivers[party].length
          ? `${partyName[party]} nhận thông báo: ${receivers[party].join(', ')}.` : `${partyName[party]}: chưa có người được cấp quyền xác nhận.`).join(' ')}</Typography>}
    </Stack>}
    <ConfirmDialog open={Boolean(removing)} title="Bỏ tích chứng từ này?" confirmLabel="Bỏ tích" danger onClose={() => setRemoving(undefined)}
      onConfirm={() => { if (removing) remove(removing); setRemoving(undefined); }}>
      <Typography>{[removing?.kindName, removing?.number].filter(Boolean).join(' · ')} sẽ không còn tính cho đơn hàng. Lịch sử vẫn giữ lại chứng từ đã bỏ.</Typography>
    </ConfirmDialog>
  </Section>;
}

function DetailToggle({ name, expanded, toggle }: { name: string; expanded: boolean; toggle: () => void }) {
  const label = (expanded ? 'Đóng ' : 'Chi tiết ') + name;
  return <Tooltip title={expanded ? 'Đóng' : 'Chi tiết'}><IconButton size="small" color="primary" aria-label={label} aria-expanded={expanded} onClick={toggle} sx={{ width: 40, height: 40 }}>
    <SvgIcon aria-hidden sx={{ width: 20, height: 20, transform: expanded ? 'rotate(180deg)' : 'none' }}><path d="m6 9 6 6 6-6" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"/></SvgIcon>
  </IconButton></Tooltip>;
}

function PaperCard({ order, paper, path, framed, remove }: { order: SupplierOrder; paper: OrderPaper; path: string; framed: boolean; remove: () => void }) {
  const editable = order.canWrite && (paper.state === 'unsent' || paper.state === 'returned');
  return <Stack gap={1.5} sx={framed ? { p: 1.5, border: 1, borderColor: 'divider', borderRadius: 1.5, bgcolor: 'background.paper' } : undefined}>
    {framed && <Stack direction="row" gap={1} flexWrap="wrap" alignItems="center"><Typography variant="body2" fontWeight={650}>{[paper.kindName, paper.number].filter(Boolean).join(' · ')}</Typography><State value={paper.state} party={paper.party}/></Stack>}
    <Documents project={order.projectId} targetId={paper.id} kind="order" readOnly={!order.canWrite} instant/>
    {editable ? <PaperForm key={paper.version} paper={paper} path={path} remove={remove}/>
      : <RecordFacts fields={[['Số chứng từ', paper.number], ['Ngày chứng từ', date(paper.issuedOn)], ['Thành tiền sau thuế', money(paper.amount)], ['Ghi chú', paper.note]]}/>}
    {framed && <PaperCommands papers={paperActions([{ ...order, documents: [paper] }])}/>}
    <Typography variant="caption" color="text.secondary">Ghi nhận bởi {paper.recordedBy ?? '—'}, {when(paper.recordedAt)}</Typography>
  </Stack>;
}

function PaperForm({ paper, path, remove }: { paper: OrderPaper; path: string; remove: () => void }) {
  const [serial, setSerial] = useState(paper.number ?? '');
  const [issuedOn, setIssued] = useState(paper.issuedOn ?? '');
  const [amount, setAmount] = useState(paper.amount?.toString() ?? '');
  const [note, setNote] = useState(paper.note ?? '');
  const changed = serial !== (paper.number ?? '') || issuedOn !== (paper.issuedOn ?? '') || amount !== (paper.amount?.toString() ?? '') || note !== (paper.note ?? '');
  return <CommandForm label="Lưu thông tin chứng từ" disabled={!changed} beside={<Button color="error" onClick={remove}>Bỏ chứng từ này</Button>} request={() => ({ path: path + '/documents/' + paper.id, method: 'PUT',
    body: { expectedVersion: paper.version, number: serial, issuedOn: issuedOn || null, amount: amount || null, note } })}>
    <Box sx={{ display: 'grid', gap: 1.75, pt: .75, gridTemplateColumns: { xs: '1fr', sm: 'repeat(3, minmax(0, 1fr))' } }}>
      <TextField size="small" label="Số chứng từ" value={serial} onChange={event => setSerial(event.target.value)} slotProps={{ htmlInput: { maxLength: 80 } }}/>
      <TextField size="small" label="Ngày chứng từ" type="date" value={issuedOn} onChange={event => setIssued(event.target.value)} slotProps={{ inputLabel: { shrink: true } }}/>
      <DecimalField size="small" label="Thành tiền sau thuế" min={0} value={amount} change={setAmount}/>
      <TextField size="small" label="Ghi chú chứng từ" sx={{ gridColumn: { sm: '1 / -1' } }} value={note} onChange={event => setNote(event.target.value)} slotProps={{ htmlInput: { maxLength: 400 } }}/>
    </Box>
  </CommandForm>;
}

function History({ order, events, about, setAbout }: { order: SupplierOrder; events: OrderEvent[]; about: string; setAbout: (kind: string) => void }) {
  const names = new Map(order.checklist.map(row => [row.kind, row.name]));
  const kinds = order.checklist.filter(row => row.kind === about || events.some(event => event.kind === row.kind));
  const shown = events.filter(event => !about || event.kind === about);
  return <Section title="Lịch sử đơn hàng">
    {kinds.length > 0 && <Stack direction="row" flexWrap="wrap" gap={.75} aria-label="Lọc lịch sử">
      {[{ kind: '', name: 'Tất cả' }, ...kinds].map(row => <Chip key={row.kind} size="small" label={row.name} aria-pressed={about === row.kind} onClick={() => setAbout(row.kind)}
        variant={about === row.kind ? 'filled' : 'outlined'} color={about === row.kind ? 'primary' : 'default'}/>)}
    </Stack>}
    {shown.length ? <ActivityTimeline label="Lịch sử đơn hàng" items={shown.map((event, index) => {
      const { title, tone } = eventText(event, names);
      return { key: index, title, tone, time: when(event.at), actor: event.actor ?? 'Không rõ người thực hiện', note: event.detail };
    })}/> : <EmptyState title="Chưa có thao tác nào.">Mỗi lần tích, sửa, tải tệp, bàn giao hoặc xác nhận sẽ hiện ở đây.</EmptyState>}
  </Section>;
}

function OrderNumber({ order }: { order: SupplierOrder }) {
  const [value, set] = useState(order.orderNumber ?? '');
  return <CommandForm label="Lưu số lệnh" disabled={value.trim() === (order.orderNumber ?? '')}
    request={() => ({ path: '/proposals/' + order.proposalId + '/order-number', method: 'PUT', body: { expectedVersion: order.proposalVersion, orderNumber: value.trim() || null } })}>
    <TextField size="small" label="Số lệnh" value={value} onChange={event => set(event.target.value)} slotProps={{ htmlInput: { maxLength: 40 } }}
      helperText="Dùng chung cho mọi nhà cung cấp của đề xuất này."/>
  </CommandForm>;
}

function OrderNote({ order, path }: { order: SupplierOrder; path: string }) {
  const [note, setNote] = useState(order.note ?? '');
  return <CommandForm label="Lưu ghi chú" disabled={note.trim() === (order.note ?? '')} request={() => ({ path, method: 'PUT', body: { expectedVersion: order.version, note } })}>
    <TextField size="small" label="Ghi chú đơn hàng" value={note} helperText="Người xem được đơn hàng đều đọc được ghi chú." onChange={event => setNote(event.target.value)} slotProps={{ htmlInput: { maxLength: 1200 } }}/>
  </CommandForm>;
}
