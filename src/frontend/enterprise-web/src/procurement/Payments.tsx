import { useState } from 'react';
import { Alert, Button, Stack, TextField, Typography } from '@mui/material';
import { useSearchParams } from 'react-router-dom';
import { permits, query, useProcurement, type Page, type Project } from './api';
import { Participant } from './forms';
import { Documents, SignatureEvidence } from './Documents';
import { DetailDrawer, DetailButton, DecimalField, CommandForm, ExportButton, FormGrid, PageHeader, Pagination, Pending, Pick, Register, Section, Status, choice, date, money } from './shared';
import { isFromDashboard, StatTile, TileGrid, useKept } from '../ui';
import { useProcurementContext } from './Workspace';

interface Order { revisionId: string; projectId: string; projectName: string; evaluationNumber: string | null; supplierId: string; supplier: string; outstanding?: number;
  total: number; paid: number; remaining: number; due: string | null; status: string; legacy?: boolean }
interface PayControl extends Page<Order> { legacyUnderReview?: number; totals: { total: number; paid: number; remaining: number; overdueAmount: number; suppliers: number; orders: number; overdueOrders: number } }
interface PaymentRequest { id: string; revisionId: string; version: number; businessNumber: string; requestedOn: string; posted: boolean }
interface PaymentDetail { id: string; version: number; businessNumber: string; latest: boolean; state: string;
  lines: { id: string; projectId: string; evaluationRevisionId: string; amount: number | null; outstandingSnapshot: number | null }[];
  steps: { roundId: string; position: number; roleSnapshot: string; outcome: string | null; reason: string | null }[] }
interface Entry { id: string; amount: number; kind: string; paidOn: string; reversesEntryId: string | null }
interface Ledger { total: number; totalPaid: number; outstanding: number; due: string | null; dueVersion: number; status: string; items: Entry[] }
interface LegacyRequest { id: string; businessNumber: string; supplier: string; kind: string; requestedOn: string | null;
  amount: number | null; recorded: boolean }
interface LegacyRequestDetail extends LegacyRequest { requester: string | null; createdAt: string;
  lines: { position: number; projectId: string; evaluationRevisionId: string; number: string; amount: number | null; before: number | null; ledgerVerified: boolean }[];
  steps: { position: number; person: string | null; state: string; at: string | null }[] }
const kinds = [choice('tam-ung', 'Tạm ứng'), choice('thanh-toan', 'Thanh toán')];

export default function Payments() {
  const { project, projects, company, unit, projectType } = useProcurementContext();
  const [params, update] = useSearchParams();
  const linked = isFromDashboard(params);
  const [search, setSearch] = useKept('payments.search', '', linked ? '' : undefined);
  const [status, setStatus] = useKept('payments.status', 'open', linked ? params.get('status') === 'overdue' ? 'overdue' : 'open' : undefined);
  const [offset, page] = useState(0);
  const [create, showing] = useState(false);
  const [ledger, chooseLedger] = useState<Order | null>(null);
  const [supplierId, setSupplier] = useState(params.get('supplier') ?? '');
  const [grouped, setGrouped] = useKept('payments.grouped', false, linked ? false : undefined);
  const [legacyOffset, setLegacyOffset] = useState(0);
  const [legacyId, setLegacyId] = useState('');
  const requestId = params.get('request');
  const canReport = (project ? [project] : projects).some(item => ['payment.read', 'price.read', 'report.read'].every(action => permits(item, action, true)));
  const canExport = (project ? [project] : projects).some(item => permits(item, 'report.export', true) && permits(item, 'payment.read', true));
  const canCreate = (project ? [project] : projects).some(item =>
    ['payment.write', 'payment.read', 'price.read', 'report.read'].every(action => permits(item, action, true)));
  const scope = { projectId: project?.id, companyId: company, unitId: unit, projectType };
  const report = useProcurement<PayControl>(canReport ? '/reports/payment-control' + query({ ...scope, status, search, offset, supplierId }) : null);
  const payable = useProcurement<PayControl>(create && canCreate ? '/reports/payment-control' + query({ ...scope, status: 'open', limit: 100 }) : null);
  const requests = useProcurement<Page<PaymentRequest>>('/payment-requests' + query(scope));
  const canReadRequests = (project ? [project] : projects).some(row => permits(row, 'payment.read', true));
  const legacy = useProcurement<Page<LegacyRequest>>(canReadRequests ? '/legacy-payment-requests' + query({ ...scope, offset: legacyOffset }) : null);
  const legacyDetail = useProcurement<LegacyRequestDetail>(legacyId ? '/legacy-payment-requests/' + legacyId : null);
  const byId = new Map(projects.map(item => [item.id, item]));
  function open(id: string) {
    const next = new URLSearchParams(params);
    if (id) next.set('request', id); else next.delete('request');
    update(next, { replace: true });
  }
  return <Stack gap={2}><PageHeader title="Đề xuất thanh toán"
    actions={<>
      {canCreate && <Button variant="contained" onClick={() => showing(true)}>Lập đề nghị thanh toán</Button>}
      {canReport && canExport && <ExportButton path={'/reports/payment-control/export' + query(scope)} name="Kiem soat thanh toan NCC.xlsx"/>}
    </>}/>
    {canReport && <Section title="Sổ công nợ nhà cung cấp">
      <Stack direction={{ xs: 'column', sm: 'row' }} gap={2} flexWrap="wrap">
        <TextField label="Tìm nhà cung cấp / công trình" size="small" value={search} onChange={e => { setSearch(e.target.value); page(0); }}/>
        <Pick label="Trạng thái công nợ" value={status} set={value => { setStatus(value); page(0); }}
          choices={[choice('open', 'Còn phải trả'), choice('overdue', 'Quá hạn'), choice('soon', 'Sắp đến hạn'), choice('paid', 'Đã trả đủ')]} all="Tất cả"/>
      </Stack>
      <Pending loading={report.isPending} error={report.error} retry={() => void report.refetch()}/>
      {report.data && <>
        {Boolean(report.data.legacyUnderReview) && <Alert severity="warning">{report.data.legacyUnderReview} bảng giá Legacy đã duyệt đang chờ đối soát. Tổng tiền bên dưới chỉ gồm các bảng đã xác minh.</Alert>}
        <TileGrid label="Tổng công nợ" min={180}>
          {([['Giá trị đã duyệt', report.data.totals.total], ['Đã chi', report.data.totals.paid],
            ['Còn phải trả', report.data.totals.remaining], ['Quá hạn', report.data.totals.overdueAmount]] as const).map(([label, amount]) =>
            <StatTile minor key={label} label={label} value={money(amount)} tone={label === 'Quá hạn' && amount ? 'danger' : undefined}/>)}
        </TileGrid>
        <Typography variant="body2">Toàn phạm vi · {report.data.totals.suppliers} nhà cung cấp · {report.data.totals.orders} đơn · {report.data.totals.overdueOrders} đơn quá hạn</Typography>
        <Stack direction="row" gap={1} flexWrap="wrap">
          <Button variant="outlined" onClick={() => { setGrouped(!grouped); setSupplier(''); page(0); }}>
            {grouped ? 'Xem tất cả đơn' : 'Nhóm theo nhà cung cấp'}
          </Button>
          {supplierId && <Button onClick={() => { setSupplier(''); page(0); }}>Bỏ lọc nhà cung cấp</Button>}
        </Stack>
        {grouped && !supplierId ? <Register title="Nhà cung cấp trong trang" rows={[...new Map(report.data.items.map(row => [row.supplierId, row])).values()]}
          rowKey={row => row.supplierId} headings={['Nhà cung cấp trong trang hiện tại', 'Chi tiết']}
          render={row => [row.supplier, <Button data-record-detail onClick={() => { setSupplier(row.supplierId); page(0); }}>Xem các đơn của NCC</Button>]}/> :
        <Register sticky title="Công nợ nhà cung cấp" rows={report.data.items} rowKey={row => row.revisionId}
          headings={['NCC', 'Dự án', 'Phiếu duyệt giá', 'Tổng sau thuế', 'Đã chi', 'Còn lại', 'Hạn', 'Trạng thái', 'Sổ chi']}
          render={row => [row.supplier, row.projectName, row.evaluationNumber, money(row.total), money(row.paid), money(row.remaining), date(row.due),
            <Status key="status" value={row.status}/>, row.legacy ? 'Số dư từ Legacy' : <DetailButton key="ledger" onClick={() => chooseLedger(row)}>Xem sổ</DetailButton>]}/>}
        <Pagination offset={offset} count={report.data.count} change={page}/>
      </>}
    </Section>}
    <DetailDrawer open={create && canCreate} close={() => showing(false)} title="Lập đề nghị thanh toán" wide>
      {create && <Pending loading={payable.isPending} error={payable.error} retry={() => void payable.refetch()}/>}
      {create && payable.data && <PaymentForm key={project?.id ?? 'all'}
        orders={payable.data.items.filter(row => !row.legacy && permits(byId.get(row.projectId), 'payment.write', true))}
        done={id => { showing(false); open(id); }}/>}
    </DetailDrawer>
    {!canReport && <Alert severity="info">Sổ công nợ cần phạm vi báo cáo, xem giá và xem thanh toán. Có thể mở phiếu được cấp quyền từ danh sách hoặc hàng đợi ký.</Alert>}
    <DetailDrawer open={Boolean(ledger && byId.has(ledger.projectId))} close={() => chooseLedger(null)} title={ledger?.supplier ?? 'Sổ chi'} subtitle={ledger?.projectName} wide>
      {ledger && <LedgerSection key={ledger.revisionId} target={ledger} project={byId.get(ledger.projectId)}/>}
    </DetailDrawer>
    <Section title="Đề nghị thanh toán">
      <Pending loading={requests.isPending} error={requests.error}/>
      {requests.data && <Register title="Đề nghị thanh toán" rows={requests.data.items} rowKey={row => row.id}
        headings={['Số phiếu', 'Ngày', 'Ghi chi', 'Chi tiết']}
        render={row => [row.businessNumber, date(row.requestedOn), row.posted ? 'Đã ghi chi' : 'Chưa ghi chi',
          <DetailButton key="request" onClick={() => open(row.revisionId)}>Xem phiếu</DetailButton>]}/>}
    </Section>
    {canReadRequests && <Section title="Đề nghị thanh toán từ Legacy">
      <Pending loading={legacy.isPending} error={legacy.error} retry={() => void legacy.refetch()}/>
      {legacy.data && <>
        <Register sticky title="Phiếu thanh toán từ Legacy" rows={legacy.data.items} rowKey={row => row.id}
          headings={['Số phiếu', 'Nhà cung cấp', 'Ngày dự kiến', 'Số tiền đề nghị', 'Ghi chi']}
          render={row => [<DetailButton onClick={() => setLegacyId(row.id)}>{row.businessNumber}</DetailButton>,
            row.supplier, date(row.requestedOn), money(row.amount), row.recorded ? 'Đã đối chiếu sổ chi' : 'Chưa xác minh ghi chi']}/>
        <Pagination count={legacy.data.count} offset={legacyOffset} change={setLegacyOffset}/>
      </>}
    </Section>}
    <DetailDrawer open={Boolean(legacyId)} close={() => setLegacyId('')} title={legacyDetail.data?.businessNumber ?? 'Chi tiết phiếu Legacy'} wide>
      {legacyId && <Pending loading={legacyDetail.isPending} error={legacyDetail.error} retry={() => void legacyDetail.refetch()}/>}
      {legacyDetail.data && <>
        <Typography>{legacyDetail.data.supplier} · {legacyDetail.data.requester ?? 'Chưa rõ người đề nghị'} · {date(legacyDetail.data.createdAt)}</Typography>
        <Register title="Khoản đề nghị từ Legacy" rows={legacyDetail.data.lines} rowKey={row => String(row.position)}
          headings={['Dự án', 'Bảng giá', 'Còn lại lúc lập', 'Số tiền đề nghị', 'Đối chiếu sổ chi']}
          render={row => [byId.get(row.projectId)?.name, row.number, money(row.before), money(row.amount), row.ledgerVerified ? 'Đã khớp' : 'Chưa xác minh']}/>
        <Register title="Lịch sử duyệt chi từ Legacy" rows={legacyDetail.data.steps} rowKey={row => String(row.position)}
          headings={['Người duyệt', 'Ngày', 'Trạng thái']}
          render={row => [row.person, date(row.at), <Status key="state" value={row.state}/>]}/>
      </>}
    </DetailDrawer>
    <DetailDrawer open={Boolean(requestId)} close={() => open('')} title="Chi tiết đề nghị thanh toán" wide printable>
      {requestId && <RequestDetail key={requestId} id={requestId}/>}
    </DetailDrawer>
  </Stack>;
}

function PaymentForm({ orders, done }: { orders: Order[]; done: (id: string) => void }) {
  const [ids, setIds] = useState<string[]>(['']);
  const [amounts, pay] = useState<Record<string, string>>({});
  const [signer, sign] = useState('');
  const [day, chooseDay] = useState('');
  const [kind, chooseKind] = useState('thanh-toan');
  const [note, setNote] = useState('');
  const first = orders.find(row => row.revisionId === ids[0]);
  return <CommandForm label="Trình ký đề nghị thanh toán" disabled={!signer || ids.some(id => !id) || new Set(ids).size !== ids.length}
    request={() => ({ path: '/payment-requests', body: { kind, payDate: day || null, note, signers: [signer],
      items: ids.map(evaluationRevisionId => ({ evaluationRevisionId, amount: amounts[evaluationRevisionId] ? Number(amounts[evaluationRevisionId]) : null })) } })}
    onDone={result => { if (result.relatedId) done(result.relatedId); }}>
    <Pick label="Loại đề nghị" value={kind} set={chooseKind} choices={kinds}/>
    {ids.map((id, i) => <Stack key={i} gap={1.5}>
      <FormGrid>
      <Pick label={'Khoản công nợ ' + (i + 1)} value={id} set={value => { if (!i) sign(''); setIds(ids.map((old, index) => i === index ? value : old)); }}
        choices={orders.filter(row => i === 0 || first?.supplierId === row.supplierId).map(row => choice(row.revisionId, row.supplier + ' · ' + row.projectName + ' · ' + money(row.remaining)))}/>
      <DecimalField size="small" label="Số tiền đề nghị" placeholder="Để trống nếu trả hết" value={amounts[id] ?? ''} change={value => pay({ ...amounts, [id]: value })}/>
      </FormGrid>
      {i > 0 && <Button sx={{ alignSelf: 'flex-start' }} onClick={() => setIds(ids.filter((_, index) => index !== i))}>Bỏ dòng</Button>}
    </Stack>)}
    <Button sx={{ alignSelf: 'flex-start' }} onClick={() => setIds([...ids, ''])}>Thêm khoản cùng nhà cung cấp</Button>
    <TextField size="small" type="date" label="Ngày thanh toán" value={day} onChange={e => chooseDay(e.target.value)} slotProps={{ inputLabel: { shrink: true } }}/>
    <TextField size="small" label="Ghi chú thanh toán" value={note} onChange={e => setNote(e.target.value)}/>
    {first && <Participant project={first.projectId} kind="payment" label="Người duyệt đề nghị" value={signer} set={sign}/>}
  </CommandForm>;
}

function LedgerSection({ target, project }: { target: Order; project: Project | undefined }) {
  const path = '/evaluation-revisions/' + target.revisionId;
  const ledger = useProcurement<Ledger>(path + '/ledger');
  const [day, setDay] = useState(target.due ?? '');
  const [amount, setAmount] = useState('');
  const [kind, setKind] = useState('thanh-toan');
  const [entry, setEntry] = useState('');
  const [note, setNote] = useState('');
  return <Section title={'Sổ chi · ' + target.supplier}>
    <Pending loading={ledger.isPending} error={ledger.error}/>
    {ledger.data && <>
      <Typography>Tổng {money(ledger.data.total)} · Đã chi {money(ledger.data.totalPaid)} · Còn phải trả {money(ledger.data.outstanding)}</Typography>
      <Register title="Sổ chi tiết" rows={ledger.data.items} rowKey={row => row.id} headings={['Ngày chi', 'Loại', 'Số tiền', 'Dấu vết']}
        render={row => [date(row.paidOn), kinds.find(item => item.id === row.kind)?.name, money(row.amount), row.reversesEntryId ? 'Đối ứng' : '']}/>
      {permits(project, 'payment.write', true) && <CommandForm label="Lưu hạn thanh toán" inline
        request={() => ({ path: path + '/payment-due', method: 'PUT', body: { expectedVersion: ledger.data.dueVersion, dueOn: day || null } })}>
        <TextField size="small" type="date" label="Hạn phần còn lại" value={day} onChange={e => setDay(e.target.value)} slotProps={{ inputLabel: { shrink: true } }}/>
      </CommandForm>}
      {permits(project, 'payment.post', true) && <>
        <CommandForm label="Ghi khoản chi trực tiếp" disabled={Number(amount) <= 0 || !kind} confirm="Xác nhận ghi khoản chi vào sổ Procurement."
          request={() => ({ path: path + '/payment-entries', body: { kind, amount: Number(amount), note } })}>
          <Pick label="Loại khoản chi" value={kind} set={setKind} choices={kinds}/>
          <DecimalField size="small" label="Số tiền đã chi" value={amount} change={value => setAmount(value)}/>
          <TextField size="small" label="Ghi chú khoản chi" value={note} onChange={e => setNote(e.target.value)}/>
        </CommandForm>
        <CommandForm label="Đảo khoản chi trực tiếp" disabled={!entry} confirm="Bút toán đảo sẽ được ghi riêng và giữ lại khoản chi gốc."
          request={() => ({ path: path + '/payment-entries/' + entry + '/reverse', body: { confirm: true, reason: note } })}>
          <Pick label="Khoản chi cần đảo" value={entry} set={setEntry} choices={ledger.data.items.filter(row => !row.reversesEntryId && row.amount > 0)
            .map(row => choice(row.id, date(row.paidOn) + ' · ' + money(row.amount)))}/>
        </CommandForm>
      </>}
    </>}
  </Section>;
}

function RequestDetail({ id }: { id: string }) {
  const { workspace } = useProcurementContext();
  const data = useProcurement<PaymentDetail>('/payment-revisions/' + id);
  const detail = data.data;
  const project = new Map(workspace.projects.map(row => [row.id, row]));
  const primary = detail?.lines[0]?.projectId;
  const post = detail?.latest && detail.state === 'approved' && detail.lines.length > 0
    && detail.lines.every(row => permits(project.get(row.projectId), 'payment.post', true));
  return <Section title={detail?.businessNumber ?? 'Chi tiết đề nghị thanh toán'}>
    <Pending loading={data.isPending} error={data.error}/>
    {detail && <>
      <Status value={detail.state}/>
      <Register title="Các khoản đề nghị" rows={detail.lines} rowKey={row => row.id} headings={['Công trình', 'Còn lại tại thời điểm lập', 'Số tiền đề nghị']}
        render={row => [project.get(row.projectId)?.name, money(row.outstandingSnapshot), money(row.amount)]}/>
      <Register title="Lịch sử duyệt chi" rows={detail.steps} rowKey={row => row.roundId + row.position}
        headings={['Bước', 'Kết quả', 'Ý kiến']} render={row => [row.roleSnapshot ?? row.position + 1, <Status key="state" value={row.outcome ?? 'pending'}/>, row.reason]}/>
      {primary && [...new Set(detail.steps.map(step => step.roundId))].map(round => <SignatureEvidence key={round} project={primary} round={round}/>)}
      {primary && <Documents project={primary} targetId={id} kind="payment"/>}
      <Button variant="outlined" onClick={() => window.print()} sx={{ alignSelf: 'flex-start', '@media print': { display: 'none' } }}>In đề nghị thanh toán</Button>
      {post && <CommandForm label="Ghi chi phiếu đã duyệt" confirm="Xác nhận ghi toàn bộ dòng phiếu vào sổ chi."
        request={() => ({ path: '/payment-revisions/' + id + '/post', body: { expectedVersion: detail.version, confirm: true } })}/>}
    </>}
  </Section>;
}
