import { useRef, useState, type PointerEvent } from 'react';
import { Box, Button, Link, Stack, Typography } from '@mui/material';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useSession } from '../session';
import { command, documentBytes, permits, ProcurementError, uploadDocument, useProcurement, useWorkspace } from './api';
import { date, ExportButton, Pending, Register } from './shared';
import { PdfPreview } from '../FilePreview';
import { bytes } from '../ui/format';
import { fileTypes, fitFile, maxFile, PickFiles } from './uploads';
import { ImagePreview, isPreviewImage, LocalImagePreview } from '../ImagePreview';

type Kind = 'proposal' | 'quotation' | 'receipt' | 'inspection' | 'payment' | 'signature' | 'stocktake' | 'order';
interface DocumentRow { id: string; name: string; contentType: string; bytes: number; state: string; version: number; createdAt: string; archivedAt?: string | null; own: boolean; legacyProjectId?: string | null }
interface UploadIntent { file: File; sent: File; reserve: string; transfer: string; id?: string }
const images = ['image/png', 'image/jpeg'];
const allowed = fileTypes;
const prefix = '/api/procurement';

/** `instant` uploads as soon as files are chosen, several at once. */
type DocumentProps = { selected?: (id: string) => void; readOnly?: boolean; instant?: boolean } & (
  { kind: 'signature'; drawSignature?: boolean; project?: never; targetId?: never } |
  { kind: Exclude<Kind, 'signature'>; drawSignature?: never; project: string; targetId?: string }
);

export function Documents({ project, targetId, kind, selected, readOnly, drawSignature, instant }: DocumentProps) {
  const actor = useSession().data?.user.id;
  const workspace = useWorkspace();
  const scope = workspace.data?.projects.find(row => row.id === project);
  const path = kind === 'signature' ? '/my-signatures' : targetId ? '/projects/' + project + '/documents/' + kind + '/' + targetId : null;
  const canWrite = !readOnly && (kind === 'signature' ? Boolean(actor) :
    permits(scope, 'attachment.write') && (kind === 'receipt' || permits(scope, ({ proposal: 'proposal.write', quotation: 'evaluation.write',
      inspection: 'inspection.write', payment: 'payment.write', stocktake: 'inspection.write', order: 'tracking.write' })[kind])));
  const canRead = kind === 'signature' ? canWrite : permits(scope, 'attachment.read');
  const list = useProcurement<DocumentRow[]>(path, canRead && !selected);
  const cache = useQueryClient();
  const intent = useRef<UploadIntent | null>(null);
  const [file, setFile] = useState<File | null>(null);
  const imageOnly = kind === 'signature' || kind === 'stocktake';
  const inputLabel = kind === 'signature' ? 'Ảnh chữ ký' : kind === 'stocktake' ? 'Ảnh kiểm kê' : 'Tệp chứng từ';
  const save = useMutation({
    mutationFn: async (source: File) => {
      if (!path) throw new ProcurementError(404, '');
      if (!(imageOnly ? images : allowed).includes(source.type) || source.size <= 0 || kind === 'signature' && source.size > maxFile)
        throw new ProcurementError(413, 'invalid_document_size');
      if (intent.current?.file !== source) intent.current = { file: source, sent: await fitFile(source), reserve: crypto.randomUUID(), transfer: crypto.randomUUID() };
      const job = intent.current;
      job.id ??= (await command({ path, body: { name: job.sent.name, contentType: job.sent.type, bytes: job.sent.size } }, job.reserve)).id;
      await uploadDocument(path + '/' + job.id + '/content', job.sent, job.transfer);
      return job.id;
    },
    onSuccess: async id => {
      await cache.invalidateQueries({ queryKey: ['procurement'] });
      selected?.(id);
      setFile(null);
      intent.current = null;
    },
  });
  async function choose(files: File[]) {
    save.reset();
    if (!instant) { setFile(files[0]); return; }
    // The first failure stops the rest and stays on screen; files before it are already saved.
    for (const item of files) try { await save.mutateAsync(item); } catch { return; }
  }
  const reuse = useMutation({
    mutationFn: async (row: DocumentRow) => {
      const legacyPath = '/projects/' + row.legacyProjectId + '/documents/signature/' + actor + '/' + row.id + '/content';
      return new File([await documentBytes(legacyPath)], row.name, { type: row.contentType });
    },
    onSuccess: source => { save.reset(); setFile(source); },
  });
  if (!path || (!canWrite && !canRead) || (selected && !canWrite)) return null;
  const recentSignature = drawSignature && list.data?.find(row => row.state === 'Ready' && !row.legacyProjectId);
  return <Stack gap={2}>
    {canWrite && <Stack gap={2}>
      {drawSignature && kind === 'signature' && <Stack direction={{ xs: 'column', md: 'row' }} gap={2.5} alignItems="flex-start">
        <SignaturePad busy={save.isPending} completed={save.isSuccess ? save.variables : undefined} save={image => {
          setFile(null);
          save.mutate(image);
        }}/>
        <Stack gap={.75}>
          <Typography variant="subtitle2">Chữ ký đang dùng</Typography>
          {recentSignature ? <>
            <ImagePreview alt="Chữ ký của tôi" src={prefix + path + '/' + recentSignature.id + '/content?inline=true'}/>
            <Typography variant="caption" color="text.secondary">Ngày tạo {date(recentSignature.createdAt)}</Typography>
          </> : list.isSuccess && <Typography variant="body2" color="text.secondary">Chưa thiết lập chữ ký cho tài khoản.</Typography>}
        </Stack>
      </Stack>}
      <Stack direction="row" gap={1} flexWrap="wrap" alignItems="center">
        {instant && <Typography variant="body2" fontWeight={650} sx={{ mr: 'auto' }}>Tệp đính kèm</Typography>}
        {kind !== 'signature' && <PickFiles camera label="Chụp ảnh bằng máy ảnh" disabled={save.isPending} pick={files => void choose(files)}>Chụp ảnh</PickFiles>}
        <PickFiles label={inputLabel} accept={imageOnly ? images : allowed} multiple={instant} disabled={save.isPending} pick={files => void choose(files)}>
          {instant ? save.isPending ? 'Đang tải tệp…' : 'Tải tệp lên' : 'Chọn ' + inputLabel.toLocaleLowerCase('vi')}</PickFiles>
      </Stack>
      <LocalImagePreview file={file} alt={inputLabel + ' đã chọn'}/>
      {file && <Stack direction="row" gap={1} flexWrap="wrap" alignItems="center">
        <Typography variant="body2">{file.name}</Typography>
        <Button type="button" variant="contained" disabled={save.isPending} onClick={() => save.mutate(file)}>{save.isPending ? 'Đang kiểm tra tệp…' : 'Tải tệp lên'}</Button>
      </Stack>}
      <Pending error={save.error}/>
      <Pending error={reuse.error}/>
      {save.isSuccess && !instant && <Typography role="status" variant="body2">Tệp đã sẵn sàng.</Typography>}
    </Stack>}
    {canRead && !selected && <>
      <Pending loading={list.isPending} error={list.error}/>
      {instant && Boolean(list.data?.length) && <Box component="ul" aria-label="Tệp đã tải" sx={{ m: 0, p: 0, listStyle: 'none', border: 1, borderColor: 'divider', borderRadius: 1.5, bgcolor: 'background.paper' }}>
        {list.data!.map(row => <Stack component="li" key={row.id} direction="row" gap={1.5} alignItems="center" flexWrap="wrap" sx={{ px: 1.5, py: .75, '&:not(:first-of-type)': { borderTop: 1, borderColor: 'divider' } }}>
          {row.state === 'Ready' && isPreviewImage(row.contentType) && <ImagePreview compact alt={row.name} src={prefix + path + '/' + row.id + '/content?inline=true'}/>}
          <Box sx={{ flex: '1 1 160px', minWidth: 0 }}><Typography variant="body2" fontWeight={600} sx={{ overflowWrap: 'anywhere' }}>{row.name}</Typography>
            <Typography variant="caption" color="text.secondary">{bytes(row.bytes)} · {date(row.createdAt)}{row.archivedAt ? ' · Lưu lịch sử' : row.state === 'Ready' ? '' : ' · Chờ tải'}</Typography></Box>
          <DocumentActions row={row} base={path} mutable={canWrite && row.own} archive/>
        </Stack>)}
      </Box>}
      {list.data && !instant && <Register title="Chứng từ" rows={list.data} rowKey={row => row.id} headings={['Tên tệp', 'Dung lượng', 'Trạng thái', 'Thao tác']}
        render={row => [<Stack gap={.75}>
          {row.name}
          {row.state === 'Ready' && isPreviewImage(row.contentType) && <ImagePreview compact alt={row.name}
            src={prefix + (row.legacyProjectId ? '/projects/' + row.legacyProjectId + '/documents/signature/' + actor : path)
              + '/' + row.id + '/content?inline=true'}/>}
        </Stack>, bytes(row.bytes), row.legacyProjectId ? 'Chữ ký đã lưu theo dự án' :
          row.archivedAt ? 'Lưu lịch sử' : row.state === 'Ready' ? 'Sẵn sàng' : 'Chờ tải',
          row.legacyProjectId ? <Button key={row.id} disabled={reuse.isPending || save.isPending} onClick={() => reuse.mutate(row)}>
            Chọn làm chữ ký tài khoản
          </Button> : <DocumentActions key={row.id} row={row} base={path} mutable={canWrite && row.own}
            archive={['proposal','quotation','payment','stocktake','order'].includes(kind)}/>]}/>}
    </>}
  </Stack>;
}

function SignaturePad({ busy, completed, save }: { busy: boolean; completed?: File; save: (image: File) => void }) {
  const canvas = useRef<HTMLCanvasElement>(null);
  const pointer = useRef<number | null>(null);
  const beforeStroke = useRef<ImageData | null>(null);
  const history = useRef<ImageData[]>([]);
  const [undoCount, setUndoCount] = useState(0);
  const [ink, setInk] = useState(false);
  const [exporting, setExporting] = useState(false);
  const [image, setImage] = useState<File | null>(null);
  function point(event: PointerEvent<HTMLCanvasElement>) {
    const field = event.currentTarget;
    const bounds = field.getBoundingClientRect();
    return [(event.clientX - bounds.left) * field.width / bounds.width, (event.clientY - bounds.top) * field.height / bounds.height] as const;
  }
  function start(event: PointerEvent<HTMLCanvasElement>) {
    if (busy || exporting || event.button !== 0 || pointer.current !== null) return;
    const context = event.currentTarget.getContext('2d');
    if (!context) return;
    event.currentTarget.setPointerCapture(event.pointerId);
    pointer.current = event.pointerId;
    beforeStroke.current = context.getImageData(0, 0, event.currentTarget.width, event.currentTarget.height);
    context.beginPath();
    context.moveTo(...point(event));
    context.strokeStyle = '#132c58';
    context.lineWidth = 4;
    context.lineCap = 'round';
    context.lineJoin = 'round';
    setImage(null);
  }
  function draw(event: PointerEvent<HTMLCanvasElement>) {
    if (pointer.current !== event.pointerId) return;
    const context = event.currentTarget.getContext('2d');
    if (!context) return;
    if (beforeStroke.current) {
      history.current = [...history.current.slice(-11), beforeStroke.current];
      setUndoCount(history.current.length);
      beforeStroke.current = null;
    }
    const position = point(event);
    context.lineTo(...position);
    context.stroke();
    context.beginPath();
    context.moveTo(...position);
    setInk(true);
  }
  function end(event: PointerEvent<HTMLCanvasElement>) {
    if (pointer.current === event.pointerId) {
      pointer.current = null;
      beforeStroke.current = null;
    }
  }
  function preview() {
    setExporting(true);
    canvas.current?.toBlob(blob => {
      if (blob) {
        const file = new File([blob], 'Chu-ky.png', { type: 'image/png' });
        setImage(file);
      }
      setExporting(false);
    }, 'image/png');
  }
  return <Stack gap={1} alignItems="flex-start">
    <Typography variant="body2">Vẽ chữ ký bằng chuột hoặc cảm ứng. Bạn cũng có thể chọn ảnh bên dưới.</Typography>
    <Box component="canvas" ref={canvas} width={800} height={280} aria-label="Vùng vẽ chữ ký"
      onPointerDown={start} onPointerMove={draw} onPointerUp={end} onPointerCancel={end} onLostPointerCapture={end}
      sx={{ width: '100%', maxWidth: 520, height: 'auto', border: 1, borderColor: 'divider', borderRadius: 1.5,
        bgcolor: 'background.paper', touchAction: 'none', cursor: 'crosshair' }}/>
    {image !== completed && <LocalImagePreview file={image} alt="Ảnh chữ ký đã vẽ"/>}
    <Stack direction="row" gap={1} flexWrap="wrap">
      <Button variant="outlined" disabled={busy || exporting || !ink} onClick={() => {
        const field = canvas.current;
        if (field) field.getContext('2d')?.clearRect(0, 0, field.width, field.height);
        history.current = [];
        setUndoCount(0);
        setImage(null);
        setInk(false);
      }}>Xóa nét vẽ</Button>
      <Button variant="outlined" disabled={busy || exporting || !undoCount} onClick={() => {
        const state = history.current.pop();
        if (!state) return;
        canvas.current?.getContext('2d')?.putImageData(state, 0, 0);
        setUndoCount(history.current.length);
        setInk(history.current.length > 0 || new Uint32Array(state.data.buffer).some(pixel => pixel !== 0));
        setImage(null);
      }}>Hoàn tác nét cuối</Button>
      {image ? <Button variant="contained" disabled={busy || image === completed} onClick={() => save(image)}>Lưu chữ ký đã vẽ</Button>
        : <Button variant="contained" disabled={busy || exporting || !ink} onClick={preview}>Xem trước chữ ký</Button>}
    </Stack>
    {image && image !== completed && <Typography variant="body2" role="status">Kiểm tra nét vẽ ở trên rồi bấm Lưu chữ ký đã vẽ.</Typography>}
  </Stack>;
}

function DocumentActions({ row, base, mutable, archive }: { row: DocumentRow; base: string; mutable: boolean; archive: boolean }) {
  const [confirm, choose] = useState(false);
  const cache = useQueryClient();
  const path = base + '/' + row.id;
  const remove = useMutation({
    mutationFn: () => command({ path: path + (row.state === 'Pending' ? '/abandon' : '/archive'),
      method: row.state === 'Pending' ? 'POST' : 'PUT', body: { expectedVersion: row.version, confirm: true } }, crypto.randomUUID()),
    onSuccess: async () => { await cache.invalidateQueries({ queryKey: ['procurement'] }); choose(false); },
  });
  const ready = row.state === 'Ready';
  return <Stack direction="row" flexWrap="wrap" alignItems="center" gap={.75}>
    {ready && isPreviewImage(row.contentType) && <Link data-record-detail href={prefix + path + '/content?inline=true'} target="_blank" rel="noreferrer">Mở ảnh gốc</Link>}
    {ready && row.contentType === 'application/pdf' && <PdfPreview name={row.name} load={() => documentBytes(path + '/content')}/>}
    {ready && <ExportButton path={path + '/content'} name={row.name}>Tải về</ExportButton>}
    {mutable && !row.archivedAt && (row.state === 'Pending' || ready && archive) && <Stack direction="row" gap={.5}>
      <Button type="button" disabled={remove.isPending} onClick={() => confirm ? remove.mutate() : choose(true)}>
        {confirm ? 'Xác nhận' : ready ? 'Lưu lịch sử' : 'Hủy tải tệp'}
      </Button>
      {confirm && <Button type="button" onClick={() => choose(false)}>Giữ tệp</Button>}
    </Stack>}
    <Pending error={remove.error}/>
  </Stack>;
}

export function SignatureEvidence({ project, round, showEmpty }: { project: string; round: string; showEmpty?: boolean }) {
  const workspace = useWorkspace();
  const scope = workspace.data?.projects.find(row => row.id === project);
  const path = '/projects/' + project + '/approval-rounds/' + round + '/signatures';
  const data = useProcurement<{ id: string; role: string | null; at: string; contentType: string; version: number }[]>(
    path, permits(scope, 'signature.read', true));
  if (!data.data?.length) return showEmpty ? <>
    <Pending loading={data.isPending} error={data.error} retry={() => void data.refetch()}/>
    {data.isSuccess && <Typography variant="body2" color="text.secondary">Chưa có chứng từ chữ ký.</Typography>}
  </> : null;
  return <Stack direction="row" flexWrap="wrap" gap={2} aria-label="Chữ ký đã ghi nhận">
    {data.data.map(item => <Stack key={item.id + ':' + item.role} gap={.5}>
      <Typography variant="caption">{item.role ?? 'Người duyệt'} · {date(item.at)}</Typography>
      {isPreviewImage(item.contentType) ? <ImagePreview compact src={prefix + path + '/' + item.id} alt={'Chữ ký ' + (item.role ?? 'người duyệt')}/> :
        <Link href={prefix + path + '/' + item.id}>Tải chứng từ chữ ký</Link>}
    </Stack>)}
  </Stack>;
}
