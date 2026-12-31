import { Fragment, useEffect, useId, useRef, useState, type KeyboardEvent } from 'react';
import { useBlocker, useNavigate, useSearchParams } from 'react-router-dom';
import { useIsMutating } from '@tanstack/react-query';
import { Alert, Autocomplete, Box, Button, Checkbox, Chip, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel, Stack, TableBody, TableCell, TableHead, TableRow, TextField, Typography } from '@mui/material';
import { permits, query, useProcurement, type Choice, type Outcome, type Page, type Project } from './api';
import { EvidenceField, Participant, QuotationWorkbook } from './forms';
import { Documents, SignatureEvidence } from './Documents';
import { DecimalField, CommandForm, DetailDrawer, ExportButton, FormGrid, Pagination, Pending, Pick, Register, Section, Status, choice, date, money, number, procLink, readDecimalInput, showDecimalInput } from './shared';
import type { ProposalDetail, ProposalLine } from './Proposals';
import { ProposalContactFacts } from './Proposals';
import { QuoteGrid, quoteEntryField } from './QuoteGrid';
import QuoteSnapshot, { useQuoteReferences, type SnapshotLine, type SnapshotQuote } from './QuoteSnapshot';
import type { QuotationMode } from './quotationWorkspace';
import type { ComparisonSource } from './quotePdf';
import { opensOrders } from './orderModel';
import { ProposalOrders } from './SupplierOrders';
import { useToast } from '../ui';

interface Evaluation { id: string; businessNumber: string | null; title: string | null; revisionId: string; proposalRevisionId: string; revision: number; version: number; recordedAt: string | null; legacyState: string | null; mayReadDraft: boolean; mayReadComparison: boolean; isLatest: boolean }
interface Fee { id?: string; quoteId?: string; description: string; unit: string | null; quantity: number; unitPrice: number | null; taxRate: number; sourceRow: number | null }
type FeeInput = Omit<Fee, 'quantity' | 'unitPrice' | 'taxRate'> & { quantity: string; unitPrice: string; taxRate: string };
interface Comparison { revision?: { title: string | null; note: string | null; proposalRevisionId: string; recordedAt?: string | null }; quotes: SnapshotQuote[]; lines: SnapshotLine[]; fees: Fee[]; state: string;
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

function QuotePriceField({ label, value, change, placeholder = 'Đơn giá', column, row }: {
  label: string; value: string; change: (value: string) => void; placeholder?: string; column?: number; row?: number;
}) {
  const [formula, setFormula] = useState('');
  const invalidFormula = Boolean(formula && !Number.isFinite(quoteFormula(formula)));
  const display = formula || showDecimalInput(value);
  return <TextField size="small" fullWidth value={display} placeholder={placeholder} title={display || undefined}
    slotProps={{ htmlInput: { 'aria-label': label, maxLength: 96, 'data-quote-row': row, 'data-quote-column': column,
      'data-quote-invalid-formula': invalidFormula || undefined } }}
    error={invalidFormula}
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

function navigatePriceGrid(event: KeyboardEvent<HTMLElement>) {
  const input = event.target;
  if (!(input instanceof HTMLInputElement) || input.dataset.quoteRow == null || event.altKey || event.ctrlKey || event.metaKey) return;
  const row = Number(input.dataset.quoteRow);
  const column = Number(input.dataset.quoteColumn);
  const beginning = input.selectionStart === 0 && input.selectionEnd === 0;
  const end = input.selectionStart === input.value.length && input.selectionEnd === input.value.length;
  const down = event.key === 'ArrowDown' || event.key === 'Enter' && !event.shiftKey;
  const up = event.key === 'ArrowUp' || event.key === 'Enter' && event.shiftKey;
  const horizontal = event.key === 'ArrowLeft' && beginning ? -1 : event.key === 'ArrowRight' && end ? 1 : 0;
  if (!down && !up && !horizontal) return;
  event.preventDefault();
  const next = event.currentTarget.querySelector<HTMLInputElement>(
    `input[data-quote-row="${row + Number(down) - Number(up)}"][data-quote-column="${column + horizontal}"]`);
  next?.focus();
  next?.select();
}

const hasQuoteInput = (option: FormOption) => Boolean(option.supplierId || option.shipping || option.vat !== '8' ||
  option.delivery.trim() || option.payment.trim() || option.warranty.trim() || Object.values(option.prices).some(Boolean) ||
  Object.values(option.rates).some(rate => rate !== '8') || option.fees.length);

function QuoteEditor({ id, detail, existing, comparison, draftLines, done, close, canSubmit, signDisabled, submitControls }: {
  id: string; detail: ProposalDetail; existing?: Evaluation; comparison?: Comparison; draftLines?: string[];
  done: (outcome: Outcome) => void; close: () => void; canSubmit: boolean; signDisabled: boolean; submitControls: (formId: string) => React.ReactNode;
}) {
  const suppliers = useProcurement<Page<Choice>>('/proposals/' + id + '/evaluations/suppliers');
  const references = useQuoteReferences(id, detail.revision.id, detail.mayReadPrice === true);
  const lowestHistory = new Map(references.data?.map(row => [row.id, row.lowest]));
  const saving = useIsMutating({ mutationKey: ['procurement', 'command'] }) > 0;
  const draftForm = useId();
  const titleField = useId();
  const noteField = useId();
  const submitForm = useId();
  const discardTitle = useId();
  const allowExit = useRef(false);
  const [showSigners, setShowSigners] = useState(false);
  const [linePickerOpen, setLinePickerOpen] = useState(false);
  const [feesOpen, setFeesOpen] = useState(false);
  const [options, setOptions] = useState<FormOption[]>(() => comparison?.quotes.length ? comparison.quotes.map(quote => {
    const [delivery = '', payment = '', warranty = ''] = quote.termsSnapshot?.split(' | ') ?? [];
    const prices = Object.fromEntries(comparison.lines.filter(line => line.quoteId === quote.id)
      .map(line => [line.proposalLineId, line.unitPrice == null ? '' : String(line.unitPrice)]));
    const rates = Object.fromEntries(comparison.lines.filter(line => line.quoteId === quote.id)
      .map(line => [line.proposalLineId, String(line.taxRate ?? 8)]));
    return { supplierId: quote.supplierId ?? '', shipping: String(quote.shipping ?? ''), vat: String(quote.shippingTaxRate ?? 8), delivery, payment, warranty, prices, rates,
      fees: comparison.fees.filter(row => row.quoteId === quote.id).map(fee => ({
        ...fee, quantity: String(fee.quantity), unitPrice: String(fee.unitPrice ?? ''), taxRate: String(fee.taxRate),
      })) };
  }) : Array.from({ length: 3 }, blankOption));
  const [selected, choose] = useState(comparison?.quotes.find(quote => quote.selected)?.supplierId ?? '');
  const [title, setTitle] = useState(comparison?.revision?.title ?? '');
  const [note, setNote] = useState(comparison?.revision?.note ?? '');
  const [lineNotes, setLineNotes] = useState<Record<string, string>>(() => Object.fromEntries((comparison?.lines ?? []).map(line => [line.proposalLineId, line.note ?? ''])));
  const eligibleIds = new Set(detail.control?.filter(line => line.mayQuote).map(line => line.id));
  const existingIds = new Set(comparison?.lines.map(line => line.proposalLineId));
  const [lineIds, setLines] = useState(comparison ? [...existingIds] : (draftLines ?? [...eligibleIds]));
  const [quantities, setQuantities] = useState<Record<string, string>>(() => Object.fromEntries((comparison?.lines ?? []).map(line => [line.proposalLineId, String(line.quantity ?? '')])));
  const [reasons, setReasons] = useState<Record<string, string>>(() => Object.fromEntries((comparison?.lines ?? []).map(line => [line.proposalLineId, line.quantityChangeReason ?? ''])));
  const chosenLines = detail.lines.filter(line => lineIds.includes(line.id));
  const forReference = chosenLines.some(line => line.deliveredOn || line.received);
  const activeOptions = options.filter(hasQuoteInput);
  const path = '/proposals/' + id + '/evaluations';
  function change(index: number, patch: Partial<FormOption>) {
    setOptions(options.map((option, i) => index === i ? { ...option, ...patch } : option));
  }
  function request() {
    const quote = {
      title, note, proposalRevisionId: detail.revision.id, selectedSupplierId: forReference ? null : selected || null,
      options: activeOptions.map(row => ({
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
  const lockedLines = Boolean(comparison?.legacyApproval);
  const control = new Map(detail.control?.map(row => [row.id, row]));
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
  const draftState = JSON.stringify([title, note, selected, lineIds, quantities, reasons, lineNotes, activeOptions]);
  const [initialDraft] = useState(draftState);
  const dirty = draftState !== initialDraft;
  const hasUnsavedChanges = () => dirty || Boolean(document.getElementById(draftForm)?.querySelector('[data-quote-invalid-formula]'));
  const blocker = useBlocker(({ currentLocation, nextLocation }) => !allowExit.current && nextLocation.pathname !== '/login' && hasUnsavedChanges() &&
    (currentLocation.pathname !== nextLocation.pathname || currentLocation.search !== nextLocation.search));
  useEffect(() => {
    function warn(event: BeforeUnloadEvent) {
      if (allowExit.current || !dirty && !document.getElementById(draftForm)?.querySelector('[data-quote-invalid-formula]')) return;
      event.preventDefault();
      event.returnValue = '';
    }
    window.addEventListener('beforeunload', warn);
    return () => window.removeEventListener('beforeunload', warn);
  }, [dirty, draftForm]);
  const selectedName = supplierChoices.find(row => row.id === selected)?.name;
  const optionName = (option: FormOption, i: number) => supplierChoices.find(row => row.id === option.supplierId)?.name ?? 'Phương án ' + (i + 1);
  const chosen = (option: FormOption) => Boolean(!forReference && option.supplierId && (selected === option.supplierId || activeOptions.length === 1));
  const missingQuantity = chosenLines.some(line => quantity(line) <= 0 || quantity(line) !== line.requestedQuantity && !reasons[line.id]?.trim());
  const missingSupplier = !activeOptions.length || activeOptions.some(row => !row.supplierId)
    || new Set(activeOptions.map(row => row.supplierId)).size !== activeOptions.length;
  const invalidFee = options.some(row => row.fees.some(fee => !fee.description.trim() || !(Number(fee.quantity) > 0)
    || !(Number(fee.unitPrice) >= 0) || !(Number(fee.taxRate) >= 0 && Number(fee.taxRate) <= 100)));
  const cannotSave = !chosenLines.length || missingQuantity || missingSupplier || invalidFee;
  const selectedIndex = options.findIndex(chosen);
  const winner = options[selectedIndex];
  const repeats = chosenLines.filter(line => control.get(line.id)?.comparisons?.some(entry => entry.id !== existing?.id));
  const exceedsRemaining = chosenLines.some(line => {
    const remaining = control.get(line.id)?.remainingToApprove;
    return remaining != null && quantity(line) > remaining;
  });
  const ready = canSubmit && !dirty && winner && totals[selectedIndex]?.complete &&
    !exceedsRemaining && [winner.delivery, winner.payment, winner.warranty].every(value => value.trim());

  return <Stack data-quote-dirty={dirty || undefined} sx={{ flex: 1, minHeight: 0, minWidth: 0, border: 1, borderColor: 'divider',
    borderRadius: 1.5, bgcolor: 'background.paper', '@media print': { display: 'block', border: 0 } }}>
    <Stack component="header" className="no-print" gap={.25} sx={{ px: { xs: 1.25, md: 2 }, py: 1.25, flexShrink: 0, borderBottom: 1, borderColor: 'divider' }}>
      <Typography component="h1" variant="h5" fontWeight={800}>{existing ? 'Bảng so sánh nhà cung cấp' : 'Lập bảng so sánh nhà cung cấp'}</Typography>
      <Typography variant="body2" color="text.secondary">{detail.revision.businessNumber ?? 'Đề xuất vật tư'} · {chosenLines.length} dòng · {options.length} phương án NCC</Typography>
    </Stack>
    <Box sx={{ px: { xs: 1.25, md: 2 }, py: 1, flex: '1 1 0', minHeight: 0, overflow: 'hidden', display: 'flex', flexDirection: 'column',
      '@media print': { display: 'block', overflow: 'visible' } }}>
      <CommandForm label="Lưu nháp" formId={draftForm} request={request} disabled={cannotSave} fillHeight onDone={result => {
        allowExit.current = true;
        blocker.reset?.();
        done(result);
      }}>
    <Pending error={suppliers.error} retry={() => void suppliers.refetch()}/>
    <Stack className="no-print" gap={1} sx={{ flex: '1 1 0', minHeight: 0, minWidth: 0 }}>
      {suppliers.data?.count === 0 && <Alert severity="warning">Dự án chưa có nhà cung cấp trong danh mục.</Alert>}
      <Stack direction="row" alignItems="flex-end" flexWrap="wrap" gap={.75} sx={{ flexShrink: 0 }}>
        <Stack gap={.25} sx={{ minWidth: 168, maxWidth: 360, flex: '1 1 225px' }}>
          <Typography component="label" htmlFor={titleField} variant="caption" fontWeight={650} color="text.secondary">Tên bảng so sánh</Typography>
          <TextField id={titleField} value={title} onChange={event => setTitle(event.target.value)}
            slotProps={{ htmlInput: { maxLength: 160 } }} sx={quoteEntryField}/>
        </Stack>
        <Button size="small" variant="outlined" onClick={() => setLinePickerOpen(true)}>
          Vật tư · {chosenLines.length} dòng
        </Button>
        <Button size="small" variant="outlined" disabled={options.length >= 5} onClick={() => setOptions([...options, blankOption()])}>Thêm nhà cung cấp</Button>
        <Button size="small" variant="outlined" onClick={() => setFeesOpen(true)}>
          Chi phí đi kèm{options.some(row => row.fees.length) ? ' · ' + options.reduce((sum, row) => sum + row.fees.length, 0) : ''}
        </Button>
      </Stack>
      {repeats.length > 0 && <Typography variant="caption" color="warning.dark" role="status">
        {repeats.length} dòng đã có bảng giá. Bảng mới có thể lưu để đối chiếu; phần mua thêm chỉ được duyệt trong số lượng còn lại.
      </Typography>}
      <Dialog open={linePickerOpen} onClose={() => setLinePickerOpen(false)} fullWidth maxWidth="sm">
        <DialogTitle>Vật tư trong bảng</DialogTitle>
        <DialogContent dividers>
          {!lockedLines && <Stack direction="row" gap={1} sx={{ mb: 1 }}>
            <Button size="small" onClick={() => setLines(availableLines.map(line => line.id))}>Chọn tất cả</Button>
            <Button size="small" onClick={() => setLines([])}>Bỏ chọn</Button>
          </Stack>}
          <Box>
            {availableLines.map(line => <Box key={line.id} component="label" sx={{ display: 'flex', alignItems: 'center', borderTop: 1, borderColor: 'divider' }}>
              <Checkbox size="small" checked={lineIds.includes(line.id)} disabled={lockedLines}
                onChange={event => setLines(event.target.checked ? [...lineIds, line.id] : lineIds.filter(item => item !== line.id))}/>
              <Box sx={{ flex: 1, minWidth: 0, py: .6 }}><Typography variant="body2">{line.description}</Typography>
                <Typography variant="caption" color="text.secondary">{line.code} · {number(line.requestedQuantity)} {line.unitSnapshot}</Typography></Box>
            </Box>)}
          </Box>
        </DialogContent>
        <DialogActions><Button onClick={() => setLinePickerOpen(false)}>Xong</Button></DialogActions>
      </Dialog>
        <QuoteGrid label="Nhập đơn giá và VAT" supplierCount={options.length} onKeyDown={navigatePriceGrid}>
          <TableHead><TableRow data-quote-line="">
            <TableCell scope="col" rowSpan={2} data-quote-sticky="">Mã và tên vật tư</TableCell>
            <TableCell scope="col" rowSpan={2} align="center">ĐVT</TableCell>
            <TableCell scope="col" rowSpan={2} align="right">SL đề xuất</TableCell><TableCell scope="col" rowSpan={2} align="right">SL mua</TableCell>
            <TableCell scope="col" rowSpan={2} align="right">Giá định mức</TableCell><TableCell scope="col" rowSpan={2} align="right">Giá LS thấp nhất</TableCell>
            {options.map((option, i) => {
              const supplierField = draftForm + '-supplier-' + i;
              const supplier = supplierChoices.find(row => row.id === option.supplierId) ?? null;
              return <TableCell scope="colgroup" colSpan={3} key={i} data-quote-start="" data-quote-supplier="" data-quote-picked={chosen(option) || undefined}>
              <Stack gap={.5}>
                <Typography component="label" htmlFor={supplierField} fontSize={12} fontWeight={700} color="text.primary">
                  Nhà cung cấp {i + 1}
                </Typography>
                <Autocomplete id={supplierField} size="small" loading={suppliers.isLoading} loadingText="Đang tải nhà cung cấp…"
                  options={supplierChoices.filter(row => row.id === option.supplierId || !options.some(item => item.supplierId === row.id))}
                  value={supplier} getOptionLabel={row => row.name}
                  isOptionEqualToValue={(row, value) => row.id === value.id}
                  onChange={(_, row) => {
                    const supplierId = row?.id ?? '';
                    if (option.supplierId === selected) choose('');
                    change(i, { supplierId });
                  }} renderInput={params => <TextField {...params} placeholder="Tìm hoặc chọn nhà cung cấp" title={supplier?.name}
                    sx={{ '& .MuiAutocomplete-inputRoot': { py: 0 }, '& .MuiAutocomplete-inputRoot .MuiAutocomplete-input': { py: .875 } }}/>}/>
                <Stack direction="row" alignItems="center" gap={.5} sx={{ '& button': { minHeight: 28, py: 0, fontSize: 12 } }}>
                  {!forReference && <Button size="small" disabled={!option.supplierId} aria-pressed={chosen(option)}
                    onClick={() => choose(option.supplierId)}>{chosen(option) ? 'Đã chọn NCC' : 'Chọn NCC này'}</Button>}
                  {options.length > 1 && <Button size="small" aria-label={'Bỏ nhà cung cấp ' + (i + 1)} onClick={() => {
                    if (hasQuoteInput(option) && !window.confirm('Bỏ dữ liệu của nhà cung cấp này?')) return;
                    if (option.supplierId === selected) choose('');
                    setOptions(options.filter((_, index) => i !== index));
                  }}>Bỏ NCC</Button>}
                </Stack>
              </Stack>
            </TableCell>;
            })}
            <TableCell scope="col" rowSpan={2}>Ghi chú vật tư</TableCell>
          </TableRow>
            <TableRow>{options.map((option, i) => <Fragment key={i}>
              {['Đơn giá', 'VAT (%)', 'Thành tiền'].map((label, index) => <TableCell key={label} scope="col" align="right"
                data-quote-start={index === 0 || undefined} data-quote-picked={chosen(option) || undefined}>{label}</TableCell>)}
            </Fragment>)}</TableRow>
          </TableHead>
          <TableBody>
            {chosenLines.map((line, row) => {
              const offered = options.map(option => Number(option.prices[line.id])).filter(value => value > 0);
              const lowest = offered.length > 1 ? Math.min(...offered) : null;
              const label = line.description;
              const norm = control.get(line.id)?.normPrice;
              const remaining = control.get(line.id)?.remainingToApprove;
              const beyondQuantity = line.normQuantity != null && (line.priorQuantity ?? 0) + quantity(line) > line.normQuantity;
              return <TableRow key={line.id} data-quote-line="">
                <TableCell component="th" scope="row" data-quote-sticky="">
                  <Typography variant="inherit" component="div" fontWeight={650}>{label}</Typography>
                  <Typography variant="caption" color="text.secondary">{line.code}</Typography>
                </TableCell>
                <TableCell align="center" data-quote-value="">{line.unitSnapshot}</TableCell><TableCell data-quote-number="" data-quote-value="">{number(line.requestedQuantity)}</TableCell>
                <TableCell data-quote-number="">
                  <DecimalField fullWidth size="small" inputLabel={'Lượng báo giá · ' + label} value={quantities[line.id] ?? line.requestedQuantity}
                    change={value => setQuantities({ ...quantities, [line.id]: value })} min={0} gridCell={{ row, column: 0 }}/>
                  {beyondQuantity && <Typography variant="caption" color="error.main">Vượt SL định mức</Typography>}
                  {remaining != null && <Typography display="block" variant="caption" color={quantity(line) > remaining ? 'warning.dark' : 'text.secondary'}>
                    Còn {number(remaining)}
                  </Typography>}
                  {quantity(line) !== line.requestedQuantity && <TextField fullWidth size="small" margin="dense" required
                    placeholder="Lý do" value={reasons[line.id] ?? ''} onChange={event => setReasons({ ...reasons, [line.id]: event.target.value })}
                    slotProps={{ htmlInput: { 'aria-label': 'Lý do đổi lượng · ' + label, maxLength: 1200 } }}/>}
                </TableCell>
                <TableCell data-quote-number="" data-quote-value="">{money(norm)}</TableCell><TableCell data-quote-number="" data-quote-value="">{money(lowestHistory.get(line.id))}</TableCell>
                {options.map((option, i) => {
                  const field = label + (options.length > 1 ? ' · phương án ' + (i + 1) : '');
                  const price = Number(option.prices[line.id]);
                  const rate = option.rates[line.id] ?? '8';
                  const aboveNorm = norm != null && price > norm;
                  const picked = chosen(option) || undefined;
                  return <Fragment key={i}>
                    <TableCell data-quote-start="" data-quote-number="" data-quote-picked={picked}
                      sx={price === lowest ? { '& input': { color: 'success.dark', fontWeight: 750 } } : undefined}>
                      <QuotePriceField label={'Đơn giá · ' + field} value={option.prices[line.id] ?? ''} row={row} column={i * 2 + 1}
                        change={value => change(i, { prices: { ...option.prices, [line.id]: value } })}/>
                    </TableCell>
                    <TableCell data-quote-number="" data-quote-picked={picked}>
                      <DecimalField fullWidth size="small" inputLabel={'VAT % · ' + field} value={rate} min={0} max={100} gridCell={{ row, column: i * 2 + 2 }}
                        change={value => change(i, { rates: { ...option.rates, [line.id]: value } })}/>
                    </TableCell>
                    <TableCell data-quote-number="" data-quote-value="" data-quote-picked={picked}>
                      <Typography variant="inherit" component="div" color={price === lowest ? 'success.dark' : 'text.primary'} fontWeight={price === lowest ? 750 : 400}>
                        {price > 0 ? number(quantity(line) * price) : '—'}
                      </Typography>
                      {(aboveNorm || price === lowest) && <Typography variant="caption" color={aboveNorm ? 'error.main' : 'success.dark'}>
                        {aboveNorm ? 'Vượt giá ĐM' : 'Thấp nhất'}
                      </Typography>}
                    </TableCell>
                  </Fragment>;
                })}
                <TableCell><TextField fullWidth size="small" placeholder="Ghi chú" value={lineNotes[line.id] ?? ''}
                  onChange={event => setLineNotes({ ...lineNotes, [line.id]: event.target.value })}
                  slotProps={{ htmlInput: { 'aria-label': 'Ghi chú · ' + label, maxLength: 400,
                    'data-quote-row': row, 'data-quote-column': options.length * 2 + 1 } }}/></TableCell>
              </TableRow>;
            })}
            <TableRow>
              <TableCell component="th" scope="row" data-quote-sticky="">Vận chuyển <Typography variant="caption" display="block" color="text.secondary">Chi phí cả đơn</Typography></TableCell>
              <TableCell colSpan={5}/>
              {options.map((option, i) => <Fragment key={i}>
                <TableCell data-quote-start="" data-quote-number="" data-quote-picked={chosen(option) || undefined}>
                  <QuotePriceField label={'Vận chuyển · ' + optionName(option, i)} placeholder="0" value={option.shipping}
                    change={shipping => change(i, { shipping })}/>
                </TableCell>
                <TableCell data-quote-number="" data-quote-picked={chosen(option) || undefined}>
                  <DecimalField fullWidth size="small" inputLabel={'VAT % vận chuyển · ' + optionName(option, i)} value={option.vat} min={0} max={100}
                    change={vat => change(i, { vat })}/>
                </TableCell>
                <TableCell data-quote-picked={chosen(option) || undefined}/>
              </Fragment>)}<TableCell/>
            </TableRow>
            {(['subtotal', 'tax', 'total'] as const).map((key, index) => <TableRow key={key} data-quote-summary="" data-quote-total={key === 'total' || undefined}>
              <TableCell component="th" scope="row" data-quote-sticky="" sx={{ fontWeight: 700 }}>{['Cộng trước thuế', 'Thuế GTGT', 'Tổng sau thuế'][index]}</TableCell>
              <TableCell colSpan={5}/>
              {totals.map((result, i) => <TableCell key={i} colSpan={3} data-quote-start="" data-quote-number=""
                data-quote-picked={chosen(options[i]) || undefined}>{hasQuoteInput(options[i]) ? money(result[key]) : '—'}
                {key === 'total' && hasQuoteInput(options[i]) && <Typography display="block" variant="caption" color={result.total === best && result.complete ? 'success.dark' : 'text.secondary'}>
                  {result.complete ? result.total === best ? 'Tổng thấp nhất' : '' : 'Báo giá chưa đủ'}
                </Typography>}</TableCell>)}<TableCell/>
            </TableRow>)}
            {(['delivery', 'payment', 'warranty'] as const).map((key, index) => {
              const term = ['Thời gian giao hàng', 'Điều kiện thanh toán', 'Thời gian bảo hành'][index];
              return <TableRow key={key}>
                <TableCell component="th" scope="row" data-quote-sticky="">{term}</TableCell><TableCell colSpan={5}/>
                {options.map((option, i) => <TableCell key={i} colSpan={3} data-quote-start="" data-quote-picked={chosen(option) || undefined}><TextField size="small" fullWidth value={option[key]}
                  placeholder={['Ví dụ 5 ngày', 'Ví dụ 30 ngày sau giao', 'Ví dụ 12 tháng'][index]}
                  onChange={event => change(i, { [key]: event.target.value })}
                  slotProps={{ htmlInput: { 'aria-label': term + ' · ' + optionName(option, i), maxLength: 400 } }}/></TableCell>)}<TableCell/>
              </TableRow>;
            })}
          </TableBody>
        </QuoteGrid>
      <Dialog open={feesOpen} onClose={() => setFeesOpen(false)} fullWidth maxWidth="md">
        <DialogTitle>Chi phí đi kèm</DialogTitle>
        <DialogContent dividers><Stack gap={2}>
          {options.map((option, i) => <Box key={i}>
            <Typography variant="subtitle2" sx={{ mb: .5 }}>{optionName(option, i)}</Typography>
            <QuoteFees fees={option.fees} update={fees => change(i, { fees })}/>
          </Box>)}
        </Stack></DialogContent>
        <DialogActions><Button onClick={() => setFeesOpen(false)}>Xong</Button></DialogActions>
      </Dialog>
      <Stack gap={.25} sx={{ flexShrink: 0 }}>
        <Stack direction="row" alignItems="baseline" justifyContent="space-between" flexWrap="wrap" columnGap={1}>
          <Typography component="label" htmlFor={noteField} variant="caption" fontWeight={650} color="text.secondary">Lý do chọn NCC / Ghi chú trình ký</Typography>
          <Typography variant="caption" color="text.secondary">VND trước thuế · Tab sang ô kế · Enter xuống dòng · Ví dụ =200.000/2</Typography>
        </Stack>
        <TextField id={noteField} size="small" multiline maxRows={2} value={note} placeholder="Lý do chọn NCC, điều kiện riêng hoặc lưu ý cho người duyệt"
          onChange={event => setNote(event.target.value)} slotProps={{ htmlInput: { maxLength: 1200 } }} sx={quoteEntryField}/>
        {forReference && <Typography variant="caption" color="text.secondary">Các dòng đã giao hoặc đã nhận chỉ lưu bảng giá để đối chiếu.</Typography>}
        {!forReference && (selectedName || !cannotSave) && <Typography variant="caption" color="text.secondary">
          {selectedName ? 'NCC đề nghị: ' + selectedName : activeOptions.length === 1 ? 'ERP chọn NCC duy nhất khi lưu.' : 'Có thể lưu nháp và chọn NCC đề nghị sau.'}
        </Typography>}
        {cannotSave && <Typography variant="caption" color="text.secondary">
          {!chosenLines.length ? 'Chọn ít nhất một dòng vật tư.' : missingSupplier ? 'Chọn nhà cung cấp cho từng phương án.'
            : missingQuantity ? 'Kiểm tra số lượng mua và bổ sung lý do nếu khác đề xuất.' : 'Kiểm tra nội dung, số lượng, đơn giá và VAT của chi phí đi kèm.'}
        </Typography>}
      </Stack>
    </Stack>
    <Box sx={{ display: 'none', '@media print': { display: 'block' } }}>
      <Typography variant="h6" fontWeight={800}>{title || 'Bảng so sánh nhà cung cấp'} · Bản nháp</Typography>
      <Register title="Bản nháp báo giá" rows={chosenLines} rowKey={line => line.id}
        headings={['Vật tư', 'ĐVT', 'SL mua', ...activeOptions.map(optionName), 'Ghi chú']}
        render={line => [line.description, line.unitSnapshot, number(quantity(line)), ...activeOptions.map(option =>
          option.prices[line.id] ? money(Number(option.prices[line.id])) + ' · VAT ' + (option.rates[line.id] ?? 8) + '%' : '—'),
          [lineNotes[line.id], reasons[line.id]].filter(Boolean).join(' · ')]}/>
      <Register title="Tổng hợp nháp" rows={activeOptions} rowKey={option => String(options.indexOf(option))}
        headings={['Nhà cung cấp', 'Vận chuyển', 'Trước thuế', 'VAT', 'Sau thuế', 'Giao hàng', 'Thanh toán', 'Bảo hành']}
        render={option => {
          const i = options.indexOf(option);
          return [optionName(option, i) + (chosen(option) ? ' · Đề nghị' : ''), money(Number(option.shipping)),
            money(totals[i].subtotal), money(totals[i].tax), money(totals[i].total), option.delivery, option.payment, option.warranty];
        }}/>
      {note && <Typography variant="body2" sx={{ whiteSpace: 'pre-wrap' }}>{note}</Typography>}
    </Box>
      </CommandForm>
    </Box>
    {showSigners && ready && <Dialog open onClose={() => setShowSigners(false)} fullWidth maxWidth="sm">
      <DialogTitle>Trình ký bảng so sánh</DialogTitle>
      <DialogContent dividers>{submitControls(submitForm)}</DialogContent>
      <DialogActions>
        <Button disabled={saving} onClick={() => setShowSigners(false)}>Quay lại</Button>
        <Button variant="contained" type="submit" form={submitForm} disabled={saving || signDisabled}>Trình ký giá</Button>
      </DialogActions>
    </Dialog>}
    <Dialog open={blocker.state === 'blocked'} onClose={() => blocker.reset?.()} aria-labelledby={discardTitle}>
      <DialogTitle id={discardTitle}>Bảng so sánh chưa lưu</DialogTitle>
      <DialogContent>Rời màn hình sẽ bỏ các thay đổi chưa lưu.</DialogContent>
      <DialogActions>
        <Button onClick={() => blocker.reset?.()}>Tiếp tục nhập</Button>
        <Button color="error" disabled={saving} onClick={() => blocker.proceed?.()}>Rời màn hình</Button>
      </DialogActions>
    </Dialog>
    <Stack component="footer" aria-label="Thao tác bảng so sánh" className="no-print" direction="row" alignItems="center" flexWrap="wrap" gap={1}
      sx={{ px: { xs: 1.25, md: 2 }, py: 1, flexShrink: 0, bgcolor: 'background.paper', borderTop: 1, borderColor: 'divider' }}>
      <Typography variant="body2" color="text.secondary" sx={{ flex: '1 1 180px' }}>
        {dirty ? 'Có thay đổi chưa lưu' : existing ? 'Đã lưu bảng so sánh' : 'Bản nháp mới'}
        {canSubmit && !dirty && !ready && (exceedsRemaining ? ' · SL mua vượt phần còn lại. Có thể giữ bảng để đối chiếu.'
          : ' · Hoàn tất báo giá và điều khoản của NCC đề nghị để trình ký.')}
      </Typography>
      <Button disabled={saving} onClick={close}>Hủy</Button>
      <Button variant="outlined" disabled={!chosenLines.length} onClick={() => window.print()}>Xem / In PDF</Button>
      <Button variant={canSubmit ? 'outlined' : 'contained'} type="submit" form={draftForm} disabled={cannotSave || saving || Boolean(existing && !dirty)}>Lưu nháp</Button>
      {canSubmit && <Button variant="contained" disabled={!ready || saving} onClick={() => { if (!hasUnsavedChanges()) setShowSigners(true); }}>Trình ký</Button>}
    </Stack>
  </Stack>;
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

export function Quotations({ id, data, project, current, draftLines, workspaceMode }: {
  id: string; data: ProposalDetail; project: Project; current: boolean; draftLines?: string[]; workspaceMode?: QuotationMode;
}) {
  const path = '/proposals/' + id + '/evaluations';
  const canRead = data.mayReadEvaluation === true && data.mayReadPrice === true;
  const canWrite = current && data.mayEvaluate === true;
  const legacy = Boolean(data.revision.legacyState);
  const canStart = current && data.mayDraftEvaluation === true && Boolean(data.control?.some(row => row.mayQuote));
  const [offset, setOffset] = useState(0);
  const pageSize = 25;
  const [params] = useSearchParams();
  const requestedEvaluation = params.get('evaluation');
  const register = useProcurement<Page<Evaluation>>(path + query({ offset, limit: pageSize, evaluationId: workspaceMode === 'edit' ? requestedEvaluation : undefined }));
  const navigate = useNavigate();
  const [selected, setSelected] = useState('');
  const [revisionChoice, setHistorical] = useState<string>();
  const [editor, show] = useState('');
  const [signers, setSigners] = useState(['']);
  const [withdrawReason, setWithdrawReason] = useState('');
  const requested = params.get('evaluationRevision');
  const requestedOnPage = register.data?.items.find(row => row.revisionId === requested || row.id === requestedEvaluation);
  const linked = useProcurement<Page<Evaluation>>(workspaceMode !== 'edit' && requestedEvaluation && register.isSuccess && !requestedOnPage
    ? path + query({ evaluationId: requestedEvaluation }) : null);
  const linkedItem = linked.data?.items[0];
  const registerItems = [...(register.data?.items ?? []), ...(linkedItem ? [linkedItem] : [])];
  const evaluation = selected ? registerItems.find(row => row.id === selected) : requestedOnPage ?? linkedItem
    ?? (!requestedEvaluation && workspaceMode !== 'edit' ? registerItems[0] : undefined);
  const mayRead = evaluation?.mayReadComparison === true;
  const revisions = useProcurement<{ id: string; revision: number; recordedAt: string }[]>(evaluation && mayRead ? path + '/' + evaluation.id + '/revisions' : null);
  const historical = revisionChoice || (revisionChoice === undefined && requested && requested !== evaluation?.revisionId
    && revisions.data?.some(row => row.id === requested) ? requested : '');
  const viewed = historical || evaluation?.revisionId;
  const compare = useProcurement<Comparison>(viewed && mayRead ? '/evaluation-revisions/' + viewed + '/comparison' : null);
  const shown = revisions.data?.find(row => row.id === viewed) ?? evaluation;
  const selectedQuote = compare.data?.quotes.find(row => row.selected);
  const purchased = compare.data?.lines.filter(line => line.quoteId === selectedQuote?.id) ?? [];
  const canRate = canRead && evaluation?.isLatest && current && !legacy && !historical && data.mayReceive && compare.data?.state === 'approved'
    && purchased.length > 0 && purchased.every(line => data.lines.some(item => item.id === line.proposalLineId && item.received));
  const matchesRevision = !evaluation?.proposalRevisionId || evaluation.proposalRevisionId === data.revision.id;
  const canContinue = canRead && canWrite && evaluation?.isLatest && matchesRevision && !historical && compare.data?.mayContinue === true;
  const canEdit = evaluation?.isLatest && current && matchesRevision && (canRead && canWrite || compare.data?.mayEditOwnDraft) && !historical && !compare.data?.legacyApproval
    && ['draft', 'rejected', 'closed'].includes(compare.data?.state ?? '');
  const remaining = new Map(data.control?.map(row => [row.id, row.remainingToApprove]));
  const exceedsRemaining = purchased.some(row => {
    const available = remaining.get(row.proposalLineId);
    return available != null && row.quantity != null && row.quantity > available;
  });
  const canSubmit = canWrite && Boolean(canEdit && selectedQuote && !compare.data?.completedLines);
  const signDisabled = signers.some(signer => !signer) || new Set(signers).size !== signers.length;
  function openWorkspace(mode?: QuotationMode, target?: string, replace = false) {
    const next = new URLSearchParams(params);
    next.set('project', project.id);
    next.set('revision', data.revision.id);
    next.set('tab', 'quote');
    next.delete('evaluationRevision');
    if (mode) next.set('quoteEditor', mode); else next.delete('quoteEditor');
    if (target) next.set('evaluation', target); else next.delete('evaluation');
    void navigate({ pathname: '/procurement/proposals/' + id, search: next.toString() }, { replace });
  }
  const sign = (formId?: string) => evaluation && <CommandForm label="Trình ký giá" formId={formId}
    disabled={signDisabled}
    onDone={workspaceMode ? () => openWorkspace(undefined, evaluation.id, true) : undefined}
    request={() => ({ path: path + '/' + evaluation.id + '/submit', body: { revisionId: evaluation.revisionId, expectedVersion: evaluation.version, signers } })}>
    {signers.map((signer, index) => <Stack key={index} direction="row" gap={1} alignItems="center">
      <Participant project={project.id} kind="quotation" proposalId={id}
        label={index === 0 ? 'Người duyệt báo giá' : 'Người duyệt bước ' + (index + 1)} value={signer}
        set={value => setSigners(previous => previous.map((item, i) => i === index ? value : item))}/>
      {index > 0 && <Button onClick={() => setSigners(previous => previous.filter((_, i) => i !== index))}>Bỏ bước</Button>}
    </Stack>)}
    {signers.length < 3 && <Button sx={{ alignSelf: 'flex-start' }} onClick={() => setSigners(previous => [...previous, ''])}>Thêm bước duyệt</Button>}
  </CommandForm>;
  if (workspaceMode) {
    const editing = workspaceMode === 'edit';
    if (editing ? Boolean(evaluation && (canEdit || canContinue)) : canStart) {
      return <QuoteEditor key={editing ? evaluation?.revisionId : 'new'} id={id} detail={data} draftLines={draftLines}
        existing={editing ? evaluation : undefined} comparison={editing ? compare.data : undefined}
        close={() => openWorkspace(undefined, editing ? evaluation?.id : undefined, true)}
        done={result => { setSigners(['']); openWorkspace('edit', result.id, true); }}
        canSubmit={editing && canSubmit} signDisabled={signDisabled} submitControls={sign}/>;
    }
    return <Stack gap={2} sx={{ p: 2, alignItems: 'flex-start' }}>
      <Button onClick={() => openWorkspace(undefined, evaluation?.id, true)}>Quay lại bảng so sánh</Button>
      {register.isLoading || compare.isLoading || register.error || compare.error
        ? <Pending loading={register.isLoading || compare.isLoading} error={register.error ?? compare.error}/>
        : <Alert severity="info">Bảng giá hiện chưa thể chỉnh sửa trong trạng thái hoặc quyền hiện tại.</Alert>}
    </Stack>;
  }
  return <Stack gap={2}>
    <Section title="Bảng so sánh nhà cung cấp">
      <Stack direction={{ xs: 'column', sm: 'row' }} alignItems={{ sm: 'center' }} justifyContent="space-between" gap={1} flexWrap="wrap">
        <Typography variant="body2" color="text.secondary">{register.data ? register.data.count + ' bảng đã lưu' : 'Lịch sử bảng giá'}</Typography>
        {(canStart || canWrite && canRead && !legacy) && <Stack direction="row" flexWrap="wrap" gap={1} sx={{ '@media print': { display: 'none' } }}>
          {canWrite && canRead && !legacy && <Button variant="outlined" onClick={() => show('import')}>Nhập XLSX bảng giá</Button>}
          {canStart && <Button variant="contained" onClick={() => openWorkspace('new')}>Lập bảng giá</Button>}
        </Stack>}
      </Stack>
      <Pending loading={register.isLoading || linked.isLoading || compare.isLoading} error={register.error ?? linked.error ?? compare.error} retry={() => {
        if (register.error) void register.refetch();
        else if (linked.error) void linked.refetch();
        else if (viewed) void compare.refetch();
      }}/>
      {register.data?.count === 0 && <Alert severity="info" variant="outlined">Chưa có bảng so sánh trong phạm vi của đề xuất này.</Alert>}
      {Boolean(registerItems.length) && <Pick label="Bảng so sánh" value={evaluation?.id ?? ''}
        set={value => { setSelected(value); setHistorical(''); setSigners(['']); show(''); }}
        choices={registerItems.map((row, i) => choice(row.id, [row.title, row.businessNumber, !row.title && !row.businessNumber ? 'Bảng ' + (offset + i + 1) : null,
          'Phiên bản ' + row.revision, row.recordedAt ? date(row.recordedAt) : null].filter(Boolean).join(' · ')))}/>}
      <Pagination offset={offset} count={register.data?.count ?? 0} size={pageSize} change={value => { setOffset(value); setSelected(''); setHistorical(''); setSigners(['']); }}/>
      {evaluation && !mayRead && <Stack direction="row" gap={1} alignItems="center" flexWrap="wrap">
        {evaluation.legacyState && <Status value={evaluation.legacyState}/>}
        <Typography variant="body2" color="text.secondary">Phiên bản này chưa được chia sẻ trong phạm vi đề xuất bạn có quyền xem.</Typography>
      </Stack>}
      {evaluation && Boolean(revisions.data?.some(row => row.id !== evaluation.revisionId)) && <Pick label="Lịch sử phiên bản bảng giá"
        value={historical} set={value => { setHistorical(value); show(''); }} all="Phiên bản hiện hành"
        choices={(revisions.data ?? []).filter(row => row.id !== evaluation.revisionId).map(row => choice(row.id, 'Phiên bản ' + row.revision + ' · ' + date(row.recordedAt)))}/>}
      {compare.data && <>
        <Stack direction="row" gap={1} alignItems="center" flexWrap="wrap">
          <Status value={compare.data.state}/>
          {compare.data.legacyApproval && <Chip size="small" label="Nhập từ Legacy" variant="outlined"/>}
          {evaluation && (canEdit || canContinue) && <Button variant="outlined" onClick={() => openWorkspace('edit', evaluation.id)}>{canContinue ? 'Tạo phiên bản ERP' : 'Sửa bảng giá'}</Button>}
        </Stack>
        {compare.data.revision?.note && <Typography variant="body2" sx={{ whiteSpace: 'pre-wrap' }}>{compare.data.revision.note}</Typography>}
        <QuoteSnapshot quotes={compare.data.quotes} lines={compare.data.lines} proposal={data} proposalId={id}
          revisionId={compare.data.revision?.proposalRevisionId ?? data.revision.id}/>
        {compare.data.fees.length > 0 && <Register title="Chi phí đi kèm" rows={compare.data.fees} rowKey={row => row.id!}
          headings={['Nội dung', 'NCC', 'Lượng', 'Đơn giá', 'VAT %', 'Dòng nguồn']}
          render={row => [row.description, compare.data?.quotes.find(quote => quote.id === row.quoteId)?.supplierSnapshot,
            number(row.quantity), money(row.unitPrice), number(row.taxRate), row.sourceRow]}/>}
        <Stack direction="row" flexWrap="wrap" gap={1} alignItems="flex-start" sx={{ '@media print': { display: 'none' } }}>
          <ComparisonPrint project={project} data={data} comparison={compare.data} revision={shown?.revision ?? null} proposalId={id}/>
          {viewed && canRead && permits(project, 'report.export') && <ExportButton path={'/evaluation-revisions/' + viewed + '/comparison/export'}
            name="Bang so sanh gia.xlsx">Xuất Excel</ExportButton>}
        </Stack>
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
      {canSubmit && exceedsRemaining && <Alert severity="warning">Số lượng mua vượt phần còn lại. Sửa số lượng hoặc giữ bảng để đối chiếu.</Alert>}
      {canEdit && !canWrite && !compare.data?.completedLines && <Alert severity="info">Người có quyền trình ký bảng giá sẽ tiếp tục từ bản nháp.</Alert>}
      {canRead && canWrite && !historical && evaluation?.isLatest && compare.data?.withdrawal && <CommandForm label="Thu hồi lượt trình bảng giá" inline
        disabled={!withdrawReason.trim()} request={() => ({ path: path + '/' + evaluation.id + '/withdraw', body: {
          ...compare.data!.withdrawal, revisionId: evaluation.revisionId, reason: withdrawReason,
        } })}>
        <TextField size="small" label="Lý do thu hồi lượt trình" value={withdrawReason} onChange={event => setWithdrawReason(event.target.value)}/>
      </CommandForm>}
      {canSubmit && !exceedsRemaining && sign()}
    </Section>
    <DetailDrawer open={editor === 'import' && canWrite && canRead && !legacy}
      close={() => show('')} wide title="Nhập XLSX bảng giá">
      {editor === 'import' && canRead && <QuotationWorkbook path={'/proposals/' + id + '/revisions/' + data.revision.id + '/workbooks/quotation'}
        done={result => { setOffset(0); setSelected(result.id); setHistorical(''); show(''); }}/>}
    </DetailDrawer>
  </Stack>;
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
  const eligibleIds = new Set(data.control?.filter(item => item.mayTrack).map(item => item.id));
  const eligible = data.lines.filter(item => eligibleIds.has(item.id) && !item.received);
  const row = eligible.find(item => item.id === line);
  return <><Pick label="Dòng vật tư theo dõi" value={row?.id ?? ''} set={choose} choices={eligible.map(item => choice(item.id, item.description))}/>
    {row && <TrackingDates key={row.id + ':' + (row.trackingVersion ?? 0)} id={id} data={data} line={row}
      onOrder={opensOrders(project) && data.orderPapers?.ordered.includes(row.id) === true}/>}</>;
}

/** Papers of a line on a supplier order are ticked in the checklist of that order. Only the handover record stays here. */
function TrackingDates({ id, data, line, onOrder }: { id: string; data: ProposalDetail; line: ProposalLine; onOrder: boolean }) {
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
    {data.mayDeliver && !line.received && !line.receivedQuantity && <CommandForm label="Ghi nhận đã giao" disabled={!delivered} inline request={() => ({
      path: path + '/delivery', method: 'PUT', body: { ...refs, deliveredOn: delivered },
    })}>
      <TextField label="Ngày thực giao" size="small" type="date" value={delivered} onChange={e => deliver(e.target.value)} slotProps={{ inputLabel: { shrink: true } }}/>
    </CommandForm>}
    {onOrder && <Typography variant="body2" color="text.secondary">Báo giá có dấu, hóa đơn và chứng từ khác tích ở bảng kiểm của đơn hàng.</Typography>}
    {(data.mayUpdateDocuments && !onOrder || data.mayHandover) && <CommandForm
      label={onOrder ? 'Lưu biên bản bàn giao' : 'Lưu tình trạng chứng từ'} request={() => ({
        path: path + '/document-status', method: 'PUT', body: { ...refs, quoteStamped: stamped, invoiceReceived: invoice, handover },
      })}>
      {!onOrder && <><FormControlLabel label="Báo giá có dấu" control={<Checkbox checked={stamped} disabled={!data.mayUpdateDocuments} onChange={event => setStamped(event.target.checked)}/>}/>
      <FormControlLabel label="Hóa đơn" control={<Checkbox checked={invoice} disabled={!data.mayUpdateDocuments || !line.deliveredOn} onChange={event => setInvoice(event.target.checked)}/>}/></>}
      <FormControlLabel label="Biên bản bàn giao" control={<Checkbox checked={handover} disabled={!data.mayHandover || !line.deliveredOn || line.received}
        onChange={event => setHandover(event.target.checked)}/>}/>
    </CommandForm>}
  </Stack>;
}

export function Tracking({ id, data, project, current }: { id: string; data: ProposalDetail; project: Project; current: boolean }) {
  const [receiptLines, setLines] = useState<string[]>([]);
  const [amounts, setAmounts] = useState<Record<string, string>>({});
  const [evidence, setEvidence] = useState('');
  const [note, setNote] = useState('');
  const track = useProcurement<Page<TrackingEvent>>('/proposals/' + id + '/revisions/' + data.revision.id + '/tracking');
  const eligible = data.lines.filter(row => row.deliveredOn && !row.received);
  const remaining = (line: ProposalLine) => Number((line.requestedQuantity - (line.receivedQuantity ?? 0)).toFixed(8));
  const partial = eligible.filter(line => receiptLines.includes(line.id) && amounts[line.id] !== undefined && Number(amounts[line.id]) !== remaining(line));
  const invalidAmount = partial.some(line => !(Number(amounts[line.id]) > 0) || Number(amounts[line.id]) > remaining(line));
  const suppliers = new Map(data.control?.map(row => [row.id, row.supplier]));
  const orders = [...new Set(eligible.map(line => suppliers.get(line.id)).filter(name => name != null))];
  const receipt = current && !data.revision.legacyState && data.state === 'approved' && data.mayReceive === true;
  return <Stack gap={2}>
    <Section title="Đặt hàng và giao nhận">
      <ProposalContactFacts engineerName={data.revision.engineerName} engineerPhone={data.revision.engineerPhone}
        deliveryAddress={data.revision.deliveryAddress}/>
      <Register title="Tiến độ dòng vật tư" rows={data.lines} rowKey={row => row.id}
        headings={['Vật tư', 'Số lượng', 'Ngày đặt', 'NCC hẹn', 'Đã giao', 'Xác nhận nhận']}
        render={row => [row.description, number(row.requestedQuantity), date(row.orderedOn), date(row.promisedOn), date(row.deliveredOn),
          row.received ? 'Đã nhận' : row.receivedQuantity ? 'Đã nhận ' + number(row.receivedQuantity) : 'Chưa nhận']}/>
      {current && (data.mayTrack || data.mayDeliver || data.mayHandover) && data.control?.some(row => row.mayTrack)
        && <TrackingEditor id={id} data={data} project={project}/>}
    </Section>
    {opensOrders(project) && <ProposalOrders id={id}/>}
    {receipt && eligible.length > 0 && <Section title="Xác nhận đã nhận hàng">
      <CommandForm label="Nhận hàng" confirm={partial.length ? `Xác nhận nhận hàng. ${partial.length} dòng mới nhận một phần, phần còn lại tiếp tục chờ nhận.`
          : 'Xác nhận nhận toàn bộ số lượng của các dòng đã chọn.'} disabled={!evidence || !receiptLines.length || invalidAmount}
        request={() => ({ path: '/proposals/' + id + '/receipts', body: { revisionId: data.revision.id, lineIds: receiptLines, assetIds: [evidence], note,
          ...(partial.length > 0 && { quantities: Object.fromEntries(partial.map(line => [line.id, Number(amounts[line.id])])) }) } })}
        onDone={() => { setLines([]); setAmounts({}); }}>
        {eligible.length > 1 && <Stack direction="row" flexWrap="wrap" gap={1}>
          <Button size="small" variant="outlined" onClick={() => setLines(eligible.map(line => line.id))}>Chọn tất cả dòng đã giao</Button>
          {orders.length > 1 && orders.map(name => <Button key={name} size="small" variant="outlined"
            onClick={() => setLines(eligible.filter(line => suppliers.get(line.id) === name).map(line => line.id))}>Chọn cả đơn {name}</Button>)}
        </Stack>}
        {eligible.map(line => <Stack key={line.id} direction="row" flexWrap="wrap" gap={1} alignItems="center"><FormControlLabel label={line.description}
          control={<Checkbox checked={receiptLines.includes(line.id)} onChange={e => setLines(e.target.checked ? [...receiptLines, line.id] : receiptLines.filter(item => item !== line.id))}/>}/>
          {receiptLines.includes(line.id) && <DecimalField size="small" label={'Số lượng nhận (' + line.unitSnapshot + ')'} inputLabel={'Số lượng nhận ' + line.description} min={0} max={remaining(line)}
            value={amounts[line.id] ?? remaining(line)} change={value => setAmounts(previous => ({ ...previous, [line.id]: value }))}
            helperText={'Còn lại ' + number(remaining(line))}/>}
        </Stack>)}
        <EvidenceField project={project.id} kind="receipt" targetId={data.revision.id} label="Tham chiếu biên bản nhận" value={evidence} set={setEvidence}/>
        <TextField size="small" label="Ghi chú bàn giao" value={note} onChange={e => setNote(e.target.value)}/>
      </CommandForm>
    </Section>}
    <Documents key={data.revision.id} project={project.id} targetId={data.revision.id} kind="receipt" readOnly={!data.mayReceive}/>
    <Section title="Lịch sử giao nhận">
      <Pending loading={track.isPending} error={track.error}/>
      {track.data && <Register title="Lịch sử giao nhận" rows={track.data.items} rowKey={row => row.id}
        headings={['Ngày ghi', 'Thao tác', 'Ngày đặt', 'NCC hẹn', 'Thực giao']}
        render={row => [date(row.recordedAt), ({ order: 'Cập nhật mốc đặt', delivery: 'Ghi nhận đã giao', receipt: 'Xác nhận nhận hàng', receipt_partial: 'Nhận một phần',
          documents: 'Cập nhật tình trạng chứng từ' } as Record<string, string>)[row.action] ?? row.action,
          date(row.orderedOn), date(row.promisedOn), date(row.deliveredOn)]}/>}
    </Section>
  </Stack>;
}

/** Prints or saves the comparison with every supplier on one page. */
function ComparisonPrint({ project, data, comparison, revision, proposalId }: { project: Project; data: ProposalDetail; comparison: Comparison; revision: number | null; proposalId: string }) {
  const toast = useToast();
  const [busy, setBusy] = useState('');
  const references = useQuoteReferences(proposalId, comparison.revision?.proposalRevisionId ?? data.revision.id, data.mayReadPrice === true);
  async function run(kind: 'print' | 'save') {
    setBusy(kind);
    try {
      const pdf = await import('./quotePdf');
      const items = new Map(data.lines.map(row => [row.id, row]));
      const source: ComparisonSource = { company: project.company, project: project.code + ' · ' + project.name, proposal: data.revision.businessNumber ?? null, title: comparison.revision?.title ?? null, revision,
        recordedAt: comparison.revision?.recordedAt ?? null, state: comparison.state, note: comparison.revision?.note ?? null, quotes: comparison.quotes, fees: comparison.fees,
        lines: comparison.lines.map(row => ({ ...row, materialCode: row.materialCode ?? items.get(row.proposalLineId)?.code, unitSnapshot: row.unitSnapshot ?? items.get(row.proposalLineId)?.unitSnapshot ?? null, requestedQuantity: row.requestedQuantity ?? items.get(row.proposalLineId)?.requestedQuantity })),
        norm: new Map(data.control?.map(row => [row.id, row.normPrice])), lowest: new Map(references.data?.map(row => [row.id, row.lowest])), printedAt: new Date() };
      const paper = await (kind === 'print' ? pdf.printComparison(source) : pdf.saveComparison(source));
      if (paper === 'A3') toast('Bảng quá dài cho khổ A4 nên trang dùng khổ A3. Máy in A4 chọn Vừa trang giấy để in gọn một trang.', 'info');
    } catch (error) { toast(error instanceof Error ? error.message : 'Không tạo được bản in. Thử lại.', 'error'); } finally { setBusy(''); }
  }
  const disabled = !comparison.quotes.length || references.isLoading || Boolean(busy);
  return <><Button variant="contained" loading={busy === 'print'} disabled={disabled} onClick={() => void run('print')}>In bảng so sánh</Button>
    <Button variant="outlined" loading={busy === 'save'} disabled={disabled} onClick={() => void run('save')}>Xuất PDF</Button></>;
}
