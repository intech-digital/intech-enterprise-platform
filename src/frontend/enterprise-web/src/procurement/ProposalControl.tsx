import { useState } from 'react';
import { Box, Button, Checkbox, Chip, Stack, TextField, Tooltip, Typography } from '@mui/material';
import { query, type Project } from './api';
import { opensOrders } from './orderModel';
import type { ProposalDetail, ProposalLine } from './Proposals';
import { CommandForm, Pick, Register, Section, choice, date, money, number, procLink, statusLabel } from './shared';

const labels = {
  all: 'Tất cả', late: 'Trễ / nguy cơ', commitment: 'Chậm cam kết GS', price: 'Vượt giá ĐM',
  quantity: 'Vượt KL', outside: 'Ngoài ĐM', quote: 'Chưa chọn NCC', open: 'Chưa giao', documents: 'Thiếu chứng từ',
};
type Filter = keyof typeof labels;
type LineControl = NonNullable<ProposalDetail['control']>[number];
const schedule = ['requestedOn', 'orderedOn', 'committedOn', 'promisedOn'] as const;
const documents = ['quoteStamped', 'invoiceReceived'] as const;
const paperKeys = [['quoteStamped', 'quotation', 'quotation'], ['invoiceReceived', 'invoice', 'invoice'], ['handover', 'handover', 'delivery_note']] as const;
const documentFields = [...documents, 'handover'];
const fields: Record<string, string> = {
  requestedOn: 'Ngày giao yêu cầu', orderedOn: 'Ngày đặt hàng', committedOn: 'Ngày cam kết với giám sát',
  promisedOn: 'Ngày NCC hẹn giao', deliveredOn: 'Ngày giao thực tế',
  quoteStamped: 'Báo giá có dấu', invoiceReceived: 'Hóa đơn', handover: 'Biên bản bàn giao',
};
const quoteBlocks: Record<string, string> = {
  cancelled: 'Dòng đã hủy',
  invalid_material: 'Thiếu liên kết vật tư hoặc số lượng',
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
  const has = (kind: 'quotation' | 'invoice' | 'handover', ticked: boolean | null) => ticked || data.orderPapers?.[kind].includes(line.id);
  if (data.mayReadDocuments && ((control?.hasSelection || line.orderedOn || line.deliveredOn) && !has('quotation', line.quoteStamped)
    || line.deliveredOn && (!has('invoice', line.invoiceReceived) || !has('handover', line.handover))
    || data.orderPapers?.others.includes(line.id))) flags.push('documents');
  return flags;
}

export default function ProposalControl({ id, data, project, current, createQuote }: {
  id: string; data: ProposalDetail; project: Project; current: boolean; createQuote: (lines: string[]) => void;
}) {
  const [filter, setFilter] = useState<Filter>('all');
  const [selected, select] = useState<string[]>([]);
  const [expanded, expand] = useState(false);
  const [bulkOpen, showBulk] = useState(false);
  const lookup = new Map(data.control?.map(row => [row.id, row]));
  const isLegacy = Boolean(data.revision.legacyState);
  const day = data.businessDate ?? new Date().toISOString().slice(0, 10);
  // Papers of a line on a supplier order are ticked in the checklist of that order.
  const ordered = new Set(opensOrders(project) ? data.orderPapers?.ordered : []);
  const rows = data.lines.map(line => {
    const control = lookup.get(line.id);
    const byLine = control?.mayTrack && data.mayUpdateDocuments && !ordered.has(line.id);
    const editable = current && data.state === 'approved' && !line.cancelled;
    // Invoices and stamped quotations often arrive after the goods.
    const allowed: string[] = editable && line.received ? byLine ? [...documents] : [] : editable ? [
      ...(data.mayTrack ? (control?.mayTrack ? schedule : !isLegacy ? schedule.filter(field => field === 'requestedOn' || field === 'committedOn') : []) : []),
      ...(control?.mayTrack && data.mayDeliver && !line.receivedQuantity ? ['deliveredOn'] : []),
      ...(byLine ? line.deliveredOn ? documents : ['quoteStamped'] : []),
      ...(control?.mayTrack && data.mayHandover && line.deliveredOn ? ['handover'] : []),
    ] : [];
    return { line, control, allowed, checked: selected.includes(line.id), flags: warnings(line, control, day, data) };
  });
  const visible = rows.filter(row => filter === 'all' || row.flags.includes(filter));
  const selectable = (row: typeof rows[number]) => current && (row.control?.mayQuote || row.allowed.length > 0);
  const picking = rows.some(selectable);
  const checked = rows.filter(row => row.checked && selectable(row));
  const bulkFields = Object.keys(fields).filter(field => checked.length > 0 && checked.every(row => row.allowed.includes(field)));
  const eligible = rows.filter(row => current && row.control?.mayQuote);
  const unavailable = !current ? 'Đang xem phiên bản cũ.' : data.state !== 'approved' ? 'Đề xuất cần được duyệt trước khi lập bảng so sánh.'
    : !data.mayDraftEvaluation ? 'Bạn chưa có quyền lập bảng so sánh cho đề xuất này.'
    : !eligible.length ? 'Các dòng đã hủy hoặc cần đối soát vật tư.' : null;
  const selectionBlocked = checked.some(row => !row.control?.mayQuote);
  const repeated = checked.filter(row => row.control?.comparisons?.length).length;
  const hasAssessment = rows.some(row => row.control?.supplier || row.control?.unitPrice != null);
  const filters = (Object.keys(labels) as Filter[]).map(key => ({
    key, count: key === 'all' ? rows.length : rows.filter(row => row.flags.includes(key)).length,
  })).filter(item => item.key === 'all' || item.key === filter || item.count > 0);
  function supplier(line: LineControl | undefined) {
    return line?.evaluationRevisionId ? procLink('/procurement/proposals/' + id + query({
      project: project.id, view: 'control', tab: 'quote', revision: data.revision.id, evaluationRevision: line.evaluationRevisionId,
    }), line.supplier ?? 'Mở bảng giá') : null;
  }
  return <Section title="Kiểm soát vật tư">
    <Stack className="no-print" direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" alignItems={{ sm: 'center' }} gap={1}>
      <Stack direction="row" gap={.75} flexWrap="wrap" aria-label="Lọc dòng vật tư">
        {filters.map(({ key, count }) => <Chip key={key} size="small" variant={filter === key ? 'filled' : 'outlined'}
          label={labels[key] + ' (' + count + ')'} color={filter === key ? 'primary' : 'default'}
          aria-pressed={filter === key} onClick={() => setFilter(key)}/>)}
      </Stack>
      <Button size="small" sx={{ alignSelf: 'start', flexShrink: 0 }} onClick={() => expand(value => !value)} aria-expanded={expanded}>
        {expanded ? 'Thu gọn cột' : 'Xem thêm cột'}
      </Button>
    </Stack>
    <Stack className="no-print" gap={1} sx={{ p: 1, borderRadius: 1, bgcolor: 'action.hover' }}>
      <Stack direction="row" gap={1} flexWrap="wrap" alignItems="center">
        <Button size="small" variant="contained" disabled={!checked.length || selectionBlocked}
          onClick={() => createQuote(checked.map(row => row.line.id))}>Tạo bảng so sánh NCC từ dòng đã chọn</Button>
        {picking && <>
          <Button size="small" disabled={!visible.some(selectable)} onClick={() =>
            select(previous => [...new Set([...previous, ...visible.filter(selectable).map(row => row.line.id)])])}>Tích tất cả đang lọc</Button>
          <Button size="small" disabled={!checked.length} onClick={() => select([])}>Bỏ chọn</Button>
          <Typography variant="body2" color="text.secondary" role="status">Đã chọn {checked.length} dòng</Typography>
          {bulkFields.length > 0 && <Button size="small" onClick={() => showBulk(value => !value)} aria-expanded={bulkOpen}>
            Cập nhật tiến độ
          </Button>}
        </>}
      </Stack>
      {(unavailable || selectionBlocked) && <Typography variant="body2" color="text.secondary" role="status">
        {unavailable ?? 'Bỏ chọn các dòng chỉ được cập nhật tiến độ trước khi lập bảng so sánh.'}
      </Typography>}
      {repeated > 0 && !selectionBlocked && <Typography variant="body2" color="warning.dark" role="status">
        {repeated} dòng đã có bảng giá. Có thể lập thêm để so sánh hoặc mua phần số lượng còn lại.
      </Typography>}
      {bulkOpen && bulkFields.length > 0 && <BulkUpdate key={bulkFields.join(',')} id={id} data={data} fieldsAllowed={bulkFields}
        lines={checked.map(row => row.line)} done={() => { select([]); showBulk(false); }}/>}
    </Stack>
    <Register sticky compact stickyFirst={picking} title="Tiến độ mua hàng theo dòng" rows={visible} rowKey={row => row.line.id}
      headings={[...(picking ? ['Chọn'] : []), 'Vật tư', 'Số lượng', 'Ngày cần', 'Tình trạng',
        ...(hasAssessment ? ['NCC đã duyệt / Giá mua'] : []),
        ...(expanded ? ['ĐM / Lũy kế', 'Giá ĐM', 'Thành tiền', 'Chênh lệch', 'Ngày đặt', 'Cam kết GS', 'NCC hẹn', 'Chứng từ'] : [])]}
      render={({ line, control, checked, flags, allowed }) => {
        const quantity = control?.quantity ?? line.requestedQuantity;
        const unitPrice = control?.unitPrice;
        const difference = unitPrice == null || control?.normPrice == null ? null : (unitPrice - control.normPrice) * quantity;
        const papers = data.orderPapers;
        const evidence = paperKeys.filter(([field, settled, kind]) => line[field] === true || papers?.[settled].includes(line.id) && !papers.skipped[kind].includes(line.id))
          .map(([field]) => fields[field]).join(', ');
        return [
          ...(picking ? [<Tooltip key="select" title={control?.quoteBlock ? quoteBlocks[control.quoteBlock] ?? '' : ''}>
            <Box component="span">
              <Checkbox size="small" checked={checked} disabled={!control?.mayQuote && !allowed.length}
                slotProps={{ input: { 'aria-label': 'Chọn ' + line.description } }}
                onChange={event => select(previous => event.target.checked ? [...previous, line.id] : previous.filter(item => item !== line.id))}/>
            </Box>
          </Tooltip>] : []),
          <Stack key="material" sx={{ minWidth: 120, overflowWrap: 'anywhere' }}>
            <Typography variant="body2" fontWeight={650}>{line.description}</Typography>
            {line.code && <Typography variant="caption" color="text.secondary">{line.code}</Typography>}
            {!!control?.comparisons?.length && <Box component="details" sx={{ '& summary': { cursor: 'pointer', color: 'text.secondary', fontSize: '.75rem' } }}>
              <summary>{control.comparisons.length} bảng so sánh</summary>
              <Stack gap={.5} sx={{ pt: .5 }}>
                {control.comparisons.map((entry, i) => {
                  const label = (entry.name ?? 'Bảng ' + (i + 1)) + ' · ' + statusLabel(entry.state);
                  return <Typography variant="caption" key={entry.id}>{entry.mayOpen ? procLink('/procurement/proposals/' + id + query({
                    project: project.id, view: 'control', tab: 'quote', revision: data.revision.id, evaluation: entry.id, evaluationRevision: entry.revisionId,
                  }), label, true) : label}</Typography>;
                })}
              </Stack>
            </Box>}
          </Stack>,
          <Box key="qty" sx={{ whiteSpace: 'nowrap' }}>{number(quantity)} {line.unitSnapshot}</Box>,
          date(line.requestedOn ?? line.requiredOn),
          <Stack key="status" gap={.25} alignItems="start">
            <Typography variant="body2">{line.cancelled ? 'Đã hủy' : line.received ? 'Đã nhận' : line.receivedQuantity ? 'Đã nhận một phần' : line.deliveredOn ? 'Đã giao'
              : line.orderedOn ? 'Đã đặt' : control?.hasSelection ? 'Chờ đặt' : 'Chờ mua'}
              {line.deliveredOn && ' · ' + date(line.deliveredOn)}</Typography>
            <Stack direction="row" gap={.5} flexWrap="wrap">
            {flags.filter(flag => flag !== 'open' && flag !== 'quote').map(flag =>
              <Chip key={flag} size="small" color="warning" variant="outlined" label={labels[flag]}/>)}
            </Stack>
          </Stack>,
          ...(hasAssessment ? [<Stack key="supplier" sx={{ overflowWrap: 'anywhere' }}>
            {supplier(control) ?? control?.supplier ?? '—'}
            {unitPrice != null && <Typography variant="caption" color="text.secondary">{money(unitPrice)}</Typography>}
          </Stack>] : []),
          ...(expanded ? [
            number(line.normQuantity) + ' / ' + number((line.priorQuantity ?? 0) + quantity), money(control?.normPrice),
            money(unitPrice == null ? null : unitPrice * quantity), money(difference),
            date(line.orderedOn), date(line.committedOn), date(line.promisedOn), evidence || '—',
          ] : []),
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
  const isDocument = documentFields.includes(field);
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
