import { useState } from 'react';
import { Alert, Button, Stack, TextField, Typography } from '@mui/material';
import { useMutation } from '@tanstack/react-query';
import { previewFile, query, useProcurement, type Choice, type Outcome } from './api';
import { CommandForm, Pending, Pick, Register, choice, number } from './shared';
import { Documents } from './Documents';

export function useParticipants(project: string | undefined, kind: string, proposalId?: string, enabled = true) {
  return useProcurement<{ id: string; displayName: string }[]>(project ? '/projects/' + project + '/participants' + query({ kind, proposalId }) : null, enabled);
}

export function useEvidence(project: string | undefined, kind: string, enabled = true, targetId?: string) {
  return useProcurement<Choice[]>(project ? '/projects/' + project + '/my-evidence' + query({ kind, targetId }) : null, enabled);
}

export function EvidenceField({ project, kind, value, set, label, required = true, targetId }: { project: string; kind: 'signature' | 'receipt' | 'inspection'; value: string; set: (id: string) => void; label: string; required?: boolean; targetId?: string }) {
  const evidence = useEvidence(project, kind, true, targetId);
  return <>
    <Pending loading={evidence.isPending} error={evidence.error}/>
    <Pick label={label} value={value} set={set} choices={evidence.data ?? []} required={required}/>
    {evidence.isSuccess && !evidence.data.length && <Alert severity="info">Chưa có tệp sẵn sàng trong phạm vi này.</Alert>}
    <Documents project={project} kind={kind} targetId={targetId} selected={set}/>
  </>;
}

export function Participant({ project, kind, proposalId, value, set, label }: {
  project: string; kind: string; proposalId?: string; value: string; set: (id: string) => void; label: string;
}) {
  const people = useParticipants(project, kind, proposalId);
  return <>
    <Pick label={label} value={value} set={set} choices={(people.data ?? []).map(person => choice(person.id, person.displayName))}/>
    <Pending error={people.error}/>
  </>;
}

export interface EditLine { materialId: string; quantity: string; requiredOn: string; varianceReason: string; price: string }
export const emptyLine = (): EditLine => ({ materialId: '', quantity: '', requiredOn: '', varianceReason: '', price: '' });
export const validLines = (lines: EditLine[], allowRepeatedMaterial = false) => lines.length > 0 && lines.every(row => row.materialId && Number(row.quantity) > 0)
  && (allowRepeatedMaterial || new Set(lines.map(row => row.materialId)).size === lines.length);

export function MaterialLines({ items, lines, change, variant, price }: {
  items: Choice[]; lines: EditLine[]; change: (items: EditLine[]) => void; variant: 'norm' | 'proposal'; price?: boolean;
}) {
  function update(i: number, fields: Partial<EditLine>) {
    change(lines.map((line, index) => index === i ? { ...line, ...fields } : line));
  }
  return <Stack gap={1.25}>
    {lines.map((line, i) => <Stack key={i} direction={{ xs: 'column', sm: 'row' }} flexWrap="wrap" gap={1} alignItems={{ sm: 'center' }}>
      <Pick label={'Vật tư ' + (i + 1)} value={line.materialId} set={materialId => update(i, { materialId })} choices={items} required/>
      <TextField size="small" label={'Số lượng ' + (i + 1)} type="number" value={line.quantity} onChange={e => update(i, { quantity: e.target.value })}
        required slotProps={{ htmlInput: { min: '0.00000001', step: 'any' } }} sx={{ maxWidth: { sm: 137 } }}/>
      {variant === 'proposal' && <>
        <TextField size="small" label="Ngày cần giao" type="date" value={line.requiredOn} onChange={e => update(i, { requiredOn: e.target.value })} slotProps={{ inputLabel: { shrink: true } }}/>
        <TextField size="small" label="Lý do ngoài hoặc vượt định mức" value={line.varianceReason} onChange={e => update(i, { varianceReason: e.target.value })}/>
      </>}
      {price && <TextField size="small" label="Đơn giá định mức" type="number" value={line.price} onChange={e => update(i, { price: e.target.value })}
        slotProps={{ htmlInput: { min: 0, step: 'any' } }}/>}
      {lines.length > 1 && <Button color="error" size="small" onClick={() => change(lines.filter((_, index) => index !== i))}>Bỏ dòng {i + 1}</Button>}
    </Stack>)}
    <Button onClick={() => change([...lines, emptyLine()])} sx={{ alignSelf: 'flex-start' }}>Thêm dòng vật tư</Button>
  </Stack>;
}

interface WorkbookPreview {
  sheet: string; previousRevisionId?: string; policyRevision?: number;
  items: { row: number; code: string; quantity?: number | null; unit?: string; name?: string; error?: string | null }[];
  errors?: { row: number | null; code: string }[];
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
};
interface QuotePreview {
  sheets: { sheet: string; suppliers: string[]; selected: number | null; errors: { row: number | null; code: string }[];
    items: { row: number; code: string; unit: string; quantity: number | null; prices: (number | null)[];
      description: string; fee: boolean; suggestedCode: string | null }[] }[];
}
export function QuotationWorkbook({ path, done }: { path: string; done: (result: Outcome) => void }) {
  const [file, setFile] = useState<File | null>(null);
  const preview = useMutation({ mutationFn: (source: File) =>
    previewFile<QuotePreview>(path + '/preview' + query({ fileName: source.name }), source) });
  const sheets = preview.data?.sheets;
  return <Stack gap={1.25}>
    <Button component="label" variant="outlined" disabled={preview.isPending} sx={{ alignSelf: 'flex-start' }}>Chọn tệp bảng giá XLSX
      <input hidden type="file" accept=".xlsx" aria-label="Tệp bảng giá XLSX" onChange={event => {
        preview.reset();
        setFile(event.target.files?.[0] ?? null);
      }}/>
    </Button>
    {file && <Typography variant="body2">{file.name}</Typography>}
    <Button disabled={!file || preview.isPending} onClick={() => file && preview.mutate(file)} sx={{ alignSelf: 'flex-start' }}>Xem trước bảng giá</Button>
    <Pending loading={preview.isPending} error={preview.error}/>
    {sheets && <>
      {sheets.map(sheet => <Stack key={sheet.sheet} gap={1}>
        <Typography variant="subtitle2">{sheet.sheet} · {sheet.items.length} dòng · {sheet.selected === null ? 'Chưa chọn NCC' : 'Chọn ' + sheet.suppliers[sheet.selected]}</Typography>
        {sheet.errors.map((error, i) => <Alert key={i} severity="warning">{error.row ? 'Dòng ' + error.row + ' · ' : ''}{fileErrors[error.code] ?? error.code}</Alert>)}
        <Register title={sheet.sheet} rows={sheet.items.slice(0, 25)} rowKey={row => String(row.row)}
          headings={['Dòng', 'Nội dung', 'Mã hàng', 'Đơn vị', 'Số lượng', ...sheet.suppliers]}
          render={row => [row.row, row.description, row.fee ? 'Chi phí đi kèm' : row.code || (row.suggestedCode ? 'Gợi ý ' + row.suggestedCode : '—'),
            row.unit, number(row.quantity), ...row.prices.map(number)]}/>
        {sheet.items.length > 25 && <Typography variant="caption">Hiện 25 dòng đầu. Kiểm tra lỗi trên toàn bộ tệp trước khi ghi.</Typography>}
      </Stack>)}
      <CommandForm label="Nhập bảng giá" disabled={sheets.some(sheet => sheet.errors.length > 0)}
        confirm="Tạo một bảng nháp cho mỗi sheet. Rà soát thuế, phí và bổ sung điều khoản trước khi trình ký."
        request={() => ({ path: path + '/import' + query({ fileName: file?.name }), body: file })} onDone={done}/>
    </>}
  </Stack>;
}
export function WorkbookForm({ id, kind, done }: { id: string; kind: 'proposal' | 'norm' | 'catalog'; done?: (result: Outcome) => void }) {
  const [file, setFile] = useState<File | null>(null);
  const [signer, setSigner] = useState('');
  const path = '/projects/' + id + '/workbooks/' + kind;
  const preview = useMutation({ mutationFn: (source: File) => previewFile<WorkbookPreview>(path + '/preview' + query({ fileName: source.name }), source) });
  const data = preview.data;
  const errors = data?.errors?.length || data?.items.some(row => row.error);
  const params = new URLSearchParams(query({ fileName: file?.name, previousRevisionId: data?.previousRevisionId, policyRevision: data?.policyRevision }));
  if (signer) params.append('signer', signer);
  return <Stack gap={1.25}>
    <Button component="label" variant="outlined" sx={{ alignSelf: 'flex-start' }}>Chọn tệp XLSX
      <input hidden type="file" accept=".xlsx" aria-label="Tệp XLSX" onChange={event => {
        const picked = event.target.files?.[0] ?? null;
        preview.reset();
        setFile(picked);
      }}/>
    </Button>
    {file && <Typography variant="body2">{file.name}</Typography>}
    <Button disabled={!file || preview.isPending} onClick={() => file && preview.mutate(file)} sx={{ alignSelf: 'flex-start' }}>Xem trước</Button>
    <Pending loading={preview.isPending} error={preview.error}/>
    {data && <>
      <Typography variant="subtitle2">{data.sheet} · {data.items.length} dòng</Typography>
      {data.errors?.map((error, index) => <Alert key={index} severity="warning">
        {error.row ? 'Dòng ' + error.row + ' · ' : ''}{fileErrors[error.code] ?? error.code}
      </Alert>)}
      <Register title="Xem trước workbook" rows={data.items.slice(0, 25)} rowKey={row => String(row.row)} headings={['Dòng', 'Mã hàng', 'ĐVT / tên', 'Khối lượng', 'Lỗi']}
        render={row => [row.row, row.code, row.unit ?? row.name, number(row.quantity), row.error ? fileErrors[row.error] ?? row.error : '']}/>
      {data.items.length > 25 && <Typography variant="caption">Hiện 25 dòng đầu. Kiểm tra lỗi bên trên trước khi ghi.</Typography>}
      {kind === 'catalog' && <Participant project={id} kind="catalog" label="Người duyệt lô mã" value={signer} set={setSigner}/>}
      <CommandForm label={kind === 'catalog' ? 'Trình ký lô mã' : 'Nhập workbook'} disabled={Boolean(errors || kind === 'catalog' && !signer)}
        confirm="Dữ liệu hợp lệ sẽ được ghi vào công trình đang chọn."
        request={() => ({ path: path + '/import?' + params.toString(), body: file })} onDone={done}/>
    </>}
  </Stack>;
}
