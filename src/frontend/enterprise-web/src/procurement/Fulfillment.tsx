import { useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Box, Button, Checkbox, FormControlLabel, Stack, TextField, Typography } from '@mui/material';
import { permits, useProcurement, type Choice, type Outcome, type Page, type Project } from './api';
import { EvidenceField, Participant, QuotationWorkbook } from './forms';
import { Documents, SignatureEvidence } from './Documents';
import { DecimalField, CommandForm, DetailDrawer, ExportButton, FormGrid, Pending, Pick, Register, Section, Status, choice, date, money, number } from './shared';
import type { ProposalDetail, ProposalLine } from './Proposals';
import { ProposalContactFacts } from './Proposals';

interface Evaluation { id: string; businessNumber: string | null; revisionId: string; revision: number; version: number }
interface QuoteCell { quoteId: string; proposalLineId: string; description: string; unitPrice: number | null; taxRate: number | null; quantity: number; quantityChangeReason: string | null }
interface QuoteOption { id: string; supplierId: string; supplierSnapshot: string; selected: boolean; subtotal: number; tax: number; total: number;
  shipping: number | null; shippingTaxRate: number | null; termsSnapshot: string | null }
interface Fee { id?: string; quoteId?: string; description: string; unit: string | null; quantity: number; unitPrice: number | null; taxRate: number; sourceRow: number | null }
type FeeInput = Omit<Fee, 'quantity' | 'unitPrice' | 'taxRate'> & { quantity: string; unitPrice: string; taxRate: string };
interface Comparison { quotes: QuoteOption[]; lines: QuoteCell[]; fees: Fee[]; state: string;
  legacyApproval?: { submittedByName: string | null; submittedAt: string | null; approvedAt: string | null;
    steps: { position: number; role: string | null; name: string | null; outcome: string | null; recordedAt: string | null; reason: string | null }[] } | null;
  rating: { quality: number; schedule: number; note: string | null } | null;
  rounds: { id: string; submittedAt: string; steps: { position: number; roleSnapshot: string | null; outcome: string | null; reason: string | null; recordedAt: string | null }[] }[] }
interface FormOption { supplierId: string; shipping: string; vat: string; delivery: string; payment: string; warranty: string;
  prices: Record<string, string>; rates: Record<string, string>; fees: FeeInput[] }
interface TrackingEvent { id: string; action: string; recordedAt: string; orderedOn: string | null; promisedOn: string | null; deliveredOn: string | null }
const blankOption = (): FormOption => ({ supplierId: '', shipping: '', vat: '8', delivery: '', payment: '', warranty: '', prices: {}, rates: {}, fees: [] });

function QuoteEditor({ id, project, detail, existing, comparison, done }: {
  id: string; project: Project; detail: ProposalDetail; existing?: Evaluation; comparison?: Comparison; done: (outcome: Outcome) => void;
}) {
  const suppliers = useProcurement<Page<Choice>>('/projects/' + project.id + '/suppliers?limit=100');
  const [options, setOptions] = useState<FormOption[]>(comparison?.quotes.length ? comparison.quotes.map(quote => {
    const [delivery = '', payment = '', warranty = ''] = quote.termsSnapshot?.split(' | ') ?? [];
    const prices = Object.fromEntries(comparison.lines.filter(line => line.quoteId === quote.id)
      .map(line => [line.proposalLineId, line.unitPrice == null ? '' : String(line.unitPrice)]));
    const rates = Object.fromEntries(comparison.lines.filter(line => line.quoteId === quote.id)
      .map(line => [line.proposalLineId, String(line.taxRate ?? 8)]));
    return { supplierId: quote.supplierId, shipping: String(quote.shipping ?? ''), vat: String(quote.shippingTaxRate ?? 8), delivery, payment, warranty, prices, rates,
      fees: comparison.fees.filter(row => row.quoteId === quote.id).map(fee => ({
        ...fee, quantity: String(fee.quantity), unitPrice: String(fee.unitPrice ?? ''), taxRate: String(fee.taxRate),
      })) };
  }) : [blankOption()]);
  const [selected, choose] = useState(comparison?.quotes.find(quote => quote.selected)?.supplierId ?? '');
  const [lineIds, setLines] = useState(comparison ? [...new Set(comparison.lines.map(line => line.proposalLineId))] : detail.lines.map(line => line.id));
  const [quantities, setQuantities] = useState<Record<string, string>>(() => Object.fromEntries((comparison?.lines ?? []).map(line => [line.proposalLineId, String(line.quantity)])));
  const [reasons, setReasons] = useState<Record<string, string>>(() => Object.fromEntries((comparison?.lines ?? []).map(line => [line.proposalLineId, line.quantityChangeReason ?? ''])));
  const chosenLines = detail.lines.filter(line => lineIds.includes(line.id));
  const path = '/proposals/' + id + '/evaluations';
  function change(index: number, patch: Partial<FormOption>) {
    setOptions(options.map((option, i) => index === i ? { ...option, ...patch } : option));
  }
  function request() {
    const quote = {
      proposalRevisionId: detail.revision.id, selectedSupplierId: selected || null,
      options: options.map(row => ({
        supplierId: row.supplierId, shipping: row.shipping ? Number(row.shipping) : null, shippingVat: Number(row.vat),
        deliveryTerms: row.delivery, paymentTerms: row.payment, warrantyTerms: row.warranty,
        fees: row.fees.map(fee => ({ description: fee.description, unit: fee.unit, quantity: Number(fee.quantity),
          unitPrice: fee.unitPrice ? Number(fee.unitPrice) : null, vat: Number(fee.taxRate), sourceRow: fee.sourceRow })),
        lines: chosenLines.map(line => ({ proposalLineId: line.id, quantity: Number(quantities[line.id] ?? line.requestedQuantity),
          quantityChangeReason: reasons[line.id] || null, vat: Number(row.rates[line.id] ?? 8),
          unitPrice: row.prices[line.id] ? Number(row.prices[line.id]) : null })),
      })),
    };
    return existing ? { path: path + '/' + existing.id, method: 'PUT' as const, body: { previousRevisionId: existing.revisionId, expectedVersion: existing.version, quote } }
      : { path, body: quote };
  }
  return <CommandForm label={existing ? 'Lưu bản sửa báo giá' : 'Lưu bảng so sánh'} request={request}
    disabled={!chosenLines.length || chosenLines.some(line => Number(quantities[line.id] ?? line.requestedQuantity) <= 0 ||
      (Number(quantities[line.id] ?? line.requestedQuantity) !== line.requestedQuantity && !reasons[line.id]?.trim()))
      || options.some(row => !row.supplierId || row.fees.some(fee => !fee.description.trim() || Number(fee.quantity) <= 0))
      || new Set(options.map(row => row.supplierId)).size !== options.length
      || Boolean(selected && !options.some(option => option.supplierId === selected))} onDone={done}>
    <Pending error={suppliers.error}/>
    <Typography variant="subtitle2">Dòng vật tư trong bảng giá</Typography>
    <Stack direction="row" gap={1} flexWrap="wrap">{detail.lines.map(line => <FormControlLabel key={line.id}
      control={<Checkbox checked={lineIds.includes(line.id)} onChange={e => setLines(e.target.checked ? [...lineIds, line.id] : lineIds.filter(item => item !== line.id))}/>}
      label={line.description}/>)}</Stack>
    {chosenLines.map(line => <FormGrid key={line.id}>
      <DecimalField size="small" label={'Lượng báo giá · ' + line.description} value={quantities[line.id] ?? line.requestedQuantity}
        change={value => setQuantities({ ...quantities, [line.id]: value })} min={0}/>
      {Number(quantities[line.id] ?? line.requestedQuantity) !== line.requestedQuantity && <TextField size="small" required
        label={'Lý do đổi lượng · ' + line.description} value={reasons[line.id] ?? ''} onChange={e => setReasons({ ...reasons, [line.id]: e.target.value })}/>}
    </FormGrid>)}
    {options.map((option, i) => <Stack key={i} gap={2} sx={{ border: 1, borderColor: 'divider', borderRadius: 1, p: 2 }}>
      <Typography component="h3" variant="subtitle2">Phương án {i + 1}</Typography>
      <Pick label={'Nhà cung cấp ' + (i + 1)} value={option.supplierId} set={supplierId => {
        if (option.supplierId === selected) choose('');
        change(i, { supplierId });
      }} choices={suppliers.data?.items ?? []}/>
      <FormGrid>
        <DecimalField size="small" label="Vận chuyển" value={option.shipping} change={value => change(i, { shipping: value })}/>
        <DecimalField size="small" label="VAT % vận chuyển" value={option.vat} change={value => change(i, { vat: value })}/>
        <TextField size="small" label="Điều kiện giao hàng" value={option.delivery} onChange={e => change(i, { delivery: e.target.value })}/>
        <TextField size="small" label="Điều kiện thanh toán" value={option.payment} onChange={e => change(i, { payment: e.target.value })}/>
        <TextField size="small" label="Bảo hành" value={option.warranty} onChange={e => change(i, { warranty: e.target.value })}/>
      </FormGrid>
      <QuoteFees fees={option.fees} update={fees => change(i, { fees })}/>
      {options.length > 1 && <Button color="error" onClick={() => {
        if (option.supplierId === selected) choose('');
        setOptions(options.filter((_, index) => i !== index));
      }} sx={{ alignSelf: 'flex-start' }}>Bỏ phương án</Button>}
    </Stack>)}
    {options.length < 3 && <Button sx={{ alignSelf: 'flex-start' }} onClick={() => setOptions([...options, blankOption()])}>Thêm phương án</Button>}
    <Register sticky title="Nhập đơn giá và VAT" rows={chosenLines} rowKey={line => line.id}
      headings={['Vật tư', 'ĐVT', ...options.map((option, index) => {
        const name = suppliers.data?.items.find(row => row.id === option.supplierId)?.name;
        return (name ?? 'Phương án ' + (index + 1)) + (selected && option.supplierId === selected ? ' · Đã chọn' : '');
      })]}
      render={line => [line.description, line.unitSnapshot, ...options.map((option, index) => {
        const label = line.description + (options.length > 1 ? ' · phương án ' + (index + 1) : '');
        return <Stack gap={1.5} sx={{ minWidth: 176, p: 1, bgcolor: selected && option.supplierId === selected ? 'action.selected' : undefined }}>
          <DecimalField size="small" value={option.prices[line.id] ?? ''} label={'Đơn giá · ' + label}
            change={value => change(index, { prices: { ...option.prices, [line.id]: value } })} min={0}/>
          <DecimalField size="small" label={'VAT % · ' + label} value={option.rates[line.id] ?? '8'}
            change={value => change(index, { rates: { ...option.rates, [line.id]: value } })} min={0} max={100}/>
        </Stack>;
      })]}/>
    <Pick label="Nhà cung cấp được chọn" value={selected} set={choose}
      choices={(suppliers.data?.items ?? []).filter(row => options.some(option => option.supplierId === row.id))} all="Chưa quyết định"/>
  </CommandForm>;
}

function QuoteFees({ fees, update }: { fees: FeeInput[]; update: (fees: FeeInput[]) => void }) {
  function change(index: number, patch: Partial<FeeInput>) { update(fees.map((fee, i) => i === index ? { ...fee, ...patch } : fee)); }
  return <Stack gap={2}>
    {fees.map((fee, i) => <Stack key={fee.id ?? i} gap={1.5}>
      <FormGrid>
      <TextField size="small" label="Nội dung phí" value={fee.description} onChange={e => change(i, { description: e.target.value })}/>
      <TextField size="small" label="Đơn vị phí" value={fee.unit ?? ''} onChange={e => change(i, { unit: e.target.value })}/>
      <DecimalField size="small" label="Số lượng phí" value={fee.quantity} change={quantity => change(i, { quantity })}
        min={0}/>
      <DecimalField size="small" label="Đơn giá phí" value={fee.unitPrice}
        change={unitPrice => change(i, { unitPrice })} min={0}/>
      <DecimalField size="small" label="VAT phí %" value={fee.taxRate} change={taxRate => change(i, { taxRate })}
        min={0} max={100}/>
      </FormGrid>
      <Button type="button" sx={{ alignSelf: 'flex-start' }} onClick={() => update(fees.filter((_, index) => index !== i))}>Bỏ dòng phí</Button>
    </Stack>)}
    {fees.length < 100 && <Button type="button" sx={{ alignSelf: 'flex-start' }}
      onClick={() => update([...fees, { description: '', unit: null, quantity: '1', unitPrice: '', taxRate: '8', sourceRow: null }])}>Thêm chi phí đi kèm</Button>}
  </Stack>;
}

export function Quotations({ id, data, project, current }: { id: string; data: ProposalDetail; project: Project; current: boolean }) {
  const path = '/proposals/' + id + '/evaluations';
  const canRead = permits(project, 'evaluation.read') && permits(project, 'price.read');
  const canWrite = current && !data.revision.legacyState && data.state === 'approved' && permits(project, 'evaluation.write');
  const register = useProcurement<Page<Evaluation>>(permits(project, 'evaluation.read') ? path : null);
  const [params] = useSearchParams();
  const [selected, setSelected] = useState('');
  const [historical, setHistorical] = useState('');
  const [editor, show] = useState('');
  const [signer, sign] = useState('');
  const requested = params.get('evaluationRevision');
  const evaluation = selected ? register.data?.items.find(row => row.id === selected)
    : register.data?.items.find(row => row.revisionId === requested) ?? register.data?.items[0];
  const revisions = useProcurement<{ id: string; revision: number; recordedAt: string }[]>(evaluation && canRead ? path + '/' + evaluation.id + '/revisions' : null);
  const viewed = historical || evaluation?.revisionId;
  const compare = useProcurement<Comparison>(viewed && canRead ? '/evaluation-revisions/' + viewed + '/comparison' : null);
  const selectedQuote = compare.data?.quotes.find(row => row.selected);
  const purchased = compare.data?.lines.filter(line => line.quoteId === selectedQuote?.id) ?? [];
  const canRate = current && !historical && permits(project, 'receipt.confirm') && compare.data?.state === 'approved'
    && purchased.length > 0 && purchased.every(line => data.lines.some(item => item.id === line.proposalLineId && item.received));
  const canEdit = canWrite && !historical && ['draft', 'rejected'].includes(compare.data?.state ?? '');
  return <Stack gap={2}>
    <Section title="Bảng so sánh nhà cung cấp">
      <ProposalContactFacts engineerName={data.revision.engineerName} engineerPhone={data.revision.engineerPhone}
        deliveryAddress={data.revision.deliveryAddress}/>
      <Pending error={register.error ?? compare.error} retry={() => {
        if (register.error) void register.refetch();
        else if (viewed) void compare.refetch();
      }}/>
      <Pick label="Bảng so sánh" value={evaluation?.id ?? ''} set={value => { setSelected(value); setHistorical(''); show(''); }} choices={(register.data?.items ?? []).map((row, i) => choice(row.id, (row.businessNumber ?? 'Bảng ' + (i + 1)) + ' · phiên bản ' + row.revision))}/>
      {evaluation && Boolean(revisions.data?.some(row => row.id !== evaluation.revisionId)) && <Pick label="Lịch sử phiên bản bảng giá"
        value={historical} set={value => { setHistorical(value); show(''); }} all="Phiên bản hiện hành"
        choices={(revisions.data ?? []).filter(row => row.id !== evaluation.revisionId).map(row => choice(row.id, 'Phiên bản ' + row.revision + ' · ' + date(row.recordedAt)))}/>}
      {compare.data && <>
        <Status value={compare.data.state}/>
        <Register title="So sánh chi phí" rows={compare.data.quotes} rowKey={row => row.id}
          headings={['Nhà cung cấp', 'Vận chuyển', 'Trước thuế', 'VAT', 'Sau thuế', 'Lựa chọn', 'Điều khoản']}
          render={row => [row.supplierSnapshot, money(row.shipping), money(row.subtotal), money(row.tax), money(row.total), row.selected ? 'Được chọn' : '', row.termsSnapshot]}/>
        <QuoteMatrix comparison={compare.data} lines={data.lines}/>
        {compare.data.fees.length > 0 && <Register title="Chi phí đi kèm" rows={compare.data.fees} rowKey={row => row.id!}
          headings={['Nội dung', 'NCC', 'Lượng', 'Đơn giá', 'VAT %', 'Dòng nguồn']}
          render={row => [row.description, compare.data?.quotes.find(quote => quote.id === row.quoteId)?.supplierSnapshot,
            number(row.quantity), money(row.unitPrice), number(row.taxRate), row.sourceRow]}/>}
        <Button variant="outlined" sx={{ alignSelf: 'flex-start', '@media print': { display: 'none' } }} onClick={() => window.print()}>In bảng so sánh</Button>
        {viewed && permits(project, 'report.export') && <ExportButton path={'/evaluation-revisions/' + viewed + '/comparison/export'}
          name="Bang so sanh gia.xlsx">Xuất bảng so sánh</ExportButton>}
        {compare.data.legacyApproval && <Section title="Ký duyệt từ Legacy">
          <Typography variant="body2">Người trình {compare.data.legacyApproval.submittedByName ?? 'Chưa đối soát'} · {date(compare.data.legacyApproval.submittedAt)}</Typography>
          {compare.data.state === 'pending' && <Typography variant="body2" color="warning.main">Bước ký đang chờ đối soát để tiếp tục trên ERP.</Typography>}
          <Register title="Bước duyệt giá" rows={compare.data.legacyApproval.steps} rowKey={row => String(row.position)}
            headings={['Bước', 'Người xử lý', 'Trạng thái', 'Ngày', 'Ý kiến']} render={row => [row.role ?? row.position + 1, row.name,
              <Status key="state" value={row.outcome ?? 'pending'}/>, date(row.recordedAt), row.reason]}/>
        </Section>}
        {compare.data.rounds.map(round => <Stack key={round.id} gap={1}>
          <Typography variant="subtitle2">Trình ngày {date(round.submittedAt)}</Typography>
          <Register title="Lịch sử duyệt giá" rows={round.steps} rowKey={row => String(row.position)}
            headings={['Bước', 'Trạng thái', 'Ngày', 'Ý kiến']} render={row => [row.roleSnapshot ?? row.position + 1,
              <Status key="state" value={row.outcome ?? 'pending'}/>, date(row.recordedAt), row.reason]}/>
          <SignatureEvidence project={project.id} round={round.id}/>
        </Stack>)}
        {compare.data.rating && <Typography>Chất lượng {compare.data.rating.quality}/5 · Tiến độ {compare.data.rating.schedule}/5 · {compare.data.rating.note}</Typography>}
        {evaluation && canRate && !compare.data.rating && <SupplierRating key={'rating:' + evaluation.revisionId} evaluation={evaluation} path={path}/>}
        {viewed && <Documents key={'documents:' + viewed} project={project.id} targetId={viewed} kind="quotation" readOnly={Boolean(historical)}/>}
      </>}
      {canWrite && <Stack direction="row" flexWrap="wrap" gap={1}>
        <Button variant="contained" onClick={() => show(editor === 'new' ? '' : 'new')}>Lập bảng giá</Button>
        {canRead && <Button variant="outlined" onClick={() => show(editor === 'import' ? '' : 'import')}>Nhập XLSX bảng giá</Button>}
        {evaluation && canEdit && <Button variant="outlined" onClick={() => show(editor === 'edit' ? '' : 'edit')}>Sửa bảng giá</Button>}
      </Stack>}
      {canWrite && evaluation && (!canRead || canEdit) && <CommandForm label="Trình ký giá" disabled={!signer}
        request={() => ({ path: path + '/' + evaluation.id + '/submit', body: { revisionId: evaluation.revisionId, expectedVersion: evaluation.version, signers: [signer] } })}>
        <Participant project={project.id} kind="quotation" proposalId={id} label="Người duyệt báo giá" value={signer} set={sign}/>
      </CommandForm>}
    </Section>
    <DetailDrawer open={Boolean(canWrite && (editor === 'new' || editor === 'edit' && canEdit || editor === 'import' && canRead))}
      close={() => show('')} wide title={editor === 'import' ? 'Nhập XLSX bảng giá' : editor === 'edit' ? 'Sửa bảng giá' : 'Lập bảng giá'}>
      {editor === 'import' && canRead && <QuotationWorkbook path={'/proposals/' + id + '/revisions/' + data.revision.id + '/workbooks/quotation'}
        done={result => { setSelected(result.id); show(''); }}/>}
      {(editor === 'new' || editor === 'edit' && canEdit) && <QuoteEditor key={editor + (evaluation?.revisionId ?? '')}
        id={id} project={project} detail={data} existing={editor === 'edit' ? evaluation : undefined}
        comparison={editor === 'edit' ? compare.data : undefined} done={result => { setSelected(result.id); show(''); }}/>}
    </DetailDrawer>
  </Stack>;
}

function QuoteMatrix({ comparison, lines }: { comparison: Comparison; lines: ProposalLine[] }) {
  const prices = new Map(comparison.lines.map(row => [row.proposalLineId + ':' + row.quoteId, row]));
  const included = new Set(comparison.lines.map(row => row.proposalLineId));
  return <Register sticky title="So sánh từng dòng" rows={lines.filter(row => included.has(row.id))} rowKey={row => row.id}
    headings={['Mã vật tư', 'Nội dung', 'ĐVT', 'Lượng đề xuất', ...comparison.quotes.map(row => row.supplierSnapshot + (row.selected ? ' · Đã chọn' : ''))]}
    render={row => [row.code, row.description, row.unitSnapshot, number(row.requestedQuantity), ...comparison.quotes.map(quote => {
      const cell = prices.get(row.id + ':' + quote.id);
      return cell && <Box sx={{ p: 1, borderRadius: 1, bgcolor: quote.selected ? 'success.light' : undefined,
        color: quote.selected ? 'text.primary' : undefined, minWidth: 125 }}>
        <Typography variant="body2" fontWeight={700}>{money(cell.unitPrice)}</Typography>
        <Typography variant="caption">{number(cell.quantity)} · VAT {number(cell.taxRate)}%</Typography>
        {cell.quantityChangeReason && <Typography variant="caption" display="block">{cell.quantityChangeReason}</Typography>}
      </Box>;
    })]}/>;
}

function SupplierRating({ evaluation, path }: { evaluation: Evaluation; path: string }) {
  const [quality, setQuality] = useState('');
  const [schedule, setSchedule] = useState('');
  const [note, setNote] = useState('');
  const points = [1, 2, 3, 4, 5].map(value => choice(String(value), value + '/5'));
  return <CommandForm label="Lưu đánh giá nhà cung cấp" disabled={!quality || !schedule}
    confirm="Đánh giá được ghi một lần cho bảng giá đã nhận đủ hàng."
    request={() => ({ path: path + '/' + evaluation.id + '/rating',
      body: { revisionId: evaluation.revisionId, quality: Number(quality), schedule: Number(schedule), note } })}>
    <Pick label="Chất lượng" value={quality} set={setQuality} choices={points}/>
    <Pick label="Tiến độ giao" value={schedule} set={setSchedule} choices={points}/>
    <TextField label="Nhận xét nhà cung cấp" size="small" value={note} onChange={event => setNote(event.target.value)}/>
  </CommandForm>;
}

function TrackingEditor({ id, data, project }: { id: string; data: ProposalDetail; project: Project }) {
  const [line, choose] = useState('');
  const row = data.lines.find(item => item.id === line);
  return <><Pick label="Dòng vật tư theo dõi" value={line} set={choose} choices={data.lines.map(item => choice(item.id, item.description))}/>
    {row && <TrackingDates key={row.id + ':' + (row.trackingVersion ?? 0)} id={id} data={data} project={project} line={row}/>}</>;
}

function TrackingDates({ id, data, project, line }: { id: string; data: ProposalDetail; project: Project; line: ProposalLine }) {
  const [ordered, order] = useState(line.orderedOn ?? '');
  const [committed, commit] = useState(line.committedOn ?? '');
  const [promised, promise] = useState(line.promisedOn ?? '');
  const [delivered, deliver] = useState(line.deliveredOn ?? '');
  const [stamped, setStamped] = useState(line.quoteStamped === true);
  const [invoice, setInvoice] = useState(line.invoiceReceived === true);
  const [handover, setHandover] = useState(line.handover === true);
  const refs = { revisionId: data.revision.id, expectedVersion: line.trackingVersion ?? 0 };
  const path = '/proposals/' + id + '/lines/' + line.id;
  return <Stack gap={2}>
    {permits(project, 'tracking.write') && <CommandForm label="Lưu mốc đặt hàng" inline request={() => ({
      path: path + '/order', method: 'PUT', body: { ...refs, requestedOn: line.requiredOn, orderedOn: ordered || null, promisedOn: promised || null, committedOn: committed || null },
    })}>
      <TextField label="Ngày đặt" size="small" type="date" value={ordered} onChange={e => order(e.target.value)} slotProps={{ inputLabel: { shrink: true } }}/>
      <TextField label="Cam kết giám sát" size="small" type="date" value={committed} onChange={e => commit(e.target.value)} slotProps={{ inputLabel: { shrink: true } }}/>
      <TextField label="NCC hẹn giao" size="small" type="date" value={promised} onChange={e => promise(e.target.value)} slotProps={{ inputLabel: { shrink: true } }}/>
    </CommandForm>}
    {permits(project, 'delivery.confirm') && !line.received && <CommandForm label="Ghi nhận đã giao" disabled={!delivered} inline request={() => ({
      path: path + '/delivery', method: 'PUT', body: { ...refs, deliveredOn: delivered },
    })}>
      <TextField label="Ngày thực giao" size="small" type="date" value={delivered} onChange={e => deliver(e.target.value)} slotProps={{ inputLabel: { shrink: true } }}/>
    </CommandForm>}
    {permits(project, 'tracking.write') && permits(project, 'attachment.read') && permits(project, 'attachment.write') && <CommandForm
      label="Lưu tình trạng chứng từ" request={() => ({
        path: path + '/document-status', method: 'PUT', body: { ...refs, quoteStamped: stamped, invoiceReceived: invoice, handover },
      })}>
      <FormControlLabel label="Báo giá có dấu" control={<Checkbox checked={stamped} onChange={event => setStamped(event.target.checked)}/>}/>
      <FormControlLabel label="Hóa đơn" control={<Checkbox checked={invoice} disabled={!line.deliveredOn} onChange={event => setInvoice(event.target.checked)}/>}/>
      <FormControlLabel label="Biên bản bàn giao" control={<Checkbox checked={handover} disabled={!line.deliveredOn || line.received}
        onChange={event => setHandover(event.target.checked)}/>}/>
    </CommandForm>}
  </Stack>;
}

export function Tracking({ id, data, project, current }: { id: string; data: ProposalDetail; project: Project; current: boolean }) {
  const [receiptLines, setLines] = useState<string[]>([]);
  const [evidence, setEvidence] = useState('');
  const [note, setNote] = useState('');
  const track = useProcurement<Page<TrackingEvent>>('/proposals/' + id + '/revisions/' + data.revision.id + '/tracking');
  const eligible = data.lines.filter(row => row.deliveredOn && !row.received);
  const receipt = current && data.state === 'approved' && permits(project, 'receipt.confirm') && permits(project, 'attachment.write');
  return <Stack gap={2}>
    <Section title="Đặt hàng và giao nhận">
      <ProposalContactFacts engineerName={data.revision.engineerName} engineerPhone={data.revision.engineerPhone}
        deliveryAddress={data.revision.deliveryAddress}/>
      <Register title="Tiến độ dòng vật tư" rows={data.lines} rowKey={row => row.id}
        headings={['Vật tư', 'Số lượng', 'Ngày đặt', 'NCC hẹn', 'Đã giao', 'Xác nhận nhận']}
        render={row => [row.description, number(row.requestedQuantity), date(row.orderedOn), date(row.promisedOn), date(row.deliveredOn), row.received ? 'Đã nhận' : 'Chưa nhận']}/>
      {current && data.state === 'approved' && (permits(project, 'tracking.write') || permits(project, 'delivery.confirm'))
        && <TrackingEditor id={id} data={data} project={project}/>}
    </Section>
    {receipt && eligible.length > 0 && <Section title="Xác nhận đã nhận hàng">
      <CommandForm label="Nhận hàng" confirm="Xác nhận nhận toàn bộ số lượng của các dòng đã chọn." disabled={!evidence || !receiptLines.length}
        request={() => ({ path: '/proposals/' + id + '/receipts', body: { revisionId: data.revision.id, lineIds: receiptLines, assetIds: [evidence], note } })}
        onDone={() => setLines([])}>
        {eligible.map(line => <FormControlLabel key={line.id} label={line.description}
          control={<Checkbox checked={receiptLines.includes(line.id)} onChange={e => setLines(e.target.checked ? [...receiptLines, line.id] : receiptLines.filter(item => item !== line.id))}/>}/>)}
        <EvidenceField project={project.id} kind="receipt" targetId={data.revision.id} label="Tham chiếu biên bản nhận" value={evidence} set={setEvidence}/>
        <TextField size="small" label="Ghi chú bàn giao" value={note} onChange={e => setNote(e.target.value)}/>
      </CommandForm>
    </Section>}
    <Documents key={data.revision.id} project={project.id} targetId={data.revision.id} kind="receipt"/>
    <Section title="Lịch sử giao nhận">
      <Pending loading={track.isPending} error={track.error}/>
      {track.data && <Register title="Lịch sử giao nhận" rows={track.data.items} rowKey={row => row.id}
        headings={['Ngày ghi', 'Thao tác', 'Ngày đặt', 'NCC hẹn', 'Thực giao']}
        render={row => [date(row.recordedAt), ({ order: 'Cập nhật mốc đặt', delivery: 'Ghi nhận đã giao', receipt: 'Xác nhận nhận hàng',
          documents: 'Cập nhật tình trạng chứng từ' } as Record<string, string>)[row.action] ?? row.action,
          date(row.orderedOn), date(row.promisedOn), date(row.deliveredOn)]}/>}
    </Section>
  </Stack>;
}
