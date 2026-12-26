import { useState } from 'react';
import { Alert, Box, Button, Stack, Tab, Tabs, TextField, Typography } from '@mui/material';
import { useSearchParams } from 'react-router-dom';
import { permits, query, useProcurement, type Choice, type Page, type Project } from './api';
import { Documents } from './Documents';
import { EvidenceField } from './forms';
import { DetailDrawer, DetailButton, DecimalField, CommandForm, PageHeader, Pending, Pick, Register, Section, choice, date, number, procLink } from './shared';
import { useProcurementContext } from './Workspace';
import { RequiredProject } from './scope';
import { ImagePreview, isPreviewImage } from '../ImagePreview';

const conditions = [choice('tot', 'Còn tốt, dùng được'), choice('cu', 'Đã qua sử dụng'), choice('hong', 'Hỏng / không dùng được')];
const treatments = [choice('thu-hoi', 'Thu hồi về kho'), choice('thanh-ly', 'Thanh lý'),
  choice('de-lai', 'Để lại công trình / bàn giao CĐT'), choice('tra-ncc', 'Trả lại NCC')];
const labels = { draft: 'Đang kiểm kê', pending: 'Chờ duyệt', approved: 'Đã duyệt', rejected: 'Bị từ chối, cần sửa' };
interface Line { materialId: string; code: string; name: string; unit: string; balance: number; physical: number | null;
  condition: string | null; treatment: string | null; note: string | null; photos: number }
interface Sheet { version: number; state: keyof typeof labels; submittedByMe: boolean; reviewNote: string | null;
  submittedAt: string | null; decidedAt: string | null; signatureContentType: string | null; lines: Line[] }
interface StocktakeProject { id: string; code: string; name: string; state: keyof typeof labels | null;
  counted: number; recovery: number; disposal: number }

export function StocktakeProjects() {
  const { company, unit, projectType, projects, recentProjects, chooseProject } = useProcurementContext();
  const [params] = useSearchParams();
  const list = useProcurement<StocktakeProject[]>('/stocktake-register' + query({ companyId: company, unitId: unit, projectType }));
  return <Stack gap={2}>
    <PageHeader title="Kiểm kê kho"/>
    <RequiredProject projects={projects.filter(row => ['inventory.read', 'inspection.write', 'inspection.approve']
      .some(action => permits(row, action, true)))} recent={recentProjects} choose={chooseProject}
      description="Mỗi phiếu kiểm kê thuộc một công trình. Chọn dự án để xem hoặc cập nhật phiếu."/>
    <Section title="Kiểm kê kho cuối dự án · tất cả dự án">
      <Pending loading={list.isPending} error={list.error} retry={() => { void list.refetch(); }}/>
      {list.data && <Register title="Kiểm kê kho cuối dự án" rows={list.data} rowKey={row => row.id}
        headings={['Dự án', 'Tình trạng', 'Số mã', 'Thu hồi', 'Thanh lý']}
        render={row => [procLink('/procurement/inventory?' + new URLSearchParams([...params, ['project', row.id]]), row.name + ' · ' + row.code, true),
          row.state ? labels[row.state] : 'Chưa kiểm kê', number(row.counted), number(row.recovery), number(row.disposal)]}/>}
    </Section>
  </Stack>;
}

export default function Stocktake({ project }: { project: Project }) {
  const root = '/projects/' + project.id;
  const inspection = useProcurement<Sheet>(root + '/stocktake');
  const write = permits(project, 'inspection.write', true);
  const approve = permits(project, 'inspection.approve', true);
  const [view, setView] = useState('all');
  const [search, setSearch] = useState('');
  const [reason, setReason] = useState('');
  const [signature, setSignature] = useState('');
  const [selected, setSelected] = useState('');
  const [photoTarget, setPhotoTarget] = useState('');
  const [adding, add] = useState(false);
  const [lookUp, setLookUp] = useState('');
  const [extra, setExtra] = useState('');
  const sheet = inspection.data;
  const lines = sheet?.lines ?? [];
  const complete = lines.filter(row => row.physical != null);
  const rows = lines.filter(row => (!search || (row.code + ' ' + row.name).toLocaleLowerCase('vi').includes(search.toLocaleLowerCase('vi')))
    && (view === 'all' || (view === 'todo' ? row.physical == null : row.physical != null && row.physical !== row.balance)));
  const editing = sheet && write && (sheet.state === 'draft' || sheet.state === 'rejected');
  const canAdd = editing && permits(project, 'catalog.read', true);
  const available = useProcurement<Page<Choice & { unit: string }>>(adding && canAdd ? root + '/materials' + query({ search: lookUp, limit: 100 }) : null);
  const candidates = (available.data?.items ?? []).filter(row => !lines.some(line => line.materialId === row.id));
  const outside = candidates.find(row => row.id === extra);
  const entry = lines.find(row => row.materialId === selected) ?? (outside && {
    materialId: outside.id, code: outside.code ?? '', name: outside.name, unit: outside.unit, balance: 0,
    physical: null, condition: null, treatment: null, note: null, photos: 0,
  });
  const photo = lines.find(row => row.materialId === photoTarget);
  const canOpenPhotos = permits(project, 'attachment.read', true) || (editing && permits(project, 'attachment.write', true));
  const request = (action: string, data: object = {}) => ({ path: root + '/stocktake/' + action, body: { expectedVersion: sheet?.version, ...data } });
  const cells = (line: Line) => [line.code, line.name, line.unit, number(line.balance), number(line.physical), number(line.physical == null ? null : line.physical - line.balance),
    conditions.find(item => item.id === line.condition)?.name, treatments.find(item => item.id === line.treatment)?.name, line.note];
  const headings = ['Mã hàng', 'Nội dung', 'ĐVT', 'Hệ thống tính', 'SL thực tế', 'Chênh lệch', 'Tình trạng', 'Đề xuất xử lý', 'Ghi chú'];
  const countTreatment = (...values: string[]) => complete.filter(row => (row.physical ?? 0) > 0 && row.treatment && values.includes(row.treatment)).length;
  return <Stack gap={2}>
    <PageHeader title="Kiểm kê kho" actions={canAdd &&
      <Button variant="contained" onClick={() => { add(true); setExtra(''); setSelected(''); }}>
        Thêm vật tư ngoài danh sách kiểm kê
      </Button>}>{project.name}</PageHeader>
    <Pending loading={inspection.isPending} error={inspection.error} retry={() => { void inspection.refetch(); }}/>
    {sheet && <Section title="Kiểm kê kho cuối dự án">
      <Typography>{project.code} · {project.name} · {labels[sheet.state]}</Typography>
      {sheet.submittedAt && <Typography variant="body2">Trình {date(sheet.submittedAt)}</Typography>}
      {sheet.decidedAt && <Typography variant="body2">{labels[sheet.state]} {date(sheet.decidedAt)}</Typography>}
      {sheet.signatureContentType && (isPreviewImage(sheet.signatureContentType)
        ? <ImagePreview alt="Chữ ký duyệt kiểm kê" src={'/api/procurement' + root + '/stocktake/signature' + query({ version: sheet.version })}/>
        : <Button component="a" href={'/api/procurement' + root + '/stocktake/signature'} sx={{ alignSelf: 'flex-start' }}>Tải chứng từ chữ ký</Button>)}
      {sheet.reviewNote && <Alert severity="info">Lý do từ chối: {sheet.reviewNote}</Alert>}
      <Stack direction="row" flexWrap="wrap" gap={2}>
        <Typography>Đã kiểm {complete.length}/{lines.length}</Typography>
        <Typography>Chênh lệch {complete.filter(row => row.physical !== row.balance).length}</Typography>
        <Typography>Thu hồi về kho {countTreatment('thu-hoi')}</Typography>
        <Typography>Đề xuất thanh lý {countTreatment('thanh-ly')}</Typography>
        <Typography>Để lại / trả NCC {countTreatment('de-lai', 'tra-ncc')}</Typography>
      </Stack>
    </Section>}
    {sheet && <Box className="no-print"><Section title="Danh sách kiểm kê">
      <Tabs value={view} onChange={(_, value: string) => setView(value)} aria-label="Danh sách kiểm kê" variant="scrollable">
        <Tab value="all" label="Tất cả"/><Tab value="todo" label="Chưa kiểm xong"/><Tab value="diff" label="Lệch so với hệ thống"/>
      </Tabs>
      <TextField size="small" type="search" label="Tìm mã, tên vật tư" value={search} onChange={event => setSearch(event.target.value)}/>
      {lines.length ? <Register sticky title="Danh sách kiểm kê" rows={rows} rowKey={row => row.materialId}
        headings={[...headings, 'Ảnh', '']}
        render={row => [...cells(row), canOpenPhotos ? <DetailButton key="photos" rowAction={!editing} onClick={() => setPhotoTarget(row.materialId)}>
          {row.photos ? `Ảnh (${row.photos})` : 'Ảnh kiểm kê'}</DetailButton> : row.photos,
          editing ? <DetailButton key="edit" onClick={() => setSelected(row.materialId)}>
            {row.physical != null ? 'Sửa kiểm kê' : 'Nhập số thực tế'}</DetailButton> : null]}/>
        : <Alert severity="info">Chưa có vật tư nào tại công trình. Vật tư đã giao và vật tư ghi ở tab Vật tư công trình sẽ hiện ở đây.</Alert>}
      <DetailDrawer open={Boolean(editing && (entry || adding))} close={() => { setSelected(''); setExtra(''); add(false); }}
        title={adding ? 'Bổ sung vào biên bản kiểm kê' : entry?.name ?? 'Nhập số thực tế'} subtitle={entry?.code}>
        {adding && canAdd && <>
          <TextField size="small" label="Tìm trong danh mục dự án" value={lookUp} onChange={event => { setLookUp(event.target.value); setExtra(''); }}/>
          <Pending loading={available.isPending} error={available.error}/>
          <Pick label="Mã chưa có trong biên bản" value={extra} set={setExtra} choices={candidates}/>
          <Typography variant="body2">Số thực tế chỉ ghi vào biên bản. Hệ thống đối chiếu tồn kho khi lưu.</Typography>
        </>}
        {editing && entry && <Entry key={entry.materialId + ':' + sheet.version} root={root} line={entry}
          version={sheet.version} close={() => { setSelected(''); setExtra(''); add(false); }}/>}
      </DetailDrawer>
      <DetailDrawer open={Boolean(photo && canOpenPhotos)} close={() => setPhotoTarget('')} title="Ảnh kiểm kê" subtitle={photo?.name}>
        {photo && canOpenPhotos && <Documents key={photo.materialId} project={project.id} kind="stocktake" targetId={photo.materialId} readOnly={!editing}/>}
      </DetailDrawer>
      <Stack direction={{ xs: 'column', sm: 'row' }} gap={2} flexWrap="wrap" className="no-print">
        {editing && <CommandForm label="Gửi duyệt kiểm kê" disabled={!lines.length || complete.length < lines.length
          || lines.some(row => (row.physical ?? 0) > 0 && row.photos < 1)}
          confirm="Gửi biên bản kiểm kê để duyệt." request={() => request('submit')}/>}
        {editing && <Typography variant="body2">Cần đủ số lượng, tình trạng, đề xuất xử lý cho mọi mã và ít nhất 1 ảnh cho mã còn số lượng.</Typography>}
        {sheet.state === 'pending' && sheet.submittedByMe && write && <CommandForm label="Rút lại để sửa" confirm="Chuyển biên bản về trạng thái đang kiểm kê."
          request={() => request('return', { confirm: true })}/>}
        {sheet.state === 'pending' && approve && !sheet.submittedByMe && <>
          <CommandForm label="Duyệt và ký" disabled={!signature || !permits(project, 'signature.write', true)} confirm="Duyệt biên bản kiểm kê."
            request={() => request('decision', { approve: true, signatureId: signature })}>
            {permits(project, 'signature.write', true) &&
              <EvidenceField project={project.id} kind="signature" label="Chữ ký của tôi" value={signature} set={setSignature}/>}
          </CommandForm>
          <CommandForm label="Từ chối" disabled={!reason.trim()} request={() => request('decision', { approve: false, reason })}>
            <TextField size="small" label="Lý do từ chối" value={reason} onChange={event => setReason(event.target.value)}/>
          </CommandForm>
        </>}
        {sheet.state === 'approved' && <Button onClick={() => window.print()}>Xem / in biên bản kiểm kê</Button>}
        {sheet.state === 'approved' && approve && <CommandForm label="Mở lại để kiểm kê lại" confirm="Mở lại biên bản đã duyệt để kiểm kê lại."
          request={() => request('return', { confirm: true })}/>}
      </Stack>
    </Section></Box>}
    {sheet?.state === 'approved' && <Box sx={{ display: 'none', displayPrint: 'block' }}>
      <Register title="Biên bản kiểm kê" rows={lines} rowKey={row => row.materialId} headings={headings} render={cells}/>
    </Box>}
  </Stack>;
}

function Entry({ root, line, version, close }: { root: string; line: Line; version: number; close: () => void }) {
  const [quantity, setQuantity] = useState(line.physical?.toString() ?? '');
  const [condition, setCondition] = useState(line.condition ?? '');
  const [treatment, setTreatment] = useState(line.treatment ?? '');
  const [note, setNote] = useState(line.note ?? '');
  return <CommandForm label="Lưu kiểm kê" disabled={quantity === '' || Number(quantity) < 0 || !condition || !treatment}
    request={() => ({ path: root + '/stocktake/lines/' + line.materialId, method: 'PUT',
      body: { expectedVersion: version, physical: Number(quantity), condition, treatment, note } })} onDone={close}>
    <DecimalField label="Số lượng thực tế" size="small" value={quantity} change={value => setQuantity(value)}
      min={0}/>
    <Button type="button" variant="outlined" disabled={line.balance < 0} onClick={() => setQuantity(String(line.balance))}>
      Điền theo số hệ thống ({number(line.balance)})
    </Button>
    <Pick label="Tình trạng" value={condition} set={setCondition} choices={conditions}/>
    <Pick label="Đề xuất xử lý" value={treatment} set={setTreatment} choices={treatments}/>
    <TextField label="Ghi chú" size="small" value={note} onChange={event => setNote(event.target.value)}/>
  </CommandForm>;
}
