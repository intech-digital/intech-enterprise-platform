import { useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Alert, Box, Button, Dialog, DialogActions, DialogContent, DialogTitle, Link, Stack, Typography } from '@mui/material';
import type { Capabilities, Care, FileMeta, Opportunity, OpportunityDetail, Quote, StorageStatus } from '../contracts';
import { useCatalogs, useSalesQuery, uploadSalesFile } from '../api';
import { CommandForm, DataTable, Panel, QueryState, useCommand, useNames, type FieldSpec } from '../shared';
import { businessDate, money, vietnamToday } from '../money';
import DraftCreateForm from '../DraftCreateForm';
import { ownersForScope } from '../formScope';
import { ImagePreview, isPreviewImage, LocalImagePreview } from '../../ImagePreview';

export function QuoteSection({ detail, capabilities }: { detail: OpportunityDetail; capabilities: Capabilities }) {
  const d = detail.opportunity; const [editing, setEditing] = useState<{ quote: Quote | null; version: number } | null>(null); const [deleting, setDeleting] = useState<{ id: string; version: number } | null>(null); const command = useCommand(() => setDeleting(null));
  const close = () => setEditing(null);
  const quote = editing?.quote;
  const initial = { number: quote?.number || '', date: quote?.date || vietnamToday(), amount: quote?.amount || '0',
    externalLink: quote?.externalLink || '', notes: quote?.notes || '' };
  const specs: FieldSpec[] = [
    { name: 'number', label: 'Số báo giá' },
    { name: 'date', label: 'Ngày báo giá', type: 'date' },
    { name: 'amount', label: 'Giá trị báo giá', type: 'money', required: true },
    { name: 'externalLink', label: 'Liên kết báo giá', helper: 'Liên kết HTTP hoặc HTTPS; không tải nội dung từ link ở máy chủ.' },
    { name: 'notes', label: 'Ghi chú báo giá', type: 'textarea', wide: true },
  ];
  const creating = editing != null && !quote;
  return <Stack gap={2}><Panel title="Các lần báo giá" action={capabilities.canEdit && <Button variant="contained" disabled={creating} onClick={() => setEditing({ quote: null, version: d.version })}>Thêm lần báo giá</Button>}><Typography variant="body2" mb={2}>Báo giá hiện hành: <b>{d.quoteNo || 'Chưa có'}</b> · {money(d.quoteValue)} · {businessDate(d.quoteDate)}</Typography><DataTable rows={detail.quotes} label="Các lần báo giá" columns={[{ label: 'Lần / số báo giá', render: q => <>{q.ordinal} · {q.number || 'Chưa đặt số'}</> }, { label: 'Ngày', render: q => businessDate(q.date) }, { label: 'Giá trị', render: q => money(q.amount), right: true }, { label: 'Ghi chú / liên kết', render: q => <>{q.notes}{q.externalLink && <Link display="block" href={q.externalLink} target="_blank" rel="noopener noreferrer">Mở liên kết báo giá</Link>}</> }, { label: 'Thao tác', render: q => capabilities.canEdit ? <Stack direction="row" flexWrap="wrap"><Button disabled={creating} aria-label={'Sửa báo giá ' + q.ordinal} onClick={() => setEditing({ quote: q, version: d.version })}>Sửa</Button><Button color="error" disabled={creating} aria-label={'Lưu trữ báo giá ' + q.ordinal} onClick={() => { command.reset(); setDeleting({ id: q.id, version: d.version }); }}>Lưu trữ</Button></Stack> : 'Chỉ xem' }]}/></Panel>
    {editing && capabilities.canEdit && <Panel title={quote ? 'Sửa lần báo giá' : 'Lần báo giá mới'}>
      {quote ? <CommandForm key={quote.id} initial={initial} path={'/opportunities/' + d.id + '/quotes/' + quote.id}
        version={editing.version} transform={values => ({ ...values, date: values.date || null })} specs={specs}
        submit="Lưu báo giá" onSaved={close} onClose={close} closeLabel="Đóng biểu mẫu báo giá"/> :
        <DraftCreateForm initial={initial} fields={specs} base={'/opportunities/' + d.id + '/quote-drafts'}
          parentVersion={editing.version} label="báo giá" submit="Lưu báo giá" onSaved={close} onClose={close}/>}
    </Panel>}
    {detail.quotes.map(q => <QuoteFiles key={q.id} opportunity={d} quote={q} writable={capabilities.canEdit}/>)}
    <Dialog open={!!deleting} onClose={() => setDeleting(null)}><DialogTitle>Lưu trữ lần báo giá?</DialogTitle><DialogContent><Typography>Lần báo giá được giữ trong lịch sử. Giá trị tổng hợp có thể thay đổi theo lần còn hiệu lực.</Typography><QueryState error={command.error}/></DialogContent><DialogActions><Button onClick={() => setDeleting(null)}>Hủy</Button><Button color="error" disabled={command.isPending} onClick={() => { if (deleting) command.mutate({ path: `/opportunities/${d.id}/quotes/${deleting.id}`, method: 'DELETE', version: deleting.version }); }}>Xác nhận lưu trữ</Button></DialogActions></Dialog>
  </Stack>;
}
function QuoteFiles({ opportunity: d, quote: q, writable }: { opportunity: Opportunity; quote: Quote; writable: boolean }) {
  const base = `/opportunities/${d.id}/quotes/${q.id}/files`; const query = useSalesQuery<FileMeta[]>(['quote-files', d.id, q.id], base); const status = useSalesQuery<StorageStatus>(['storage-status'], '/storage-status'); const cache = useQueryClient(); const command = useCommand(); const [file, setFile] = useState<File | null>(null);
  const upload = useMutation({ mutationFn: () => { if (!file) throw new Error('Chọn tệp trước khi tải.'); return uploadSalesFile(base, file, d.version); }, onSuccess: async () => { setFile(null); await cache.invalidateQueries({ queryKey: ['sales'] }); } });
  const content = (id: string) => '/api/sales' + base + '/' + id + '/content';
  return <Panel title={'Tệp đính kèm · lần ' + q.ordinal}>
    <QueryState pending={query.isPending || status.isPending} error={query.error || status.error}/>
    {status.data && !status.data.available && <Alert severity="warning" sx={{ mb: 2 }}>
      Kho tệp chưa sẵn sàng. Bạn vẫn xem được thông tin tệp; tải lên và tải xuống đang tạm khóa.
    </Alert>}
    {query.data && <DataTable rows={query.data} empty="Chưa có tệp đính kèm cho lần báo giá này." columns={[
      { label: 'Tên tệp', render: f => <Stack gap={.75}>{f.name}
        {status.data?.available && f.state === 'Ready' && isPreviewImage(f.contentType) &&
          <ImagePreview compact src={content(f.id) + '?inline=true'} alt={f.name}/>}
      </Stack> },
      { label: 'Trạng thái', render: f => f.state },
      { label: 'Dung lượng', render: f => f.bytes.toLocaleString('vi-VN') + ' byte' },
      { label: 'Thao tác', render: f => <Stack direction="row" flexWrap="wrap">
        {status.data?.available && f.state === 'Ready' && <Button component="a" href={content(f.id)}>Tải xuống</Button>}
        {writable && status.data?.available && <Button color="error" disabled={command.isPending}
          onClick={() => command.mutate({ path: base + '/' + f.id + (f.state === 'Ready' ? '' : '/reconcile'),
            method: f.state === 'Ready' ? 'DELETE' : 'POST', version: d.version })}>
          {f.state === 'Ready' ? 'Lưu trữ tệp' : 'Đối soát tệp lỗi'}
        </Button>}
      </Stack> },
    ]}/>}
    <QueryState error={upload.error || command.error}/>
    {writable && status.data?.available && <Stack mt={2} gap={1}>
      <Box component="label" sx={{ fontSize: 13 }}>Chọn PDF, PNG hoặc JPEG
        <input aria-label={'Tệp cho báo giá ' + q.ordinal} type="file" accept="application/pdf,image/png,image/jpeg"
          onChange={e => setFile(e.target.files?.[0] || null)} style={{ display: 'block', width: '100%', marginTop: 8 }}/>
      </Box>
      <LocalImagePreview file={file} alt="Ảnh báo giá đã chọn"/>
      <Button disabled={!file || upload.isPending} onClick={() => upload.mutate()}>Tải tệp lên</Button>
    </Stack>}
  </Panel>;
}
export function CareSection({ detail, capabilities }: { detail: OpportunityDetail; capabilities: Capabilities }) {
  const d = detail.opportunity; const catalog = useCatalogs(); const names = useNames(); const [editing, setEditing] = useState<{ care: Care | null; version: number } | null>(null);
  const lookup = names.lookup.data;
  const people = lookup ? ownersForScope(lookup, d.companyId, d.businessUnitId) : [];
  const creator = lookup?.currentUser.id;
  const defaultResponsible = people.some(person => person.value === creator) ? creator :
    people.find(person => person.value === d.ownerId)?.value;
  const specs: FieldSpec[] = [{ name: 'date', label: 'Ngày chăm sóc', type: 'date', required: true }, { name: 'type', label: 'Hình thức chăm sóc', type: 'select', required: true, options: catalog.data?.activities.map(s => ({ value: s, label: s })) }, { name: 'responsibleId', label: 'Người thực hiện', type: 'select', required: true, options: people }, { name: 'completed', label: 'Trạng thái hoạt động', type: 'select', required: true, options: [{ value: 'false', label: 'Đang chờ thực hiện' }, { value: 'true', label: 'Đã hoàn thành' }] }, { name: 'content', label: 'Nội dung / kết quả chăm sóc', type: 'textarea', required: true, wide: true }, { name: 'nextAction', label: 'Việc tiếp theo', wide: true }, { name: 'nextDate', label: 'Hạn việc tiếp theo', type: 'date' }];
  const close = () => setEditing(null);
  const care = editing?.care;
  const initial = {
    date: care?.date || vietnamToday(), type: care?.type || catalog.data?.activities[0] || '',
    responsibleId: care?.responsibleId || defaultResponsible || '', content: care?.content || '',
    nextAction: care?.nextAction || '', nextDate: care?.nextDate || '', completed: String(care?.completed || false),
  };
  const creating = editing != null && !care;
  return <Stack gap={2}>
    <Panel title="Việc tiếp theo hiện tại" action={capabilities.canEdit && <Button variant="contained" color="success" disabled={creating || !catalog.data || !names.lookup.data} onClick={() => setEditing({ care: null, version: d.version })}>Thêm chăm sóc</Button>}>
      <Typography>{d.nextAction || 'Chưa có việc tiếp theo'}</Typography>
      <Typography variant="body2" color="text.secondary">Hạn: {businessDate(d.nextDate)}</Typography>
    </Panel>
    {editing && capabilities.canEdit && <Panel title={editing.care ? 'Cập nhật chăm sóc' : 'Hoạt động chăm sóc mới'}>
      {care ? <CommandForm key={care.id} version={editing.version} path={'/opportunities/' + d.id + '/cares/' + care.id}
        initial={initial} specs={specs} transform={values => ({ ...values, completed: values.completed === 'true', nextDate: values.nextDate || null })}
        submit="Lưu chăm sóc" continueInSession onSaved={close} onClose={close}/> :
        <DraftCreateForm initial={initial} fields={specs} base={'/opportunities/' + d.id + '/care-drafts'}
          parentVersion={editing.version} label="chăm sóc" submit="Lưu chăm sóc" onSaved={close} onClose={close}
          normalizeRestored={values => people.some(person => person.value === values.responsibleId)
            ? values : { ...values, responsibleId: defaultResponsible || '' }}/>}
    </Panel>}
    <Panel title="Lịch sử chăm sóc">
      <DataTable rows={detail.cares} label="Các lần chăm sóc" columns={[
        { label: 'Ngày / hình thức', render: row => <><Box component="span" sx={{ whiteSpace: 'nowrap' }}>{businessDate(row.date)}</Box><Typography display="block" variant="caption">{row.type}</Typography></> },
        { label: 'Người thực hiện', render: row => names.person(row.responsibleId) },
        { label: 'Nội dung / việc tiếp theo', render: row => <>{row.content}<Typography display="block" variant="caption" color="text.secondary">{row.nextAction} {businessDate(row.nextDate)}</Typography></> },
        { label: 'Trạng thái', render: row => row.completed ? 'Đã hoàn thành' : 'Đang chờ' },
        { label: 'Thao tác', render: row => !row.completed && capabilities.canEdit ? <Button disabled={creating} aria-label={'Sửa chăm sóc ' + row.ordinal} onClick={() => setEditing({ care: row, version: d.version })}>Cập nhật</Button> : 'Lịch sử chỉ đọc' },
      ]}/>
    </Panel>
  </Stack>;
}
