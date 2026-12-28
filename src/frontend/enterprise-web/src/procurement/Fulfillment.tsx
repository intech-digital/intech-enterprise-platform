import { useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Accordion, AccordionDetails, AccordionSummary, Alert, Autocomplete, Box, Button, Checkbox, Chip, FormControlLabel, Stack, Table, TableBody, TableCell, TableContainer, TableHead, TableRow, TextField, Typography } from '@mui/material';
import { permits, query, useProcurement, type Choice, type Outcome, type Page, type Project } from './api';
import { EvidenceField, Participant, QuotationWorkbook } from './forms';
import { Documents, SignatureEvidence } from './Documents';
import { DecimalField, CommandForm, DetailDrawer, ExportButton, FormGrid, Pagination, Pending, Pick, Register, Section, Status, choice, date, money, number, procLink, readDecimalInput, showDecimalInput } from './shared';
import type { ProposalDetail, ProposalLine } from './Proposals';
import { ProposalContactFacts } from './Proposals';

interface Evaluation { id: string; businessNumber: string | null; title: string | null; revisionId: string; proposalRevisionId: string; revision: number; version: number; recordedAt: string | null; legacyState: string | null; mayReadDraft?: boolean; mayReadComparison?: boolean }
interface QuoteCell { quoteId: string; proposalLineId: string; description: string; unitPrice: number | null; taxRate: number | null; quantity: number | null; quantityChangeReason: string | null; note: string | null; materialCode: string | null; unitSnapshot: string | null; requestedQuantity: number | null }
interface QuoteOption { id: string; supplierId: string | null; supplierSnapshot: string; selected: boolean; subtotal: number; tax: number; total: number;
  shipping: number | null; shippingTaxRate: number | null; termsSnapshot: string | null }
interface Fee { id?: string; quoteId?: string; description: string; unit: string | null; quantity: number; unitPrice: number | null; taxRate: number; sourceRow: number | null }
type FeeInput = Omit<Fee, 'quantity' | 'unitPrice' | 'taxRate'> & { quantity: string; unitPrice: string; taxRate: string };
interface Comparison { revision?: { title: string | null; note: string | null; proposalRevisionId: string }; quotes: QuoteOption[]; lines: QuoteCell[]; fees: Fee[]; state: string;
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

function quoteFormula(raw: string) {
  const expression = raw.slice(1).replace(/\s/g, '').replace(/[×x]/gi, '*').replace(/[÷:]/g, '/');
  const tokens = expression.match(/\d[\d.,]*|[()+*/%-]/g) ?? [];
  if (!tokens.length || tokens.join('') !== expression) return NaN;
  let index = 0;
  function factor(): number {
    const token = tokens[index++];
    let value: number;
    if (token === '(') {
      value = sum();
      if (tokens[index++] !== ')') return NaN;
    } else if (token === '+' || token === '-') {
      value = (token === '-' ? -1 : 1) * factor();
    } else {
      value = token ? Number(readDecimalInput(token)) : NaN;
    }
    if (tokens[index] === '%') { index++; value /= 100; }
    return value;
  }
  function product() {
    let value = factor();
    while (tokens[index] === '*' || tokens[index] === '/') {
      const operator = tokens[index++];
      const operand = factor();
      value = operator === '*' ? value * operand : value / operand;
    }
    return value;
  }
  function sum() {
    let value = product();
    while (tokens[index] === '+' || tokens[index] === '-') {
      const operator = tokens[index++];
      const operand = product();
      value = operator === '+' ? value + operand : value - operand;
    }
    return value;
  }
  const result = sum();
  return index === tokens.length && Number.isFinite(result) && result >= 0 ? Math.round(result * 100) / 100 : NaN;
}

function QuotePriceField({ label, value, change, placeholder = 'Đơn giá' }: {
  label: string; value: string; change: (value: string) => void; placeholder?: string;
}) {
  const [formula, setFormula] = useState('');
  return <TextField size="small" fullWidth value={formula || showDecimalInput(value)} placeholder={placeholder}
    slotProps={{ htmlInput: { 'aria-label': label, maxLength: 96 } }} error={Boolean(formula && !Number.isFinite(quoteFormula(formula)))}
    onChange={event => {
      const raw = event.target.value;
      if (raw.startsWith('=')) {
        const result = quoteFormula(raw);
        event.target.setCustomValidity(Number.isFinite(result) ? '' : 'Kiểm tra công thức đơn giá.');
        setFormula(raw);
        if (Number.isFinite(result)) change(String(result));
      } else {
        const parsed = readDecimalInput(raw);
        if (parsed === undefined) return;
        event.target.setCustomValidity(Number.isFinite(Number(parsed)) && Number(parsed) >= 0 ? '' : 'Kiểm tra đơn giá.');
        setFormula('');
        change(parsed);
      }
    }}
    onBlur={() => { if (formula && Number.isFinite(quoteFormula(formula))) setFormula(''); }}
    onKeyDown={event => {
      if (event.key === 'Enter' && formula) {
        event.preventDefault();
        event.currentTarget.querySelector('input')?.blur();
      }
    }}/>;
}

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
  const [title, setTitle] = useState(comparison?.revision?.title ?? '');
  const [note, setNote] = useState(comparison?.revision?.note ?? '');
  const [lineNotes, setLineNotes] = useState<Record<string, string>>(() => Object.fromEntries((comparison?.lines ?? []).map(line => [line.proposalLineId, line.note ?? ''])));
  const [showNotes, setShowNotes] = useState(Boolean(comparison?.lines.some(line => line.note)));
  const eligibleIds = new Set(detail.control?.filter(line => line.mayQuote).map(line => line.id));
  const existingIds = new Set(comparison?.lines.map(line => line.proposalLineId));
  const [lineIds, setLines] = useState(comparison ? [...existingIds] : (draftLines ?? [...eligibleIds]));
  const [quantities, setQuantities] = useState<Record<string, string>>(() => Object.fromEntries((comparison?.lines ?? []).map(line => [line.proposalLineId, String(line.quantity ?? '')])));
  const [reasons, setReasons] = useState<Record<string, string>>(() => Object.fromEntries((comparison?.lines ?? []).map(line => [line.proposalLineId, line.quantityChangeReason ?? ''])));
  const chosenLines = detail.lines.filter(line => lineIds.includes(line.id));
  const forReference = chosenLines.some(line => line.deliveredOn || line.received);
  const path = '/proposals/' + id + '/evaluations';
  function change(index: number, patch: Partial<FormOption>) {
    setOptions(options.map((option, i) => index === i ? { ...option, ...patch } : option));
  }
  function request() {
    const quote = {
      title, note, proposalRevisionId: detail.revision.id, selectedSupplierId: forReference ? null : selected || null,
      options: options.map(row => ({
        supplierId: row.supplierId, shipping: row.shipping ? Number(row.shipping) : null, shippingVat: Number(row.vat),
        deliveryTerms: row.delivery, paymentTerms: row.payment, warrantyTerms: row.warranty,
        fees: row.fees.map(fee => ({ description: fee.description, unit: fee.unit, quantity: Number(fee.quantity),
          unitPrice: fee.unitPrice ? Number(fee.unitPrice) : null, vat: Number(fee.taxRate), sourceRow: fee.sourceRow })),
        lines: chosenLines.map(line => ({ proposalLineId: line.id, quantity: Number(quantities[line.id] ?? line.requestedQuantity),
          quantityChangeReason: reasons[line.id] || null, note: lineNotes[line.id] || null, vat: Number(row.rates[line.id] ?? 8),
          unitPrice: row.prices[line.id] ? Number(row.prices[line.id]) : null })),
      })),
    };
    return existing ? { path: path + '/' + existing.id, method: 'PUT' as const, body: { previousRevisionId: existing.revisionId, expectedVersion: existing.version, quote } }
      : { path, body: quote };
  }
  const supplierChoices = suppliers.data?.items ?? [];
  const availableLines = detail.lines.filter(line => eligibleIds.has(line.id) || existingIds.has(line.id));
  const lockedLines = Boolean(existing && detail.revision.legacyState);
  const control = new Map(detail.control?.map(row => [row.id, row.normPrice]));
  const quantity = (line: ProposalLine) => Number(quantities[line.id] ?? line.requestedQuantity);
  const totals = options.map(option => {
    let subtotal = Number(option.shipping);
    let vat = subtotal * Number(option.vat) / 100;
    for (const line of chosenLines) {
      const amount = quantity(line) * Number(option.prices[line.id] ?? '');
      subtotal += amount;
      vat += amount * Number(option.rates[line.id] ?? 8) / 100;
    }
    for (const fee of option.fees) {
      const amount = Number(fee.quantity) * Number(fee.unitPrice);
      subtotal += amount;
      vat += amount * Number(fee.taxRate) / 100;
    }
    const tax = Math.round(vat);
    const complete = Boolean(option.supplierId) && chosenLines.length > 0 &&
      chosenLines.every(line => Number(option.prices[line.id]) > 0) && option.fees.every(fee => fee.unitPrice !== '');
    return { subtotal, tax, total: subtotal + tax, complete };
  });
  const completeTotals = totals.filter(row => row.complete);
  const best = completeTotals.length > 1 ? Math.min(...completeTotals.map(row => row.total)) : null;
  const selectedName = supplierChoices.find(row => row.id === selected)?.name;
  const optionName = (option: FormOption, i: number) => supplierChoices.find(row => row.id === option.supplierId)?.name ?? 'Phương án ' + (i + 1);
  const chosen = (option: FormOption) => Boolean(!forReference && option.supplierId && (selected === option.supplierId || options.length === 1));
  const missingQuantity = chosenLines.some(line => quantity(line) <= 0 || quantity(line) !== line.requestedQuantity && !reasons[line.id]?.trim());
  const missingSupplier = options.some(row => !row.supplierId) || new Set(options.map(row => row.supplierId)).size !== options.length;
  const invalidFee = options.some(row => row.fees.some(fee => !fee.description.trim() || Number(fee.quantity) <= 0));
  const cannotSave = !chosenLines.length || missingQuantity || missingSupplier || invalidFee;

  return <CommandForm label={existing ? 'Lưu bản sửa báo giá' : 'Lưu bảng so sánh'} request={request} disabled={cannotSave} onDone={done}>
    <Pending loading={suppliers.isLoading} error={suppliers.error} retry={() => void suppliers.refetch()}/>
    <Stack className="no-print" gap={2}>
      {suppliers.data?.count === 0 && <Alert severity="warning">Dự án chưa có nhà cung cấp trong danh mục.</Alert>}
      <TextField size="small" label="Tên bảng so sánh" placeholder="Ví dụ: Vật tư nhôm, đợt 1" value={title}
        onChange={event => setTitle(event.target.value)} slotProps={{ htmlInput: { maxLength: 160 } }}/>
      <Accordion disableGutters elevation={0} defaultExpanded={!chosenLines.length}
        sx={{ border: 1, borderColor: 'divider', borderRadius: '10px !important', '&::before': { display: 'none' } }}>
        <AccordionSummary expandIcon={<span aria-hidden="true">⌄</span>}>
          <Stack direction="row" gap={1} alignItems="center">
            <Typography fontWeight={700}>Vật tư trong bảng</Typography><Chip size="small" label={chosenLines.length + ' dòng đã chọn'}/>
          </Stack>
        </AccordionSummary>
        <AccordionDetails sx={{ pt: 0 }}>
          {!lockedLines && <Stack direction="row" gap={1} sx={{ mb: 1 }}>
            <Button size="small" onClick={() => setLines(availableLines.map(line => line.id))}>Chọn tất cả</Button>
            <Button size="small" onClick={() => setLines([])}>Bỏ chọn</Button>
          </Stack>}
          <Box sx={{ maxHeight: 240, overflow: 'auto' }}>
            {availableLines.map(line => <Box key={line.id} component="label" sx={{ display: 'flex', alignItems: 'center', borderTop: 1, borderColor: 'divider' }}>
              <Checkbox size="small" checked={lineIds.includes(line.id)} disabled={lockedLines}
                onChange={event => setLines(event.target.checked ? [...lineIds, line.id] : lineIds.filter(item => item !== line.id))}/>
              <Box sx={{ flex: 1, minWidth: 0, py: .6 }}><Typography variant="body2">{line.description}</Typography>
                <Typography variant="caption" color="text.secondary">{line.code} · {number(line.requestedQuantity)} {line.unitSnapshot}</Typography></Box>
            </Box>)}
          </Box>
        </AccordionDetails>
      </Accordion>
      <Stack direction="row" alignItems="center" justifyContent="space-between" flexWrap="wrap" gap={1}>
        <Typography component="h3" variant="subtitle1" fontWeight={800}>So sánh báo giá</Typography>
        <Stack direction="row" gap={1} flexWrap="wrap">
          <Button size="small" onClick={() => setShowNotes(!showNotes)}>{showNotes ? 'Ẩn ghi chú dòng' : 'Hiện ghi chú dòng'}</Button>
          <Button size="small" variant="outlined" disabled={options.length >= 5} onClick={() => setOptions([...options, blankOption()])}>Thêm nhà cung cấp</Button>
        </Stack>
      </Stack>
      <TableContainer role="region" aria-label="Nhập đơn giá và VAT" tabIndex={0} sx={{
        maxHeight: '67vh', border: 1, borderColor: 'divider', borderRadius: 1.5, bgcolor: 'background.paper',
        '& .MuiTableCell-root': { verticalAlign: 'top', px: 1.25, overflowWrap: 'anywhere' },
      }}>
        <Table stickyHeader size="small" sx={{ tableLayout: 'fixed', minWidth: 490 + 205 * options.length }}>
          <colgroup><col style={{ width: 245 }}/><col style={{ width: 120 }}/><col style={{ width: 125 }}/>{options.map((_, i) => <col key={i}/>)}</colgroup>
          <TableHead><TableRow>
            <TableCell scope="col">Vật tư</TableCell><TableCell scope="col">SL mua</TableCell><TableCell scope="col">Giá định mức</TableCell>
            {options.map((option, i) => <TableCell scope="col" key={i} sx={{ bgcolor: chosen(option) ? 'success.light' : undefined }}>
              <Stack gap={.75}>
                <Autocomplete size="small" options={supplierChoices.filter(row => row.id === option.supplierId || !options.some(item => item.supplierId === row.id))}
                  value={supplierChoices.find(row => row.id === option.supplierId) ?? null} getOptionLabel={row => row.name}
                  isOptionEqualToValue={(row, value) => row.id === value.id}
                  onChange={(_, row) => {
                    const supplierId = row?.id ?? '';
                    if (option.supplierId === selected) choose('');
                    change(i, { supplierId });
                  }} renderInput={params => <TextField {...params} label={'Nhà cung cấp ' + (i + 1)}/>}/>
                <Stack direction="row" flexWrap="wrap" gap={.5}>
                  {!forReference && <Button size="small" disabled={!option.supplierId} aria-pressed={chosen(option)}
                    onClick={() => choose(option.supplierId)}>{chosen(option) ? 'Đã chọn NCC' : 'Chọn NCC này'}</Button>}
                  {options.length > 1 && <Button size="small" onClick={() => {
                    if (option.supplierId === selected) choose('');
                    setOptions(options.filter((_, index) => i !== index));
                  }}>Bỏ NCC</Button>}
                </Stack>
              </Stack>
            </TableCell>)}
          </TableRow></TableHead>
          <TableBody>
            {chosenLines.map(line => {
              const offered = options.map(option => Number(option.prices[line.id])).filter(value => value > 0);
              const lowest = offered.length > 1 ? Math.min(...offered) : null;
              const label = line.description;
              return <TableRow key={line.id}>
                <TableCell component="th" scope="row">
                  <Typography variant="body2" fontWeight={700}>{label}</Typography>
                  <Typography variant="caption" color="text.secondary">{line.code} · {line.unitSnapshot}</Typography>
                  {showNotes && <TextField fullWidth size="small" margin="dense" label={'Ghi chú · ' + label}
                    value={lineNotes[line.id] ?? ''} onChange={event => setLineNotes({ ...lineNotes, [line.id]: event.target.value })}
                    slotProps={{ htmlInput: { maxLength: 400 } }}/>}
                </TableCell>
                <TableCell>
                  <DecimalField fullWidth size="small" inputLabel={'Lượng báo giá · ' + label} value={quantities[line.id] ?? line.requestedQuantity}
                    change={value => setQuantities({ ...quantities, [line.id]: value })} min={0}/>
                  <Typography variant="caption" color="text.secondary">Đề xuất {number(line.requestedQuantity)}</Typography>
                  {quantity(line) !== line.requestedQuantity && <TextField fullWidth size="small" margin="dense" required
                    placeholder="Lý do" value={reasons[line.id] ?? ''} onChange={event => setReasons({ ...reasons, [line.id]: event.target.value })}
                    slotProps={{ htmlInput: { 'aria-label': 'Lý do đổi lượng · ' + label, maxLength: 1200 } }}/>}
                </TableCell>
                <TableCell>{money(control.get(line.id))}</TableCell>
                {options.map((option, i) => {
                  const field = label + (options.length > 1 ? ' · phương án ' + (i + 1) : '');
                  const price = Number(option.prices[line.id]);
                  const rate = option.rates[line.id] ?? '8';
                  return <TableCell key={i} sx={{ bgcolor: chosen(option) ? 'action.selected' : undefined }}>
                    <Stack direction="row" gap={.75}>
                      <QuotePriceField label={'Đơn giá · ' + field} value={option.prices[line.id] ?? ''}
                        change={value => change(i, { prices: { ...option.prices, [line.id]: value } })}/>
                      <DecimalField size="small" inputLabel={'VAT % · ' + field} value={rate} min={0} max={100} sx={{ width: 58, flexShrink: 0 }}
                        change={value => change(i, { rates: { ...option.rates, [line.id]: value } })}/>
                    </Stack>
                    <Typography variant="caption" color={price === lowest ? 'success.dark' : 'text.secondary'} fontWeight={price === lowest ? 750 : 400}>
                      {price > 0 ? money(quantity(line) * price) : 'Chưa có giá'}{price === lowest ? ' · Giá thấp nhất' : ''}
                    </Typography>
                  </TableCell>;
                })}
              </TableRow>;
            })}
            <TableRow>
              <TableCell component="th" scope="row" colSpan={3}>Vận chuyển <Typography variant="caption" display="block" color="text.secondary">Chi phí cả đơn</Typography></TableCell>
              {options.map((option, i) => <TableCell key={i}><Stack direction="row" gap={.75}>
                <QuotePriceField label={'Vận chuyển · ' + optionName(option, i)} placeholder="0" value={option.shipping}
                  change={shipping => change(i, { shipping })}/>
                <DecimalField size="small" inputLabel={'VAT % vận chuyển · ' + optionName(option, i)} value={option.vat} min={0} max={100}
                  change={vat => change(i, { vat })} sx={{ width: 58, flexShrink: 0 }}/>
              </Stack></TableCell>)}
            </TableRow>
            {(['subtotal', 'tax', 'total'] as const).map((key, index) => <TableRow key={key} sx={{ bgcolor: key === 'total' ? 'action.selected' : 'action.hover' }}>
              <TableCell component="th" scope="row" colSpan={3} sx={{ fontWeight: 750 }}>{['Cộng trước thuế', 'Thuế GTGT', 'Tổng sau thuế'][index]}</TableCell>
              {totals.map((result, i) => <TableCell key={i} sx={{ fontWeight: key === 'total' ? 800 : 500 }}>{money(result[key])}
                {key === 'total' && <Typography display="block" variant="caption" color={result.total === best && result.complete ? 'success.dark' : 'text.secondary'}>
                  {result.complete ? result.total === best ? 'Tổng thấp nhất' : '' : 'Báo giá chưa đủ'}
                </Typography>}</TableCell>)}
            </TableRow>)}
            {(['delivery', 'payment', 'warranty'] as const).map((key, index) => {
              const term = ['Thời gian giao hàng', 'Điều kiện thanh toán', 'Thời gian bảo hành'][index];
              return <TableRow key={key}>
                <TableCell component="th" scope="row" colSpan={3}>{term}</TableCell>
                {options.map((option, i) => <TableCell key={i}><TextField size="small" fullWidth value={option[key]}
                  placeholder={['Ví dụ 5 ngày', 'Ví dụ 30 ngày sau giao', 'Ví dụ 12 tháng'][index]}
                  onChange={event => change(i, { [key]: event.target.value })}
                  slotProps={{ htmlInput: { 'aria-label': term + ' · ' + optionName(option, i), maxLength: 400 } }}/></TableCell>)}
              </TableRow>;
            })}
          </TableBody>
        </Table>
      </TableContainer>
      <Typography variant="caption" color="text.secondary">Mỗi ô báo giá gồm đơn giá trước thuế và VAT %. Có thể nhập công thức đơn giản như =200.000/2.</Typography>
      <Accordion disableGutters elevation={0} sx={{ border: 1, borderColor: 'divider', borderRadius: '10px !important', '&::before': { display: 'none' } }}>
        <AccordionSummary expandIcon={<span aria-hidden="true">⌄</span>}>
          <Typography fontWeight={700}>Chi phí đi kèm {options.some(row => row.fees.length) ? '· ' + options.reduce((sum, row) => sum + row.fees.length, 0) : ''}</Typography>
        </AccordionSummary>
        <AccordionDetails><Stack gap={2}>
          {options.map((option, i) => <Box key={i}>
            <Typography variant="subtitle2" sx={{ mb: .5 }}>{optionName(option, i)}</Typography>
            <QuoteFees fees={option.fees} update={fees => change(i, { fees })}/>
          </Box>)}
        </Stack></AccordionDetails>
      </Accordion>
      <TextField size="small" label="Ghi chú trình ký" multiline minRows={2} value={note}
        placeholder="Lý do chọn nhà cung cấp, điều kiện riêng hoặc lưu ý cho người duyệt"
        onChange={event => setNote(event.target.value)} slotProps={{ htmlInput: { maxLength: 1200 } }}/>
      {forReference && <Alert severity="info">Các dòng đã giao hoặc đã nhận chỉ lưu bảng giá để đối chiếu.</Alert>}
      {!forReference && <Typography variant="body2" color="text.secondary">
        {selectedName ? 'NCC đề nghị: ' + selectedName : options.length === 1 ? 'ERP chọn NCC duy nhất khi lưu.' : 'Có thể lưu nháp và chọn NCC đề nghị sau.'}
      </Typography>}
      {cannotSave && <Typography variant="body2" color="text.secondary">
        {!chosenLines.length ? 'Chọn ít nhất một dòng vật tư.' : missingSupplier ? 'Chọn nhà cung cấp cho từng phương án.'
          : missingQuantity ? 'Kiểm tra số lượng mua và bổ sung lý do nếu khác đề xuất.' : 'Điền nội dung và số lượng cho chi phí đi kèm.'}
      </Typography>}
      <Button size="small" variant="outlined" sx={{ alignSelf: 'flex-start' }} disabled={!chosenLines.length} onClick={() => window.print()}>Xem / in PDF nháp</Button>
    </Stack>
    <Box sx={{ display: 'none', '@media print': { display: 'block' } }}>
      <Typography variant="h6" fontWeight={800}>{title || 'Bảng so sánh nhà cung cấp'} · Bản nháp</Typography>
      <Register title="Bản nháp báo giá" rows={chosenLines} rowKey={line => line.id}
        headings={['Vật tư', 'ĐVT', 'SL mua', ...options.map(optionName), 'Ghi chú']}
        render={line => [line.description, line.unitSnapshot, number(quantity(line)), ...options.map(option =>
          option.prices[line.id] ? money(Number(option.prices[line.id])) + ' · VAT ' + (option.rates[line.id] ?? 8) + '%' : '—'),
          [lineNotes[line.id], reasons[line.id]].filter(Boolean).join(' · ')]}/>
      <Register title="Tổng hợp nháp" rows={options} rowKey={option => String(options.indexOf(option))}
        headings={['Nhà cung cấp', 'Vận chuyển', 'Trước thuế', 'VAT', 'Sau thuế', 'Giao hàng', 'Thanh toán', 'Bảo hành']}
        render={(option, i) => [optionName(option, i) + (chosen(option) ? ' · Đề nghị' : ''), money(Number(option.shipping)),
          money(totals[i].subtotal), money(totals[i].tax), money(totals[i].total), option.delivery, option.payment, option.warranty]}/>
      {note && <Typography variant="body2" sx={{ whiteSpace: 'pre-wrap' }}>{note}</Typography>}
    </Box>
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
  const [offset, setOffset] = useState(0);
  const pageSize = 25;
  const register = useProcurement<Page<Evaluation>>(data.mayReadEvaluation || data.mayDraftEvaluation ? path + query({ offset, limit: pageSize }) : null);
  const [params] = useSearchParams();
  const [selected, setSelected] = useState('');
  const [revisionChoice, setHistorical] = useState<string>();
  const [editor, show] = useState(draftLines?.length ? 'new' : '');
  const [signers, setSigners] = useState(['']);
  const [withdrawReason, setWithdrawReason] = useState('');
  const requested = params.get('evaluationRevision');
  const requestedEvaluation = params.get('evaluation');
  const evaluation = register.data?.items.find(row => selected ? row.id === selected : row.revisionId === requested || row.id === requestedEvaluation)
    ?? register.data?.items[0];
  const revisions = useProcurement<{ id: string; revision: number; recordedAt: string }[]>(evaluation && canRead ? path + '/' + evaluation.id + '/revisions' : null);
  const historical = revisionChoice || (revisionChoice === undefined && requested && requested !== evaluation?.revisionId
    && revisions.data?.some(row => row.id === requested) ? requested : '');
  const viewed = historical || evaluation?.revisionId;
  const mayRead = evaluation?.mayReadComparison ?? (canRead || evaluation?.mayReadDraft);
  const compare = useProcurement<Comparison>(viewed && mayRead ? '/evaluation-revisions/' + viewed + '/comparison' : null);
  const selectedQuote = compare.data?.quotes.find(row => row.selected);
  const purchased = compare.data?.lines.filter(line => line.quoteId === selectedQuote?.id) ?? [];
  const canRate = current && !legacy && !historical && permits(project, 'receipt.confirm') && compare.data?.state === 'approved'
    && purchased.length > 0 && purchased.every(line => data.lines.some(item => item.id === line.proposalLineId && item.received));
  const matchesRevision = !evaluation?.proposalRevisionId || evaluation.proposalRevisionId === data.revision.id;
  const canContinue = canWrite && matchesRevision && !historical && compare.data?.mayContinue === true;
  const canEdit = current && matchesRevision && (canWrite || compare.data?.mayEditOwnDraft) && !historical && !compare.data?.legacyApproval
    && ['draft', 'rejected', 'closed'].includes(compare.data?.state ?? '');
  const canSubmit = canWrite && canEdit && Boolean(selectedQuote) && !compare.data?.completedLines;
  function closeEditor() {
    show('');
    clearDraft();
  }
  return <Stack gap={2}>
    <Section title="Bảng so sánh nhà cung cấp">
      <Stack direction={{ xs: 'column', sm: 'row' }} alignItems={{ sm: 'center' }} justifyContent="space-between" gap={1} flexWrap="wrap">
        <Typography variant="body2" color="text.secondary">{register.data ? register.data.count + ' bảng đã lưu' : 'Lịch sử bảng giá'}</Typography>
        {(canStart || canWrite && canRead && !legacy) && <Stack direction="row" flexWrap="wrap" gap={1} sx={{ '@media print': { display: 'none' } }}>
          {canWrite && canRead && !legacy && <Button variant="outlined" onClick={() => show('import')}>Nhập XLSX bảng giá</Button>}
          {canStart && <Button variant="contained" onClick={() => show('new')}>Lập bảng giá</Button>}
        </Stack>}
      </Stack>
      <Pending loading={register.isLoading || compare.isLoading} error={register.error ?? compare.error} retry={() => {
        if (register.error) void register.refetch();
        else if (viewed) void compare.refetch();
      }}/>
      {register.data?.count === 0 && <Alert severity="info" variant="outlined">Chưa có bảng so sánh trong phạm vi của đề xuất này.</Alert>}
      {Boolean(register.data?.items.length) && <Pick label="Bảng so sánh" value={evaluation?.id ?? ''}
        set={value => { setSelected(value); setHistorical(''); setSigners(['']); show(''); }}
        choices={(register.data?.items ?? []).map((row, i) => choice(row.id, [row.title, row.businessNumber, !row.title && !row.businessNumber ? 'Bảng ' + (offset + i + 1) : null,
          'Phiên bản ' + row.revision, row.recordedAt ? date(row.recordedAt) : null].filter(Boolean).join(' · ')))}/>}
      <Pagination offset={offset} count={register.data?.count ?? 0} size={pageSize} change={value => { setOffset(value); setSelected(''); setHistorical(''); setSigners(['']); }}/>
      {evaluation && !mayRead && <Stack direction="row" gap={1} alignItems="center" flexWrap="wrap">
        {evaluation.legacyState && <Status value={evaluation.legacyState}/>}
        <Typography variant="body2" color="text.secondary">Tài khoản hiện chỉ được xem thông tin hồ sơ. Cần quyền đọc bảng giá và giá mua trong phạm vi đề xuất để xem chi tiết.</Typography>
      </Stack>}
      {evaluation && Boolean(revisions.data?.some(row => row.id !== evaluation.revisionId)) && <Pick label="Lịch sử phiên bản bảng giá"
        value={historical} set={value => { setHistorical(value); show(''); }} all="Phiên bản hiện hành"
        choices={(revisions.data ?? []).filter(row => row.id !== evaluation.revisionId).map(row => choice(row.id, 'Phiên bản ' + row.revision + ' · ' + date(row.recordedAt)))}/>}
      {compare.data && <>
        <Stack direction="row" gap={1} alignItems="center" flexWrap="wrap">
          <Status value={compare.data.state}/>
          {compare.data.legacyApproval && <Chip size="small" label="Nhập từ Legacy" variant="outlined"/>}
          {evaluation && (canEdit || canContinue) && <Button variant="outlined" onClick={() => show('edit')}>{canContinue ? 'Tạo phiên bản ERP' : 'Sửa bảng giá'}</Button>}
        </Stack>
        {compare.data.revision?.note && <Typography variant="body2" sx={{ whiteSpace: 'pre-wrap' }}>{compare.data.revision.note}</Typography>}
        <Register title="So sánh chi phí" rows={compare.data.quotes} rowKey={row => row.id}
          headings={['Nhà cung cấp', 'Vận chuyển', 'Trước thuế', 'VAT', 'Sau thuế', 'Lựa chọn', 'Điều khoản']}
          render={row => {
            const [delivery, payment, warranty, ...other] = row.termsSnapshot?.split(' | ') ?? [];
            const terms = [delivery && 'Giao hàng · ' + delivery, payment && 'Thanh toán · ' + payment,
              warranty && 'Bảo hành · ' + warranty, ...other].filter(Boolean);
            return [row.supplierSnapshot, money(row.shipping), money(row.subtotal), money(row.tax), money(row.total),
              row.selected ? <Chip size="small" color="success" label="Được chọn"/> : '', terms.length > 0 && <Stack gap={.25}>
                {terms.map((term, i) => <Typography variant="body2" key={i}>{term}</Typography>)}
              </Stack>];
          }}/>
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
      close={closeEditor} wide workspace={editor !== 'import'} printable={editor !== 'import'}
      title={editor === 'import' ? 'Nhập XLSX bảng giá' : editor === 'edit' ? canContinue ? 'Tạo phiên bản ERP' : 'Sửa bảng giá' : 'Lập bảng giá'}>
      {editor === 'import' && canRead && <QuotationWorkbook path={'/proposals/' + id + '/revisions/' + data.revision.id + '/workbooks/quotation'}
        done={result => { setOffset(0); setSelected(result.id); setHistorical(''); show(''); }}/>}
      {(editor === 'new' && canStart || editor === 'edit' && (canEdit || canContinue)) && <QuoteEditor key={editor + (editor === 'edit' ? evaluation?.revisionId : '')}
        id={id} detail={data} draftLines={draftLines} existing={editor === 'edit' ? evaluation : undefined}
        comparison={editor === 'edit' ? compare.data : undefined} done={result => { setOffset(0); setSelected(result.id); setHistorical(''); closeEditor(); }}/>}
    </DetailDrawer>
  </Stack>;
}

function QuoteMatrix({ comparison, data }: { comparison: Comparison; data: ProposalDetail }) {
  const prices = new Map(comparison.lines.map(row => [row.proposalLineId + ':' + row.quoteId, row]));
  const rows = [...new Map(comparison.lines.map(row => [row.proposalLineId, row])).values()];
  const control = new Map(data.control?.map(row => [row.id, row.normPrice]));
  return <Register sticky title="So sánh từng dòng" rows={rows} rowKey={row => row.proposalLineId}
    headings={['Vật tư', 'ĐVT', 'SL đề xuất', 'Giá định mức', ...comparison.quotes.map(row => row.supplierSnapshot + (row.selected ? ' · Đã chọn' : ''))]}
    render={row => {
      const line = data.lines.find(line => line.id === row.proposalLineId);
      const norm = control.get(row.proposalLineId);
      const offers = comparison.quotes.map(quote => prices.get(row.proposalLineId + ':' + quote.id)?.unitPrice ?? 0).filter(price => price > 0);
      const lowest = offers.length > 1 ? Math.min(...offers) : null;
      return [<Stack gap={.25} sx={{ minWidth: 145, overflowWrap: 'anywhere' }}>
        <Typography variant="body2" fontWeight={700}>{row.description}</Typography>
        <Typography variant="caption" color="text.secondary">{row.materialCode ?? line?.code}</Typography>
      </Stack>, row.unitSnapshot ?? line?.unitSnapshot, number(row.requestedQuantity ?? line?.requestedQuantity), money(norm), ...comparison.quotes.map(quote => {
        const cell = prices.get(row.proposalLineId + ':' + quote.id);
        const isLowest = lowest != null && cell?.unitPrice === lowest;
        return cell && <Box sx={{ p: 1, borderRadius: 1, bgcolor: quote.selected ? 'action.selected' : undefined, minWidth: 125 }}>
        <Typography variant="body2" color={isLowest ? 'success.dark' : 'text.primary'} fontWeight={700}>{money(cell.unitPrice)}</Typography>
        <Typography variant="caption">{number(cell.quantity)} · VAT {number(cell.taxRate)}%</Typography>
        {quote.selected && norm != null && cell.unitPrice != null && <Typography variant="caption" display="block"
          color={cell.unitPrice > norm ? 'error.main' : 'text.secondary'}>Chênh định mức {money(cell.unitPrice - norm)}</Typography>}
        {cell.quantityChangeReason && <Typography variant="caption" display="block">{cell.quantityChangeReason}</Typography>}
        {cell.note && <Typography variant="caption" display="block">{cell.note}</Typography>}
      </Box>;
      })];
    }}/>;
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
