import { useRef, useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Alert, Box, Button, Chip, Dialog, DialogActions, DialogContent, DialogTitle, Divider, Stack, Typography } from '@mui/material';
import { CoreError } from '../../core-api';
import { useSession } from '../../session';
import { WorkspaceIcon } from '../../WorkspaceIcon';
import { ImagePreview, isPreviewImage } from '../../ImagePreview';
import { queryString, salesApi, uploadSalesFile, useSalesQuery } from '../api';
import type { FileMeta, StorageStatus } from '../contracts';
import { Panel, QueryState, stageLabels } from '../shared';
import type { DraftView } from './DraftSession';

type Props = {
  id?: string;
  scopeReady?: boolean;
  saveDraft?: () => Promise<DraftView | null>;
  canEdit: boolean;
  stage?: string;
  uploadStage: string;
};
interface Attachment extends FileMeta { stage: string }
interface AttachmentList { items: Attachment[]; maxBytes: number; allowedTypes: string[] }

const types: Record<string, string> = { 'application/pdf': 'PDF', 'image/png': 'PNG', 'image/jpeg': 'JPG' };
const defaultTypes = Object.keys(types);
const stateLabels: Record<string, string> = { Pending: 'Đang tải lên', Orphaned: 'Tải lên chưa hoàn tất', DeletePending: 'Chưa gỡ xong' };
const sizeLabel = (bytes: number) => bytes >= 1024 * 1024
  ? `${(bytes / (1024 * 1024)).toLocaleString('vi-VN', { maximumFractionDigits: 2 })} MB`
  : `${Math.max(1, Math.ceil(bytes / 1024))} KB`;
const stageLabel = (stage: string) => stage === 'ket_thuc' ? 'Kết quả' : stageLabels[stage] ?? stage;

export default function AttachmentPanel({ id, scopeReady = true, saveDraft, canEdit, stage, uploadStage }: Props) {
  const kind = saveDraft ? 'drafts' : 'opportunities';
  const base = (record: string) => `/${kind}/${record}/attachments`;
  const status = useSalesQuery<StorageStatus>(['storage-status'], '/storage-status');
  const query = useSalesQuery<AttachmentList>(['attachments', kind, id, stage], id ? base(id) + queryString({ stage }) : '', !!id);
  const cache = useQueryClient();
  const user = useSession().data?.user.id;
  const picker = useRef<HTMLInputElement>(null);
  const busy = useRef(false);
  const [remove, setRemove] = useState<Attachment | null>(null);
  const [fileError, setFileError] = useState('');
  const allowed = query.data?.maxBytes ? query.data.allowedTypes : defaultTypes;
  const maxBytes = query.data?.maxBytes || 3 * 1024 * 1024;
  const refresh = () => cache.invalidateQueries({ queryKey: ['sales', user, 'attachments', kind] });
  const upload = useMutation({
    mutationKey: ['upload-attachment', kind],
    mutationFn: async (file: File) => {
      const draft = saveDraft && await saveDraft();
      const record = draft?.id ?? id;
      if (!record) throw new Error('Chọn khách hàng hoặc công ty để lưu bản nháp trước khi đính kèm.');
      await uploadSalesFile(base(record) + queryString({ stage: uploadStage }), file, draft?.version);
    },
    onSettled: refresh,
  });
  const deletion = useMutation({
    mutationFn: (file: Attachment) => salesApi(base(id!) + '/' + file.id, 'DELETE', undefined, file.version),
    onSettled: refresh,
    onSuccess: () => setRemove(null),
  });
  const problem = (error: Error) => error instanceof CoreError && error.status === 503
    ? 'Kho tệp tạm thời không phản hồi. Hãy làm mới danh sách rồi thử lại.'
    : error instanceof CoreError ? error.detail || error.message : error.message;
  const select = async (file?: File) => {
    if (!file || busy.current || !status.data?.available || !scopeReady || !canEdit) return;
    upload.reset();
    setFileError('');
    if (!allowed.includes(file.type)) { setFileError('Hãy chọn tệp ' + allowed.map(type => types[type]).join(', ') + '.'); return; }
    if (file.size > maxBytes || !file.size) { setFileError('Tệp phải có nội dung và không vượt ' + sizeLabel(maxBytes) + '.'); return; }
    busy.current = true;
    try { await upload.mutateAsync(file); } catch { /* The mutation reports the error below. */ }
    finally { busy.current = false; }
  };
  const ready = status.data?.available;
  return <Panel title="Tệp đính kèm" action={canEdit && <Button type="button" variant="outlined" startIcon={<WorkspaceIcon name="data"/>}
    disabled={!ready || !scopeReady || !allowed.length || upload.isPending} onClick={() => picker.current?.click()}>
    {upload.isPending ? 'Đang tải lên…' : 'Đính kèm tệp'}
  </Button>}>
    <input type="file" ref={picker} hidden aria-label="Chọn tệp đính kèm" accept={allowed.join(',')} onChange={event => {
      const file = event.target.files?.[0];
      event.target.value = '';
      void select(file);
    }}/>
    <Stack gap={1.25}>
      {canEdit && ready && !scopeReady && <Typography variant="body2" color="text.secondary">Chọn khách hàng hoặc công ty để bắt đầu đính kèm.</Typography>}
      {canEdit && ready && scopeReady && <Typography variant="body2" color="text.secondary">
        {allowed.length ? `${allowed.map(type => types[type]).join(', ')} · Tối đa ${sizeLabel(maxBytes)} mỗi tệp` : 'Chính sách của công ty hiện chưa cho phép tải loại tệp nào.'}
        {!stage && ` · Giai đoạn tải lên: ${stageLabel(uploadStage)}`}
      </Typography>}
      {status.isSuccess && !ready && <Typography variant="body2" color="text.secondary">Kho tệp chưa sẵn sàng trong môi trường này.</Typography>}
      {fileError && <Alert severity="error">{fileError}</Alert>}
      {upload.error && <Alert severity="error">{problem(upload.error)}</Alert>}
      {upload.isSuccess && <Typography role="status" variant="body2" color="success.main">Đã đính kèm tệp.</Typography>}
      <QueryState pending={status.isPending || (!!id && !!ready && query.isPending)}
        error={status.error || (status.data?.configured ? query.error : null)}
        retry={status.error ? status.refetch : query.refetch}/>
      {(!id || query.data?.items.length === 0) && <Typography variant="body2" color="text.secondary">Chưa có tệp đính kèm.</Typography>}
      <Stack divider={<Divider/>}>
        {query.data?.items.map(file => <Stack key={file.id} direction={{ xs: 'column', sm: 'row' }}
          alignItems={{ sm: 'center' }} justifyContent="space-between" gap={1} py={1}>
          <Box sx={{ overflowWrap: 'anywhere' }}>
            <Typography variant="body2" fontWeight={700}>{file.name}</Typography>
            <Typography variant="caption" color="text.secondary">{types[file.contentType] ?? 'Tệp'} · {sizeLabel(file.bytes)}{!stage && ' · ' + stageLabel(file.stage)}</Typography>
            {file.state === 'Ready' && isPreviewImage(file.contentType) && <ImagePreview compact alt={file.name}
              src={'/api/sales' + base(id!) + '/' + file.id + '/content?inline=true'}/>}
          </Box>
          <Stack direction="row" gap={.5} flexWrap="wrap" alignItems="center" flexShrink={0}>
            {file.state === 'Ready' ? <Button type="button" size="small" href={'/api/sales' + base(id!) + '/' + file.id + '/content'} download>Tải xuống</Button>
              : <Chip label={stateLabels[file.state] ?? 'Chưa sẵn sàng'} size="small" variant="outlined"/>}
            {canEdit && <Button type="button" size="small" color="error" disabled={upload.isPending || !ready}
              onClick={() => { deletion.reset(); setRemove(file); }}>Gỡ tệp</Button>}
          </Stack>
        </Stack>)}
      </Stack>
    </Stack>
    <Dialog open={!!remove} onClose={() => { if (!deletion.isPending) setRemove(null); }}>
      <DialogTitle>Gỡ tệp đính kèm?</DialogTitle>
      <DialogContent sx={{ overflowWrap: 'anywhere' }}>{remove?.name}{deletion.error && <Alert severity="error">{problem(deletion.error)}</Alert>}</DialogContent>
      <DialogActions>
        <Button type="button" disabled={deletion.isPending} onClick={() => setRemove(null)}>Hủy</Button>
        <Button type="button" color="error" disabled={deletion.isPending} onClick={() => { if (remove) deletion.mutate(remove); }}>Xác nhận gỡ</Button>
      </DialogActions>
    </Dialog>
  </Panel>;
}
