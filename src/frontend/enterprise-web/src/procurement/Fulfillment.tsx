import { useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Alert, Box, Button, Checkbox, FormControlLabel, Stack, TextField, Typography } from '@mui/material';
import { permits, query, useProcurement, type Choice, type Outcome, type Page, type Project } from './api';
import { EvidenceField, Participant, QuotationWorkbook } from './forms';
import { Documents, SignatureEvidence } from './Documents';
import { DecimalField, CommandForm, DetailDrawer, ExportButton, FormGrid, Pending, Pick, Register, Section, Status, choice, date, money, number, procLink } from './shared';
import type { ProposalDetail, ProposalLine } from './Proposals';
import { ProposalContactFacts } from './Proposals';

interface Evaluation { id: string; businessNumber: string | null; revisionId: string; revision: number; version: number; mayReadDraft?: boolean }
interface QuoteCell { quoteId: string; proposalLineId: string; description: string; unitPrice: number | null; taxRate: number | null; quantity: number; quantityChangeReason: string | null }
interface QuoteOption { id: string; supplierId: string | null; supplierSnapshot: string; selected: boolean; subtotal: number; tax: number; total: number;
  shipping: number | null; shippingTaxRate: number | null; termsSnapshot: string | null }
interface Fee { id?: string; quoteId?: string; description: string; unit: string | null; quantity: number; unitPrice: number | null; taxRate: number; sourceRow: number | null }
type FeeInput = Omit<Fee, 'quantity' | 'unitPrice' | 'taxRate'> & { quantity: string; unitPrice: string; taxRate: string };
interface Comparison { quotes: QuoteOption[]; lines: QuoteCell[]; fees: Fee[]; state: string;
  mayContinue?: boolean; withdrawal?: { roundId: string; expectedVersion: number } | null;
  mayEditOwnDraft?: boolean; completedLines?: boolean;
  legacyApproval?: { submittedByName: string | null; submittedAt: string | null; approvedAt: string | null;
    steps: { position: number; role: string | null; name: string | null; outcome: string | null; recordedAt: string | null; reason: string | null }[] } | null;
  rating: { quality: number; schedule: number; note: string | null } | null;
  rounds: { id: string; submittedAt: string; steps: { position: number; roleSnapshot: string | null; outcome: string | null; reason: string | null; recordedAt: string | null }[] }[] }
interface FormOption { supplierId: string; shipping: string; vat: string; delivery: string; payment: string; warranty: string;
  prices: Record<string, string>; rates: Record<string, string>; fees: FeeInput[] }
interface TrackingEvent { id: string; action: string; recordedAt: string; orderedOn: string | null; promisedOn: string | null; deliveredOn: string | null }
const blankOption = (): FormOption => ({ supplierId: '', shipping: '', vat: '8', delivery: '', payment: '', warranty: '', prices: {}, rates: {}, fees: [] });

function QuoteEditor({ id, detail, existing, comparison, draftLines, done }: {
  id: string; detail: ProposalDetail; existing?: Evaluation; comparison?: Comparison; draftLines?: string[]; done: (outcome: Outcome) => void;
}) {
  const suppliers = useProcurement<Page<Choice>>('/proposals/' + id + '/evaluations/suppliers');
  const [options, setOptions] = useState<FormOption[]>(comparison?.quotes.length ? comparison.quotes.map(quote => {
    const [delivery = '', payment = '', warranty = ''] = quote.termsSnapshot?.split(' | ') ?? [];
    const prices = Object.fromEntries(comparison.lines.filter(line => line.quoteId === quote.id)
      .map(line => [line.proposalLineId, line.unitPrice == null ? '' : String(line.unitPrice)]));
    const rates = Object.fromEntries(comparison.lines.filter(line => line.quoteId === quote.id)
      .map(line => [line.proposalLineId, String(line.taxRate ?? 8)]));
    return { supplierId: quote.supplierId ?? '', shipping: String(quote.shipping ?? ''), vat: String(quote.shippingTaxRate ?? 8), delivery, payment, warranty, prices, rates,
      fees: comparison.fees.filter(row => row.quoteId === quote.id).map(fee => ({
        ...fee, quantity: String(fee.quantity), unitPrice: String(fee.unitPrice ?? ''), taxRate: String(fee.taxRate),
      })) };
  }) : [blankOption()]);
  const [selected, choose] = useState(comparison?.quotes.find(quote => quote.selected)?.supplierId ?? '');
  const eligibleIds = new Set(detail.control?.filter(line => line.mayQuote).map(line => line.id));
  const existingIds = new Set(comparison?.lines.map(line => line.proposalLineId));
  const [lineIds, setLines] = useState(comparison ? [...existingIds] : (draftLines ?? [...eligibleIds]));
  const [quantities, setQuantities] = useState<Record<string, string>>(() => Object.fromEntries((comparison?.lines ?? []).map(line => [line.proposalLineId, String(line.quantity)])));
  const [reasons, setReasons] = useState<Record<string, string>>(() => Object.fromEntries((comparison?.lines ?? []).map(line => [line.proposalLineId, line.quantityChangeReason ?? ''])));
  const chosenLines = detail.lines.filter(line => lineIds.includes(line.id));
  const forReference = chosenLines.some(line => line.deliveredOn || line.received);
  const path = '/proposals/' + id + '/evaluations';
  function change(index: number, patch: Partial<FormOption>) {
    setOptions(options.map((option, i) => index === i ? { ...option, ...patch } : option));
  }
  function request() {
    const quote = {
      proposalRevisionId: detail.revision.id, selectedSupplierId: forReference ? null : selected || null,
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
    <Stack direction="row" gap={1} flexWrap="wrap">{detail.lines.filter(line => eligibleIds.has(line.id) || existingIds.has(line.id)).map(line => <FormControlLabel key={line.id}
      control={<Checkbox checked={lineIds.includes(line.id)} disabled={Boolean(existing && detail.revision.legacyState)}
        onChange={e => setLines(e.target.checked ? [...lineIds, line.id] : lineIds.filter(item => item !== line.id))}/>}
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
      headings={['Vật tư', 'ĐVT', 'Giá định mức', ...options.map((option, index) => {
        const name = suppliers.data?.items.find(row => row.id === option.supplierId)?.name;
        return (name ?? 'Phương án ' + (index + 1)) + (selected && option.supplierId === selected ? ' · Đã chọn' : '');
      })]}
      render={line => [line.description, line.unitSnapshot, money(detail.control?.find(row => row.id === line.id)?.normPrice), ...options.map((option, index) => {
        const label = line.description + (options.length > 1 ? ' · phương án ' + (index + 1) : '');
        return <Stack gap={1.5} sx={{ minWidth: 176, p: 1, bgcolor: selected && option.supplierId === selected ? 'action.selected' : undefined }}>
          <DecimalField size="small" value={option.prices[line.id] ?? ''} label={'Đơn giá · ' + label}
            change={value => change(index, { prices: { ...option.prices, [line.id]: value } })} min={0}/>
          <DecimalField size="small" label={'VAT % · ' + label} value={option.rates[line.id] ?? '8'}
            change={value => change(index, { rates: { ...option.rates, [line.id]: value } })} min={0} max={100}/>
        </Stack>;
      })]}/>
    {forReference ? <Alert severity="info">Các dòng đã giao hoặc đã nhận chỉ lưu bảng giá để đối chiếu.</Alert>
      : <Pick label="Nhà cung cấp được chọn" value={selected} set={choose}
        choices={(suppliers.data?.items ?? []).filter(row => options.some(option => option.supplierId === row.id))} all="Chưa quyết định"/>}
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

export function Quotations({ id, data, project, current, draftLines, clearDraft }: {
  id: string; data: ProposalDetail; project: Project; current: boolean; draftLines?: string[]; clearDraft: () => void;
}) {
  const path = '/proposals/' + id + '/evaluations';
  const canRead = data.mayReadEvaluation === true && data.mayReadPrice === true;
  const canWrite = current && data.mayEvaluate === true;
  const legacy = Boolean(data.revision.legacyState);
  const canStart = current && data.mayDraftEvaluation === true && Boolean(data.control?.some(row => row.mayQuote));
  const register = useProcurement<Page<Evaluation>>(data.mayReadEvaluation || data.mayDraftEvaluation ? path : null);
  const [params] = useSearchParams();
  const [selected, setSelected] = useState('');
  const [revisionChoice, setHistorical] = useState<string>();
  const [editor, show] = useState(draftLines?.length ? 'new' : '');
  const [signers, setSigners] = useState(['']);
  const [withdrawReason, setWithdrawReason] = useState('');
  const requested = params.get('evaluationRevision');
  const requestedEvaluation = params.get('evaluation');
  const evaluation = selected ? register.data?.items.find(row => row.id === selected)
    : register.data?.items.find(row => row.revisionId === requested || row.id === requestedEvaluation) ?? register.data?.items[0];
  const revisions = useProcurement<{ id: string; revision: number; recordedAt: string }[]>(evaluation && canRead ? path + '/' + evaluation.id + '/revisions' : null);
  const historical = revisionChoice ?? (requested && requested !== evaluation?.revisionId && revisions.data?.some(row => row.id === requested) ? requested : '');
  const viewed = historical || evaluation?.revisionId;
  const compare = useProcurement<Comparison>(viewed && (canRead || evaluation?.mayReadDraft) ? '/evaluation-revisions/' + viewed + '/comparison' : null);
  const selectedQuote = compare.data?.quotes.find(row => row.selected);
  const purchased = compare.data?.lines.filter(line => line.quoteId === selectedQuote?.id) ?? [];
  const canRate = current && !legacy && !historical && permits(project, 'receipt.confirm') && compare.data?.state === 'approved'
    && purchased.length > 0 && purchased.every(line => data.lines.some(item => item.id === line.proposalLineId && item.received));
  const canContinue = canWrite && !historical && compare.data?.mayContinue === true;
  const canEdit = current && (canWrite || compare.data?.mayEditOwnDraft) && !historical && !compare.data?.legacyApproval
    && ['draft', 'rejected', 'closed'].includes(compare.data?.state ?? '');
  const canSubmit = canWrite && canEdit && Boolean(selectedQuote) && !compare.data?.completedLines;
  function closeEditor() {
    show('');
    clearDraft();
  }
  return <Stack gap={2}>
    <Section title="Bảng so sánh nhà cung cấp">
      <ProposalContactFacts engineerName={data.revision.engineerName} engineerPhone={data.revision.engineerPhone}
        deliveryAddress={data.revision.deliveryAddress}/>
      <Pending error={register.error ?? compare.error} retry={() => {
        if (register.error) void register.refetch();
        else if (viewed) void compare.refetch();
      }}/>
      <Pick label="Bảng so sánh" value={evaluation?.id ?? ''} set={value => { setSelected(value); setHistorical(''); setSigners(['']); show(''); }}
        choices={(register.data?.items ?? []).map((row, i) => choice(row.id, (row.businessNumber ?? 'Bảng ' + (i + 1)) + ' · phiên bản ' + row.revision))}/>
      {evaluation && Boolean(revisions.data?.some(row => row.id !== evaluation.revisionId)) && <Pick label="Lịch sử phiên bản bảng giá"
        value={historical} set={value => { setHistorical(value); show(''); }} all="Phiên bản hiện hành"
        choices={(revisions.data ?? []).filter(row => row.id !== evaluation.revisionId).map(row => choice(row.id, 'Phiên bản ' + row.revision + ' · ' + date(row.recordedAt)))}/>}
      {compare.data && <>
        <Status value={compare.data.state}/>
        <Register title="So sánh chi phí" rows={compare.data.quotes} rowKey={row => row.id}
          headings={['Nhà cung cấp', 'Vận chuyển', 'Trước thuế', 'VAT', 'Sau thuế', 'Lựa chọn', 'Điều khoản']}
          render={row => [row.supplierSnapshot, money(row.shipping), money(row.subtotal), money(row.tax), money(row.total), row.selected ? 'Được chọn' : '', row.termsSnapshot]}/>
        <QuoteMatrix comparison={compare.data} data={data}/>
        {compare.data.fees.length > 0 && <Register title="Chi phí đi kèm" rows={compare.data.fees} rowKey={row => row.id!}
          headings={['Nội dung', 'NCC', 'Lượng', 'Đơn giá', 'VAT %', 'Dòng nguồn']}
          render={row => [row.description, compare.data?.quotes.find(quote => quote.id === row.quoteId)?.supplierSnapshot,
            number(row.quantity), money(row.unitPrice), number(row.taxRate), row.sourceRow]}/>}
        <Button variant="outlined" sx={{ alignSelf: 'flex-start', '@media print': { display: 'none' } }} onClick={() => window.print()}>In bảng so sánh</Button>
        {viewed && canRead && permits(project, 'report.export') && <ExportButton path={'/evaluation-revisions/' + viewed + '/comparison/export'}
          name="Bang so sanh gia.xlsx">Xuất bảng so sánh</ExportButton>}
        {compare.data.legacyApproval && <Section title="Ký duyệt từ Legacy">
          <Typography variant="body2">Người trình {compare.data.legacyApproval.submittedByName ?? 'Chưa đối soát'} · {date(compare.data.legacyApproval.submittedAt)}</Typography>
          {compare.data.state === 'pending' && <Alert severity={canContinue ? 'info' : 'warning'}>{canContinue
            ? 'Có thể tạo phiên bản ERP và trình ký lại. Lịch sử Legacy được giữ nguyên.'
            : 'Bước ký đang chờ đối soát dữ liệu hoặc người trình.'}</Alert>}
          <Register title="Bước duyệt giá" rows={compare.data.legacyApproval.steps} rowKey={row => String(row.position)}
            headings={['Bước', 'Người xử lý', 'Trạng thái', 'Ngày', 'Ý kiến']} render={row => [row.role ?? row.position + 1, row.name,
              <Status key="state" value={row.outcome ?? 'pending'}/>, date(row.recordedAt), row.reason]}/>
        </Section>}
        {compare.data.rounds.map(round => <Stack key={round.id} gap={1}>
          <Typography variant="subtitle2">Trình ngày {date(round.submittedAt)}</Typography>
          {procLink('/procurement/approvals' + query({ approvalTab: 'scope', round: round.id }), 'Mở hồ sơ ký duyệt')}
          <Register title="Lịch sử duyệt giá" rows={round.steps} rowKey={row => String(row.position)}
            headings={['Bước', 'Trạng thái', 'Ngày', 'Ý kiến']} render={row => [row.roleSnapshot ?? row.position + 1,
              <Status key="state" value={row.outcome ?? 'pending'}/>, date(row.recordedAt), row.reason]}/>
          <SignatureEvidence project={project.id} round={round.id}/>
        </Stack>)}
        {compare.data.rating && <Typography>Chất lượng {compare.data.rating.quality}/5 · Tiến độ {compare.data.rating.schedule}/5 · {compare.data.rating.note}</Typography>}
        {evaluation && canRate && !compare.data.rating && <SupplierRating key={'rating:' + evaluation.revisionId} evaluation={evaluation} path={path}/>}
        {viewed && canRead && <Documents key={'documents:' + viewed} project={project.id} targetId={viewed} kind="quotation"
          readOnly={Boolean(historical || compare.data.legacyApproval)}/>}
      </>}
      {(canStart || canWrite || canEdit) && <Stack direction="row" flexWrap="wrap" gap={1}>
        {canStart && <Button variant="contained" onClick={() => show('new')}>Lập bảng giá</Button>}
        {canWrite && canRead && !legacy && <Button variant="outlined" onClick={() => show('import')}>Nhập XLSX bảng giá</Button>}
        {evaluation && (canEdit || canContinue) && <Button variant="outlined" onClick={() => show('edit')}>{canContinue ? 'Tạo phiên bản ERP' : 'Sửa bảng giá'}</Button>}
      </Stack>}
      {canEdit && compare.data?.completedLines && <Alert severity="info">Bảng có dòng đã giao hoặc đã nhận. Có thể lưu nháp để đối chiếu.</Alert>}
      {canEdit && !canWrite && !compare.data?.completedLines && <Alert severity="info">Người có quyền trình ký bảng giá sẽ tiếp tục từ bản nháp.</Alert>}
      {canWrite && !historical && evaluation && compare.data?.withdrawal && <CommandForm label="Thu hồi lượt trình bảng giá" inline
        disabled={!withdrawReason.trim()} request={() => ({ path: path + '/' + evaluation.id + '/withdraw', body: {
          ...compare.data!.withdrawal, revisionId: evaluation.revisionId, reason: withdrawReason,
        } })}>
        <TextField size="small" label="Lý do thu hồi lượt trình" value={withdrawReason} onChange={event => setWithdrawReason(event.target.value)}/>
      </CommandForm>}
      {canSubmit && evaluation && <CommandForm label="Trình ký giá"
        disabled={signers.some(signer => !signer) || new Set(signers).size !== signers.length}
        request={() => ({ path: path + '/' + evaluation.id + '/submit', body: { revisionId: evaluation.revisionId, expectedVersion: evaluation.version, signers } })}>
        {signers.map((signer, index) => <Stack key={index} direction="row" gap={1} alignItems="center">
          <Participant project={project.id} kind="quotation" proposalId={id}
            label={index === 0 ? 'Người duyệt báo giá' : 'Người duyệt bước ' + (index + 1)} value={signer}
            set={value => setSigners(previous => previous.map((item, i) => i === index ? value : item))}/>
          {index > 0 && <Button onClick={() => setSigners(previous => previous.filter((_, i) => i !== index))}>Bỏ bước</Button>}
        </Stack>)}
        {signers.length < 3 && <Button onClick={() => setSigners(previous => [...previous, ''])}>Thêm bước duyệt</Button>}
      </CommandForm>}
    </Section>
    <DetailDrawer open={Boolean(editor === 'new' && canStart || editor === 'edit' && (canEdit || canContinue)
      || editor === 'import' && canWrite && canRead && !legacy)}
      close={closeEditor} wide title={editor === 'import' ? 'Nhập XLSX bảng giá' : editor === 'edit' ? canContinue ? 'Tạo phiên bản ERP' : 'Sửa bảng giá' : 'Lập bảng giá'}>
      {editor === 'import' && canRead && <QuotationWorkbook path={'/proposals/' + id + '/revisions/' + data.revision.id + '/workbooks/quotation'}
        done={result => { setSelected(result.id); show(''); }}/>}
      {(editor === 'new' && canStart || editor === 'edit' && (canEdit || canContinue)) && <QuoteEditor key={editor + (editor === 'edit' ? evaluation?.revisionId : '')}
        id={id} detail={data} draftLines={draftLines} existing={editor === 'edit' ? evaluation : undefined}
        comparison={editor === 'edit' ? compare.data : undefined} done={result => { setSelected(result.id); setHistorical(''); closeEditor(); }}/>}
    </DetailDrawer>
  </Stack>;
}

function QuoteMatrix({ comparison, data }: { comparison: Comparison; data: ProposalDetail }) {
  const prices = new Map(comparison.lines.map(row => [row.proposalLineId + ':' + row.quoteId, row]));
  const included = new Set(comparison.lines.map(row => row.proposalLineId));
  const control = new Map(data.control?.map(row => [row.id, row.normPrice]));
  return <Register sticky title="So sánh từng dòng" rows={data.lines.filter(row => included.has(row.id))} rowKey={row => row.id}
    headings={['Mã vật tư', 'Nội dung', 'ĐVT', 'Lượng đề xuất', 'Giá định mức', ...comparison.quotes.map(row => row.supplierSnapshot + (row.selected ? ' · Đã chọn' : ''))]}
    render={row => [row.code, row.description, row.unitSnapshot, number(row.requestedQuantity), money(control.get(row.id)), ...comparison.quotes.map(quote => {
      const cell = prices.get(row.id + ':' + quote.id);
      const norm = control.get(row.id);
      return cell && <Box sx={{ p: 1, borderRadius: 1, bgcolor: quote.selected ? 'success.light' : undefined,
        color: quote.selected ? 'text.primary' : undefined, minWidth: 125 }}>
        <Typography variant="body2" fontWeight={700}>{money(cell.unitPrice)}</Typography>
        <Typography variant="caption">{number(cell.quantity)} · VAT {number(cell.taxRate)}%</Typography>
        {norm != null && cell.unitPrice != null && <Typography variant="caption" display="block"
          color={cell.unitPrice > norm ? 'error.main' : 'text.secondary'}>Chênh đơn giá {money(cell.unitPrice - norm)}</Typography>}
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

function TrackingEditor({ id, data }: { id: string; data: ProposalDetail }) {
  const [line, choose] = useState('');
  const eligibleIds = new Set(data.control?.filter(item => item.mayTrack).map(item => item.id));
  const eligible = data.lines.filter(item => eligibleIds.has(item.id) && !item.received);
  const row = eligible.find(item => item.id === line);
  return <><Pick label="Dòng vật tư theo dõi" value={row?.id ?? ''} set={choose} choices={eligible.map(item => choice(item.id, item.description))}/>
    {row && <TrackingDates key={row.id + ':' + (row.trackingVersion ?? 0)} id={id} data={data} line={row}/>}</>;
}

function TrackingDates({ id, data, line }: { id: string; data: ProposalDetail; line: ProposalLine }) {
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
    {data.mayTrack && <CommandForm label="Lưu mốc đặt hàng" inline request={() => ({
      path: path + '/order', method: 'PUT', body: { ...refs, requestedOn: line.requestedOn, orderedOn: ordered || null, promisedOn: promised || null, committedOn: committed || null },
    })}>
      <TextField label="Ngày đặt" size="small" type="date" value={ordered} onChange={e => order(e.target.value)} slotProps={{ inputLabel: { shrink: true } }}/>
      <TextField label="Cam kết giám sát" size="small" type="date" value={committed} onChange={e => commit(e.target.value)} slotProps={{ inputLabel: { shrink: true } }}/>
      <TextField label="NCC hẹn giao" size="small" type="date" value={promised} onChange={e => promise(e.target.value)} slotProps={{ inputLabel: { shrink: true } }}/>
    </CommandForm>}
    {data.mayDeliver && !line.received && <CommandForm label="Ghi nhận đã giao" disabled={!delivered} inline request={() => ({
      path: path + '/delivery', method: 'PUT', body: { ...refs, deliveredOn: delivered },
    })}>
      <TextField label="Ngày thực giao" size="small" type="date" value={delivered} onChange={e => deliver(e.target.value)} slotProps={{ inputLabel: { shrink: true } }}/>
    </CommandForm>}
    {data.mayUpdateDocuments && <CommandForm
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
  const receipt = current && !data.revision.legacyState && data.state === 'approved' && permits(project, 'receipt.confirm') && permits(project, 'attachment.write');
  return <Stack gap={2}>
    <Section title="Đặt hàng và giao nhận">
      <ProposalContactFacts engineerName={data.revision.engineerName} engineerPhone={data.revision.engineerPhone}
        deliveryAddress={data.revision.deliveryAddress}/>
      <Register title="Tiến độ dòng vật tư" rows={data.lines} rowKey={row => row.id}
        headings={['Vật tư', 'Số lượng', 'Ngày đặt', 'NCC hẹn', 'Đã giao', 'Xác nhận nhận']}
        render={row => [row.description, number(row.requestedQuantity), date(row.orderedOn), date(row.promisedOn), date(row.deliveredOn), row.received ? 'Đã nhận' : 'Chưa nhận']}/>
      {current && (data.mayTrack || data.mayDeliver) && data.control?.some(row => row.mayTrack)
        && <TrackingEditor id={id} data={data}/>}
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
