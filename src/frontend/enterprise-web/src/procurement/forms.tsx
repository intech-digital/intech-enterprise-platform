import { useMemo, useRef, useState, type Dispatch, type ReactNode, type SetStateAction } from 'react';
import { Alert, Box, Button, IconButton, Stack, TextField, Tooltip, Typography } from '@mui/material';
import { useIsMutating, useMutation } from '@tanstack/react-query';
import { previewFile, query, useProcurement, type Choice, type Outcome, type Page } from './api';
import { DecimalField, CommandForm, ExportButton, Pending, Pick, ProcurementIcon, Register, choice, number } from './shared';
import { Documents } from './Documents';
import { ImagePreview, isPreviewImage } from '../ImagePreview';
import { allocated, NormLinePicker, type Allocation, type NormOptions } from './NormAllocation';

export function useParticipants(project: string | undefined, kind: string, proposalId?: string, enabled = true) {
  return useProcurement<{ id: string; displayName: string }[]>(project ? '/projects/' + project + '/participants' + query({ kind, proposalId }) : null, enabled);
}

export function useEvidence(project: string | undefined, kind: string, enabled = true, targetId?: string) {
  return useProcurement<(Choice & { contentType: string })[]>(project ? '/projects/' + project + '/my-evidence' + query({ kind, targetId }) : null, enabled);
}

export function EvidenceField({ project, kind, value, set, label, required = true, targetId, compact, disabled }: {
  project: string; kind: 'signature' | 'receipt' | 'inspection'; value: string; set: (id: string) => void;
  label: string; required?: boolean; targetId?: string; compact?: boolean; disabled?: boolean;
}) {
  const evidence = useEvidence(project, kind, true, targetId);
  const asset = value ? evidence.data?.find(row => row.id === value) : evidence.data?.length === 1 ? evidence.data[0] : undefined;
  return <>
    <Pending loading={evidence.isPending} error={evidence.error} retry={compact ? () => void evidence.refetch() : undefined}/>
    <Pick label={label} value={evidence.data?.some(row => row.id === value) ? value : ''} set={set}
      choices={evidence.data ?? []} required={required} disabled={disabled}/>
    {asset && isPreviewImage(asset.contentType) && <ImagePreview compact={compact} alt={label + ' · ' + asset.name}
      src={'/api/procurement/projects/' + project + '/my-evidence/' + asset.id + '/image' + query({ kind, targetId })}/>}
    {evidence.isSuccess && !evidence.data.length && <Alert severity="info">Chưa có tệp sẵn sàng trong phạm vi này.</Alert>}
    {kind === 'signature' ? (compact ? <details>
      <Typography component="summary" variant="body2" sx={{ cursor: 'pointer', color: 'primary.main' }}>Tải chữ ký cá nhân</Typography>
      {!disabled && <Stack mt={1}><Documents kind="signature" selected={set}/></Stack>}
    </details> : <Documents kind="signature" selected={set}/>) :
      <Documents project={project} kind={kind} targetId={targetId} selected={set}/>}
  </>;
}

export function Participant({ project, kind, proposalId, value, set, label, exclude = [], emptyHint }: {
  project: string; kind: string; proposalId?: string; value: string; set: (id: string) => void; label: string;
  exclude?: string[]; emptyHint?: string;
}) {
  const people = useParticipants(project, kind, proposalId);
  const choices = (people.data ?? []).filter(person => !exclude.includes(person.id)).map(person => choice(person.id, person.displayName));
  return <>
    <Pick label={label} value={choices.some(person => person.id === value) ? value : ''} set={set}
      choices={choices} helperText={people.isSuccess && !choices.length ? emptyHint : undefined}/>
    <Pending error={people.error}/>
  </>;
}

type MaterialOption = Choice & { unit?: string };
export interface EditLine {
  key: string; materialId: string; material?: MaterialOption; quantity: string; requiredOn: string; varianceReason: string; price: string;
  allocations: Allocation[];
}
export const emptyLine = (): EditLine => ({ key: crypto.randomUUID(), materialId: '', quantity: '', requiredOn: '', varianceReason: '', price: '', allocations: [] });
export const hasMaterialEdits = (lines: EditLine[]) => lines.some(row => row.materialId || row.quantity || row.price || row.requiredOn || row.varianceReason);

const validDecimal = (value: string, minimum: number) => value !== '' && Number.isFinite(Number(value))
  && Number(value) >= minimum && Number(value) < 1e20 && (value.split('.')[1]?.length ?? 0) <= 8;
export function materialLineErrors(lines: EditLine[], options: { allowRepeated?: boolean; price?: boolean; norm?: NormOptions }) {
  const counts = new Map<string, number>();
  for (const row of lines) counts.set(row.materialId, (counts.get(row.materialId) ?? 0) + 1);
  const known = new Set(options.norm?.items.map(row => row.key));
  return new Map(lines.map(row => [row.key, {
    material: !row.materialId ? 'Chọn vật tư trong danh mục.' : !options.allowRepeated && (counts.get(row.materialId) ?? 0) > 1
      ? 'Vật tư đã có trong bảng.' : '',
    quantity: validDecimal(row.quantity, .00000001) ? '' : 'Nhập số dương, tối đa 8 chữ số thập phân.',
    norm: !row.allocations.length ? '' : options.norm && row.allocations.some(item => !known.has(item.lineKey)) ? 'Dòng định mức đã thay đổi, chọn lại.'
      : allocated(row.allocations) !== Number(row.quantity) ? 'Phân bổ ' + number(allocated(row.allocations)) + ' khác số lượng đề xuất.' : '',
    price: options.price && row.price && !validDecimal(row.price, 0) ? 'Nhập giá không âm, tối đa 8 chữ số thập phân.' : '',
  }]));
}

export function validMaterialLines(lines: EditLine[], errors: ReturnType<typeof materialLineErrors>, limit: number) {
  return lines.length > 0 && lines.length <= limit && Array.from(errors.values()).every(row => !row.material && !row.quantity && !row.price && !row.norm);
}

export function MaterialLines({ project, lines, change, variant, price, reasons, errors, limit, disabled, tools, norm }: {
  project: string; lines: EditLine[]; change: Dispatch<SetStateAction<EditLine[]>>;
  variant: 'norm' | 'proposal'; price?: boolean; reasons?: string[]; errors: ReturnType<typeof materialLineErrors>;
  limit: number; disabled: boolean; tools?: ReactNode;
  /** Lines of the norm in force. A proposal line is charged to one or more of them. */
  norm?: NormOptions;
}) {
  const [dividing, divide] = useState<EditLine>();
  const [search, setSearch] = useState('');
  const catalog = useProcurement<Page<MaterialOption>>('/projects/' + project + '/materials' + query({ limit: 100, search: search.trim() }));
  const items = catalog.data?.items ?? [];
  const byId = new Map(items.map(row => [row.id, row]));
  const proposal = variant === 'proposal';
  const byMaterial = useMemo(() => {
    const map = new Map<string, NormOptions['items']>();
    for (const option of norm?.items ?? []) map.set(option.materialId, [...map.get(option.materialId) ?? [], option]);
    return map;
  }, [norm]);
  const charged = Boolean(proposal && norm?.revisionId);
  function setQuantity(line: EditLine, quantity: string) {
    // One norm line takes the whole quantity. A division over several lines is only changed by the person who made it.
    update(line.key, { quantity, ...(line.allocations.length === 1 && { allocations: [{ ...line.allocations[0], quantity }] }) });
  }
  function normCell(line: EditLine, index: number, issue?: string) {
    const options = byMaterial.get(line.materialId) ?? [];
    if (!line.materialId) return '—';
    if (!options.length) return <Typography variant="body2" color="warning.main">Ngoài định mức</Typography>;
    const single = options.length === 1 ? options[0] : undefined;
    if (single) return <Typography variant="body2">Còn {single.remaining == null ? 'chưa có số' : number(single.remaining)}<Typography component="span" variant="caption" color="text.secondary" display="block">{single.group ?? 'Chưa phân loại'}</Typography></Typography>;
    const picked = line.allocations.map(item => options.find(option => option.key === item.lineKey)?.group ?? 'Chưa phân loại');
    return <Box><Button size="small" variant={picked.length ? 'text' : 'outlined'} disabled={disabled} aria-label={'Chọn dòng định mức ' + index} title={picked.join('; ')} onClick={() => divide(line)}>
      {picked.length === 0 ? 'Chọn trong ' + options.length + ' dòng' : picked.length === 1 ? 'Đã chọn 1 dòng' : 'Chia ' + picked.length + ' dòng'}</Button>
      <Typography variant="caption" display="block" color={issue ? 'error.main' : 'text.secondary'} sx={{ overflowWrap: 'anywhere' }}>{issue || (picked.length === 1 ? picked[0] : picked.length ? 'Tổng ' + number(allocated(line.allocations)) : 'Cần chọn trước khi trình ký')}</Typography></Box>;
  }
  function update(key: string, patch: Partial<EditLine>) {
    change(current => current.map(row => row.key === key ? { ...row, ...patch } : row));
  }
  return <Stack gap={1.25} minWidth={0}>
    <Stack direction="row" gap={1} flexWrap="wrap" alignItems="center">
      <TextField label="Tìm vật tư trong danh mục" type="search" value={search} onChange={event => setSearch(event.target.value)}
        disabled={disabled} slotProps={{ htmlInput: { maxLength: 120 } }} sx={{ flex: '1 1 18rem', minWidth: 0, maxWidth: '38rem' }}/>
      <Button type="button" variant="outlined" startIcon={<ProcurementIcon path="M12 5v14M5 12h14"/>}
        onClick={() => change(current => [...current, emptyLine()])} disabled={disabled || lines.length >= limit}>
        {proposal ? 'Thêm dòng vật tư' : 'Thêm vật tư'}
      </Button>
      {tools && <Stack direction="row" gap={1} flexWrap="wrap" sx={{ ml: { lg: 'auto' } }}>{tools}</Stack>}
    </Stack>
    <Pending loading={catalog.isPending} error={catalog.error} retry={() => void catalog.refetch()}/>
    {catalog.data && !items.length && <Typography variant="body2" color="text.secondary">Không tìm thấy vật tư phù hợp.</Typography>}
    {catalog.data && catalog.data.count > items.length && <Typography variant="caption" color="text.secondary">
      Hiện {items.length}/{catalog.data.count} vật tư. Tìm theo mã hoặc tên để thu hẹp danh sách.
    </Typography>}
    {lines.length > limit && <Alert severity="warning">Bảng có {number(lines.length)} dòng, tối đa {number(limit)} dòng. Bỏ bớt dòng hoặc tách thành nhiều lần lập.</Alert>}
    <Register title={proposal ? 'Dòng vật tư đề xuất' : 'Nhập dòng định mức'} compact sticky rows={lines}
      editable={{ widths: [56, undefined, 108, 144, ...(price ? [165] : []), ...(charged ? [178] : []), ...(proposal ? [148, 188] : []), 56],
        minWidth: charged ? 1108 : proposal ? 930 : price ? 710 : 550 }}
      rowKey={row => row.key}
      headings={['STT', 'Mã và tên vật tư', 'Đơn vị tính', proposal ? 'Số lượng đề xuất' : 'Số lượng',
        ...(price ? ['Đơn giá định mức'] : []), ...(charged ? ['Dòng định mức'] : []), ...(proposal ? ['Ngày cần giao', 'Lý do ngoài/vượt định mức'] : []), 'Thao tác']}
      render={(line, index) => {
        const n = index + 1;
        const material = byId.get(line.materialId) ?? line.material;
        const choices = material && !byId.has(material.id) ? [material, ...items] : items;
        const issue = errors.get(line.key);
        const materialError = (line.materialId || line.quantity) ? issue?.material : undefined;
        const quantityError = (line.materialId || line.quantity) ? issue?.quantity : undefined;
        return [
          n,
          <Pick label={'Vật tư ' + n} inCell value={line.materialId} choices={choices} required disabled={disabled}
            set={materialId => update(line.key, { materialId, ...(materialId !== line.materialId && { allocations: [] }), material: byId.get(materialId) ?? (materialId === line.materialId ? material : undefined) })}
            error={Boolean(materialError)} helperText={materialError}/>,
          material?.unit,
          <DecimalField inputLabel={'Số lượng ' + n} value={line.quantity} change={quantity => setQuantity(line, quantity)}
            required min={.00000001} disabled={disabled} error={Boolean(quantityError)} helperText={quantityError}/>,
          ...(price ? [<DecimalField inputLabel={'Đơn giá định mức ' + n} value={line.price} change={value => update(line.key, { price: value })}
            min={0} disabled={disabled} error={Boolean(issue?.price)} helperText={issue?.price || undefined}/>] : []),
          ...(charged ? [normCell(line, n, issue?.norm)] : []),
          ...(proposal ? [
            <TextField type="date" value={line.requiredOn} onChange={e => update(line.key, { requiredOn: e.target.value })}
              disabled={disabled} slotProps={{ input: { notched: false }, htmlInput: { 'aria-label': 'Ngày cần giao ' + n } }}/>,
            reasons?.length ? <Pick label={'Lý do ngoài hoặc vượt định mức ' + n} inCell value={line.varianceReason}
              set={varianceReason => update(line.key, { varianceReason })} all="Chọn lý do…" disabled={disabled}
              choices={[...new Set([...reasons, line.varianceReason].filter(Boolean))].map(reason => choice(reason, reason))}/> :
              <TextField value={line.varianceReason} onChange={e => update(line.key, { varianceReason: e.target.value })}
                disabled={disabled} slotProps={{ input: { notched: false }, htmlInput: { 'aria-label': 'Lý do ngoài hoặc vượt định mức ' + n, maxLength: 1200 } }}/>,
          ] : []),
          <Tooltip title={'Bỏ dòng ' + n} disableInteractive>
            <span style={{ display: 'inline-flex' }}>
              <IconButton type="button" color="error" aria-label={'Bỏ dòng ' + n} disabled={disabled} sx={{ width: 36, height: 36 }}
                onClick={() => change(current => current.length === 1 ? [emptyLine()] : current.filter(item => item.key !== line.key))}>
                <ProcurementIcon path="M4 7h16M10 11v6m4-6v6M6 7l1 13h10l1-13M9 7V4h6v3"/>
              </IconButton>
            </span>
          </Tooltip>,
        ];
      }}/>
    {dividing && norm && <NormLinePicker options={norm.items} material={dividing.materialId} close={() => divide(undefined)}
      initial={dividing.allocations.length ? dividing.allocations : undefined}
      others={charges(lines.filter(row => row.key !== dividing.key))} apply={rows => {
        const allocations = rows.map(row => ({ lineKey: row.option.key, quantity: row.quantity }));
        update(dividing.key, { allocations, quantity: String(allocated(allocations)) });
        divide(undefined);
      }}/>}
  </Stack>;
}

/** What the lines on screen already take from each norm line. */
export function charges(lines: EditLine[]) {
  const taken = new Map<string, number>();
  for (const row of lines) for (const item of row.allocations) taken.set(item.lineKey, (taken.get(item.lineKey) ?? 0) + (Number(item.quantity) || 0));
  return taken;
}

export function MaterialEntryFooter({ status, children }: { status: string; children: ReactNode }) {
  return <Stack component="footer" direction="row" flexWrap="wrap" gap={1} alignItems="center" justifyContent="space-between"
    sx={{ position: 'sticky', bottom: 0, zIndex: 3, bgcolor: 'background.paper', p: 1.25, border: 1, borderColor: 'divider', borderRadius: 2 }}>
    <Typography variant="body2" color="text.secondary" role="status">{status}</Typography>
    <Stack direction="row" gap={1} flexWrap="wrap" sx={{ ml: 'auto' }}>{children}</Stack>
  </Stack>;
}

interface WorkbookPreview {
  sheet: string; previousRevisionId?: string; policyRevision?: number;
  items: { row: number; code: string; materialId?: string | null; quantity?: number | null; unit?: string; name?: string;
    price?: number | null; requiredOn?: string | null; error?: string | null }[];
  errors?: WorkbookIssue[];
}
interface WorkbookIssue { row: number | null; code: string; column?: string | null }
type WorkbookKind = 'proposal' | 'norm' | 'catalog';
const templateNames = { proposal: 'Mau de xuat.xlsx', norm: 'Mau dinh muc.xlsx', catalog: 'Mau thu vien ma.xlsx', quotation: 'Mau bang bao gia.xlsx' };
export const workbookSizeLimit = 4 * 1024 * 1024;

export function WorkbookTemplate(props: ({ project: string; kind: WorkbookKind } | { path: string; kind: 'quotation' }) & { label?: string }) {
  const path = 'project' in props ? '/projects/' + props.project + '/workbooks/' + props.kind : props.path;
  return <ExportButton path={path + '/template'} name={templateNames[props.kind]}>{props.label ?? 'Tải Excel mẫu'}</ExportButton>;
}
const fileErrors: Record<string, string> = {
  invalid_quotation_terms: 'Điều khoản quá dài hoặc có nhiều giá trị khác nhau',
  invalid_quotation_fee: 'Dòng chi phí thiếu số lượng hoặc vượt giới hạn',
  missing_quotation_code: 'Thiếu mã hàng. Đối chiếu gợi ý trước khi nhập.',
  supplier_unresolved: 'Tên nhà cung cấp chưa có hoặc trùng trong công trình',
  quotation_line_unresolved: 'Mã hàng và đơn vị không khớp duy nhất một dòng đề xuất',
  quotation_quantity_mismatch: 'Số lượng khác đề xuất. Hãy nhập thủ công và ghi lý do.',
  workbook_proposal_mismatch: 'Số đề xuất trong tệp khác đề xuất hiện tại',
  unsupported_fee_or_missing_code: 'Dòng phí hoặc thiếu mã cần đối chiếu trước khi nhập',
  ambiguous_supplier_selection: 'Đánh dấu nhiều nhà cung cấp. Kiểm tra ô tô vàng.',
  invalid_quantity: 'Số lượng không hợp lệ', invalid_unit: 'Thiếu đơn vị hợp lệ', unit_mismatch: 'Đơn vị khác danh mục',
  unknown_material: 'Chưa có mã trong công trình', ambiguous_material: 'Có nhiều mã trùng', invalid_material_code: 'Mã hàng không hợp lệ',
  duplicate_material: 'Vật tư xuất hiện nhiều lần', duplicate_material_structure: 'Trùng cấu trúc mã', invalid_code_parts: 'Thành phần mã không đúng quy ước',
  workbook_project_mismatch: 'Mã công trình trong tệp khác công trình đang chọn', invalid_row_count: 'Số dòng vượt giới hạn hoặc tệp rỗng',
  invalid_price: 'Đơn giá không hợp lệ', invalid_delivery_date: 'Ngày giao không hợp lệ',
  invalid_vat_rate: 'Thuế VAT phải từ 0 đến 100.',
};
const issueText = (issue: WorkbookIssue) => [issue.row == null ? '' : 'Dòng ' + issue.row,
  issue.column ? 'Cột ' + issue.column : '', fileErrors[issue.code] ?? issue.code].filter(Boolean).join(' · ');
interface QuotePreview {
  sheets: { sheet: string; suppliers: string[]; selected: number | null; errors: WorkbookIssue[];
    items: { row: number; code: string; unit: string; quantity: number | null; prices: (number | null)[];
      description: string; fee: boolean; suggestedCode: string | null }[] }[];
}
function WorkbookFile({ label, file, select, busy }: { label: string; file: File | null; select: (file: File) => void; busy: boolean }) {
  const input = useRef<HTMLInputElement>(null);
  const [error, setError] = useState('');
  function accept(files: FileList | null) {
    if (!files?.length || busy) return;
    if (files.length !== 1 || !/\.xlsx$/i.test(files[0].name)) {
      setError('Chọn một tệp XLSX cho mỗi lần xem trước.');
      return;
    }
    if (!files[0].size || files[0].size > workbookSizeLimit) {
      setError('Chọn tệp có dữ liệu và dung lượng tối đa 4 MB.');
      return;
    }
    setError('');
    select(files[0]);
  }
  return <Stack gap={1}>
    <Button type="button" variant="outlined" disabled={busy} onClick={() => input.current?.click()}
      startIcon={<ProcurementIcon path="M12 16V4m-4 4 4-4 4 4M4 15v5h16v-5"/>}
      onDragOver={event => { event.preventDefault(); event.dataTransfer.dropEffect = busy ? 'none' : 'copy'; }}
      onDrop={event => { event.preventDefault(); accept(event.dataTransfer.files); }}
      sx={{ py: { xs: 2, sm: 3 }, borderStyle: 'dashed', justifyContent: 'flex-start' }}>
      {file?.name ?? label}
    </Button>
    <input hidden ref={input} type="file" accept=".xlsx" aria-label={label} disabled={busy}
      onChange={event => { accept(event.target.files); event.target.value = ''; }}/>
    <Typography variant="caption" color="text.secondary">Kéo thả hoặc chọn một tệp. Xem trước để kiểm tra dữ liệu trước khi lưu.</Typography>
    {error && <Alert severity="warning">{error}</Alert>}
  </Stack>;
}

function WorkbookInput({ file, fixed, label, busy, loading, error, onPick, onPreview }: {
  file: File | null; fixed?: boolean; label: string; busy: boolean; loading: boolean; error: Error | null;
  onPick: (file: File) => void; onPreview: (file: File) => void;
}) {
  return <>
    {!fixed && <WorkbookFile label={label} file={file} busy={busy} select={onPick}/>}
    <Button disabled={!file || busy} onClick={() => file && onPreview(file)} sx={{ alignSelf: 'flex-start' }}>
      {label === 'Tệp bảng giá XLSX' ? 'Xem trước bảng giá' : 'Xem trước'}
    </Button>
    <Pending loading={loading} error={error}/>
  </>;
}

export function QuotationWorkbook({ path, done, source }: { path: string; done: (result: Outcome) => void; source?: File }) {
  const [file, setFile] = useState<File | null>(source ?? null);
  const [imported, setImported] = useState(false);
  const preview = useMutation({ mutationFn: (source: File) =>
    previewFile<QuotePreview>(path + '/preview' + query({ fileName: source.name }), source) });
  const saving = useIsMutating({ mutationKey: ['procurement', 'command'] }) > 0;
  const sheets = preview.data?.sheets;
  return <Stack gap={1.25}>
    <WorkbookTemplate kind="quotation" path={path}/>
    <WorkbookInput label="Tệp bảng giá XLSX" file={file} fixed={Boolean(source)} busy={preview.isPending || saving} loading={preview.isPending} error={preview.error}
      onPick={picked => { setImported(false); preview.reset(); setFile(picked); }} onPreview={picked => preview.mutate(picked)}/>
    {imported && <Alert severity="success" role="status">Đã lưu bảng giá nháp.</Alert>}
    {sheets && <>
      {sheets.map(sheet => <Stack key={sheet.sheet} gap={1}>
        <Typography variant="subtitle2">{sheet.sheet} · {sheet.items.length} dòng · {sheet.selected === null ? 'Chưa chọn NCC' : 'Chọn ' + sheet.suppliers[sheet.selected]}</Typography>
        {sheet.errors.map((error, i) => <Alert key={i} severity="warning">{issueText(error)}</Alert>)}
        <Register title={sheet.sheet} rows={sheet.items.slice(0, 25)} rowKey={row => String(row.row)}
          headings={['Dòng', 'Nội dung', 'Mã hàng', 'Đơn vị', 'Số lượng', ...sheet.suppliers]}
          render={row => [row.row, row.description, row.fee ? 'Chi phí đi kèm' : row.code || (row.suggestedCode ? 'Gợi ý ' + row.suggestedCode : '—'),
            row.unit, number(row.quantity), ...row.prices.map(number)]}/>
        {sheet.items.length > 25 && <Typography variant="caption">Hiện 25 dòng đầu. Kiểm tra lỗi trên toàn bộ tệp trước khi ghi.</Typography>}
      </Stack>)}
      <CommandForm label="Nhập bảng giá" disabled={sheets.some(sheet => sheet.errors.length > 0)}
        confirm="Tạo một bảng nháp cho mỗi sheet. Rà soát thuế, phí và bổ sung điều khoản trước khi trình ký."
        request={() => ({ path: path + '/import' + query({ fileName: file?.name }), body: file })} onDone={result => {
          setImported(true); setFile(null); preview.reset(); done(result);
        }}/>
    </>}
  </Stack>;
}
interface WorkbookStage {
  limit: number;
  allowPrice?: boolean;
  replaces: boolean;
  apply: (lines: EditLine[]) => void;
}

export function WorkbookForm({ id, kind, done, source, stage, control }: {
  control?: boolean;
  id: string; kind: WorkbookKind; done?: (result: Outcome) => void; source?: File; stage?: WorkbookStage;
}) {
  const [file, setFile] = useState<File | null>(source ?? null);
  const [signer, setSigner] = useState('');
  const [imported, setImported] = useState(false);
  const [confirmReplace, setConfirmReplace] = useState(false);
  const path = '/projects/' + id + '/workbooks/' + kind;
  const preview = useMutation({ mutationFn: (source: File) => previewFile<WorkbookPreview>(path + '/preview' + query({ fileName: source.name, control: control ? 1 : undefined }), source) });
  const saving = useIsMutating({ mutationKey: ['procurement', 'command'] }) > 0;
  const data = preview.data;
  const errors = data?.errors?.length || data?.items.some(row => row.error);
  const stageError = stage && data && !errors
    ? data.items.length > stage.limit ? 'Tệp vượt giới hạn ' + number(stage.limit) + ' dòng của biểu mẫu.'
      : !stage.allowPrice && data.items.some(row => row.price != null) ? 'Để trống đơn giá trong tệp cho nghiệp vụ đang chọn.'
      : !data.items.length || data.items.some(row => !row.materialId || row.quantity == null)
        ? 'Tệp chưa có dòng vật tư hợp lệ.' : ''
    : '';
  const params = new URLSearchParams(query({ fileName: file?.name, previousRevisionId: data?.previousRevisionId, policyRevision: data?.policyRevision }));
  if (control) params.set('control', '1');
  if (signer) params.append('signer', signer);
  function applyRows() {
    if (!stage || !data || errors || stageError) return;
    stage.apply(data.items.map(row => ({
      ...emptyLine(), materialId: row.materialId!, quantity: String(row.quantity), price: row.price == null ? '' : String(row.price),
      requiredOn: row.requiredOn ?? '', material: { id: row.materialId!, code: row.code, name: row.name ?? row.code, unit: row.unit },
    })));
  }
  return <Stack gap={1.25}>
    <WorkbookTemplate kind={kind} project={id}/>
    <WorkbookInput label="Tệp XLSX" file={file} fixed={Boolean(source)} busy={preview.isPending || saving}
      loading={preview.isPending} error={preview.error}
      onPick={picked => { setImported(false); setConfirmReplace(false); preview.reset(); setFile(picked); }}
      onPreview={picked => { setConfirmReplace(false); preview.mutate(picked); }}/>
    {imported && <Alert severity="success" role="status">{kind === 'catalog' ? 'Đã trình ký lô mã.' : 'Đã nhập dữ liệu từ Excel.'}</Alert>}
    {data && <>
      <Typography variant="subtitle2">{data.sheet} · {data.items.length} dòng</Typography>
      {data.errors?.map((error, index) => <Alert key={index} severity="warning">
        {issueText(error)}
      </Alert>)}
      <Register title="Xem trước workbook" rows={control ? data.items : data.items.slice(0, 25)} rowKey={row => String(row.row)}
        headings={['Dòng', 'Mã hàng', 'ĐVT / tên', 'Khối lượng', ...((stage || control) && kind === 'proposal' ? ['Ngày cần giao'] : []), 'Lỗi']}
        render={row => [row.row, row.code, row.unit ?? row.name, number(row.quantity),
          ...((stage || control) && kind === 'proposal' ? [row.requiredOn] : []), row.error ? fileErrors[row.error] ?? row.error : '']}/>
      {!control && data.items.length > 25 && <Typography variant="caption">Hiện 25 dòng đầu. Kiểm tra lỗi bên trên trước khi ghi.</Typography>}
      {stage ? <>
        {stageError && <Alert severity="warning">{stageError}</Alert>}
        <Typography variant="body2" color="text.secondary">Dữ liệu được nạp vào bảng để kiểm tra và lưu hoặc trình duyệt theo thao tác của bạn.</Typography>
        {confirmReplace ? <Alert severity="warning" action={<Stack direction="row" gap={1}>
          <Button size="small" onClick={() => setConfirmReplace(false)}>Giữ dòng hiện tại</Button>
          <Button size="small" onClick={applyRows} disabled={saving || preview.isPending}>Thay thế dòng vật tư</Button>
        </Stack>}>Thay toàn bộ các dòng đang nhập bằng các dòng từ Excel?</Alert>
          : <Button variant="contained" disabled={Boolean(errors || stageError || saving || preview.isPending)}
            sx={{ alignSelf: 'flex-start' }} onClick={() => { if (stage.replaces) setConfirmReplace(true); else applyRows(); }}>Nạp vào bảng vật tư</Button>}
      </> : <>
        {kind === 'catalog' && <Participant project={id} kind="catalog" label="Người duyệt lô mã" value={signer} set={setSigner}/>}
        <CommandForm label={kind === 'catalog' ? 'Trình ký lô mã' : 'Nhập workbook'} disabled={Boolean(errors || kind === 'catalog' && !signer)}
          confirm={control ? 'Tạo đề xuất nháp mới từ các dòng đã kiểm tra. Hồ sơ đã duyệt được giữ nguyên.' : 'Dữ liệu hợp lệ sẽ được ghi vào công trình đang chọn.'}
          request={() => ({ path: path + '/import?' + params.toString(), body: file })} onDone={result => {
            setImported(true); setFile(null); preview.reset(); done?.(result);
          }}/>
      </>}
    </>}
  </Stack>;
}
