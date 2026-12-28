import { useState } from 'react';
import { Button, Checkbox, Chip, Stack, TextField, Typography } from '@mui/material';
import { query, type Project } from './api';
import type { ProposalDetail, ProposalLine } from './Proposals';
import { CommandForm, Pick, Register, Section, choice, date, money, number, procLink } from './shared';

const labels = {
  all: 'Tất cả', late: 'Trễ / nguy cơ', commitment: 'Chậm cam kết GS', price: 'Vượt giá ĐM',
  quantity: 'Vượt KL', outside: 'Ngoài ĐM', quote: 'Chưa chọn NCC', open: 'Chưa giao', documents: 'Thiếu chứng từ',
};
type Filter = keyof typeof labels;
type LineControl = NonNullable<ProposalDetail['control']>[number];
const schedule = ['requestedOn', 'orderedOn', 'committedOn', 'promisedOn'] as const;
const documents = ['quoteStamped', 'invoiceReceived', 'handover'] as const;
const fields: Record<string, string> = {
  requestedOn: 'Ngày giao yêu cầu', orderedOn: 'Ngày đặt hàng', committedOn: 'Ngày cam kết với giám sát',
  promisedOn: 'Ngày NCC hẹn giao', deliveredOn: 'Ngày giao thực tế',
  quoteStamped: 'Báo giá có dấu', invoiceReceived: 'Hóa đơn', handover: 'Biên bản bàn giao',
};

function warnings(line: ProposalLine, control: LineControl | undefined, day: string, data: ProposalDetail): Filter[] {
  if (line.cancelled) return [];
  const flags: Filter[] = [];
  const needed = line.requestedOn ?? line.requiredOn;
  const expected = line.deliveredOn ?? day;
  const near = new Date(Date.parse(day) + 3 * 86_400_000).toISOString().slice(0, 10);
  if (needed && (expected > needed || !line.deliveredOn && (
    Boolean(line.promisedOn && line.promisedOn > needed) || !line.orderedOn && needed <= near))) flags.push('late');
  if (line.committedOn && (line.deliveredOn ?? line.promisedOn ?? day) > line.committedOn) flags.push('commitment');
  if (control?.normPrice != null && control.unitPrice != null && control.unitPrice > control.normPrice) flags.push('price');
  if (data.hasNorm && line.normQuantity === 0) flags.push('outside');
  if (line.normQuantity != null && line.normQuantity > 0
    && (line.priorQuantity ?? 0) + (control?.quantity ?? line.requestedQuantity) > line.normQuantity) flags.push('quantity');
  if (data.mayReadEvaluation && !control?.hasSelection) flags.push('quote');
  if (!line.deliveredOn) flags.push('open');
  if (data.mayReadDocuments && ((control?.hasSelection || line.orderedOn || line.deliveredOn) && !line.quoteStamped
    || line.deliveredOn && (!line.invoiceReceived || !line.handover))) flags.push('documents');
  return flags;
}

export default function ProposalControl({ id, data, project, current, createQuote }: {
  id: string; data: ProposalDetail; project: Project; current: boolean; createQuote: (lines: string[]) => void;
}) {
  const [filter, setFilter] = useState<Filter>('all');
  const [selected, select] = useState<string[]>([]);
  const lookup = new Map(data.control?.map(row => [row.id, row]));
  const isLegacy = Boolean(data.revision.legacyState);
  const day = data.businessDate ?? new Date().toISOString().slice(0, 10);
  const rows = data.lines.map(line => {
    const control = lookup.get(line.id);
    const editable = current && data.state === 'approved' && !line.received && !line.cancelled;
    const allowed = editable ? [
      ...(data.mayTrack ? (control?.mayTrack ? schedule : !isLegacy ? schedule.filter(field => field === 'requestedOn' || field === 'committedOn') : []) : []),
      ...(control?.mayTrack && data.mayDeliver ? ['deliveredOn'] : []),
      ...(control?.mayTrack && data.mayUpdateDocuments ? line.deliveredOn ? documents : ['quoteStamped'] : []),
    ] : [];
    return { line, control, allowed, checked: selected.includes(line.id), flags: warnings(line, control, day, data) };
  });
  const visible = rows.filter(row => filter === 'all' || row.flags.includes(filter));
  const selectable = (row: typeof rows[number]) => current && (row.control?.mayQuote || row.allowed.length > 0);
  const picking = rows.some(selectable);
  const checked = rows.filter(row => row.checked && selectable(row));
  const bulkFields = Object.keys(fields).filter(field => checked.length > 0 && checked.every(row => row.allowed.includes(field)));
  const showQuote = current && rows.some(row => row.control?.mayQuote);
  return <Section title="Kiểm soát vật tư">
    <Stack className="no-print" direction="row" gap={.75} flexWrap="wrap" aria-label="Lọc dòng vật tư">
      {(Object.keys(labels) as Filter[]).filter(key => key !== 'quote' || data.mayReadEvaluation).map(key => <Chip key={key}
        label={labels[key] + ' (' + (key === 'all' ? rows.length : rows.filter(row => row.flags.includes(key)).length) + ')'}
        color={filter === key ? 'primary' : 'default'} aria-pressed={filter === key} onClick={() => setFilter(key)}/>)}
    </Stack>
    {picking && <Stack className="no-print" gap={1}>
      <Stack direction="row" gap={1} flexWrap="wrap" alignItems="center">
        <Typography variant="body2" role="status">Đã chọn {checked.length} dòng</Typography>
        <Button size="small" variant="outlined" disabled={!visible.some(selectable)} onClick={() =>
          select(previous => [...new Set([...previous, ...visible.filter(selectable).map(row => row.line.id)])])}>Tích tất cả đang lọc</Button>
        <Button size="small" variant="outlined" disabled={!checked.length} onClick={() => select([])}>Bỏ chọn</Button>
        {showQuote && <Button size="small" variant="contained" disabled={!checked.length || checked.some(row => !row.control?.mayQuote)}
          onClick={() => createQuote(checked.map(row => row.line.id))}>Tạo bảng so sánh NCC từ dòng đã chọn</Button>}
      </Stack>
      {bulkFields.length > 0 && <BulkUpdate key={bulkFields.join(',')} id={id} data={data} fieldsAllowed={bulkFields}
        lines={checked.map(row => row.line)} done={() => select([])}/>}
    </Stack>}
    <Register sticky title="Tiến độ mua hàng theo dòng" rows={visible} rowKey={row => row.line.id}
      headings={[...(picking ? ['Chọn'] : []), 'Mã vật tư', 'Nội dung', 'Lượng', 'ĐVT', 'ĐM / Lũy kế', 'Giá ĐM', 'NCC đã duyệt',
        'Giá NCC', 'Thành tiền', 'Chênh lệch', 'Ngày YC', 'Ngày đặt', 'Cam kết GS', 'NCC hẹn', 'Ngày giao', 'Chứng từ', 'Tình trạng']}
      render={({ line, control, checked, flags, allowed }) => {
        const quantity = control?.quantity ?? line.requestedQuantity;
        const unitPrice = control?.unitPrice;
        const difference = unitPrice == null || control?.normPrice == null ? null : (unitPrice - control.normPrice) * quantity;
        const evidence = documents.filter(field => line[field] === true).map(field => fields[field]).join(', ');
        return [
          ...(picking ? [<Checkbox key="select" size="small" checked={checked} disabled={!control?.mayQuote && !allowed.length}
            slotProps={{ input: { 'aria-label': 'Chọn ' + line.description } }}
            onChange={event => select(previous => event.target.checked ? [...previous, line.id] : previous.filter(item => item !== line.id))}/>] : []),
          line.code, line.description, number(quantity), line.unitSnapshot,
          number(line.normQuantity) + ' / ' + number((line.priorQuantity ?? 0) + quantity), money(control?.normPrice),
          control?.evaluationRevisionId ? procLink('/procurement/proposals/' + id + query({
            project: project.id, view: 'control', tab: 'quote', revision: data.revision.id, evaluationRevision: control.evaluationRevisionId,
          }), control.supplier ?? 'Mở bảng giá') : '—',
          money(unitPrice), money(unitPrice == null ? null : unitPrice * quantity), money(difference),
          date(line.requestedOn ?? line.requiredOn), date(line.orderedOn), date(line.committedOn), date(line.promisedOn), date(line.deliveredOn),
          evidence || '—',
          <Stack key="status" gap={.5} alignItems="start">
            <Typography variant="body2">{line.cancelled ? 'Đã hủy' : line.received ? 'Đã nhận' : line.deliveredOn ? 'Đã giao'
              : line.orderedOn ? 'Đã đặt' : control?.hasSelection ? 'Chờ đặt' : 'Chờ mua'}</Typography>
            {flags.filter(flag => flag !== 'open' && flag !== 'quote').map(flag =>
              <Chip key={flag} size="small" color="warning" variant="outlined" label={labels[flag]}/>)}
          </Stack>,
        ];
      }}/>
  </Section>;
}

function BulkUpdate({ id, data, lines, fieldsAllowed, done }: {
  id: string; data: ProposalDetail; lines: ProposalLine[]; fieldsAllowed: string[]; done: () => void;
}) {
  const [field, setField] = useState(fieldsAllowed[0]);
  const [day, setDay] = useState('');
  const [flag, setFlag] = useState('true');
  const isDocument = documents.some(item => item === field);
  return <CommandForm label="Áp dụng cho dòng đã chọn" inline disabled={field === 'deliveredOn' && !day} confirm="Áp dụng cập nhật cho các dòng đã chọn?"
    onDone={done} request={() => ({ path: '/proposals/' + id + '/lines/bulk-tracking', method: 'PUT', body: {
      revisionId: data.revision.id, field, date: isDocument ? null : day || null, flag: isDocument ? flag === 'true' : null,
      lines: lines.map(line => ({ id: line.id, expectedVersion: line.trackingVersion ?? 0 })),
    } })}>
    <Pick label="Trường cập nhật hàng loạt" value={field} set={setField} choices={fieldsAllowed.map(key => choice(key, fields[key]))}/>
    {isDocument ? <Pick label="Tình trạng" value={flag} set={setFlag} choices={[choice('true', 'Đã có'), choice('false', 'Chưa có')]}/>
      : <TextField size="small" label={fields[field]} type="date" value={day} slotProps={{ inputLabel: { shrink: true } }}
        onChange={event => setDay(event.target.value)}/>}
  </CommandForm>;
}
