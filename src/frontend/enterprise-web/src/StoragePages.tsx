import { useState } from 'react';
import { Link as RouterLink } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import LoadingState from './LoadingState';
import { Alert, Box, Button, Checkbox, FormControlLabel, Link, MenuItem, Paper, Stack, TextField, Typography } from '@mui/material';
import { coreApi, CoreError, uploadCoreFile, type Company } from './core-api';
import { useSession } from './CorePages';
import { Heading, Panel, QueryState } from './sales/shared';
import { ImagePreview, isPreviewImage, LocalImagePreview } from './ImagePreview';
interface Policy { companyId: string | null; maxUploadBytes: number; allowedTypes: string[]; version: number }
interface FileMetadata { id: string; name: string; contentType: string; bytes: number; sha256: string; state: string; version: number }
const message = (e: Error | null) => e instanceof CoreError ? e.message : 'Không thể kết nối hoặc xử lý yêu cầu.';
const fileTypes = [['application/pdf', 'Tài liệu PDF'], ['image/png', 'Ảnh PNG'], ['image/jpeg', 'Ảnh JPG']] as const;
const megabyte = 1024 * 1024;
function PolicyEditor({ policy, query }: { policy: Policy; query: string }) {
  const cache = useQueryClient();
  const [enteredLimit, setLimit] = useState<string | null>(null);
  const [types, setTypes] = useState(policy.allowedTypes);
  const limit = enteredLimit === null ? policy.maxUploadBytes : Math.round(Number(enteredLimit) * megabyte);
  const valid = Number.isFinite(limit) && limit >= 1024 && limit <= 3 * megabyte && !!types.length;
  const save = useMutation({ mutationFn: () => coreApi('/api/core/settings/file-policy' + query, 'PUT', { maxUploadBytes: limit, allowedTypes: types }, policy.version), onSuccess: () => cache.invalidateQueries({ queryKey: ['file-policy'] }) });
  return <Stack component="form" spacing={2} onSubmit={e => { e.preventDefault(); if (valid && !save.isPending) save.mutate(); }}>
    <TextField required label="Dung lượng tối đa (MB)" type="number" value={enteredLimit ?? String(policy.maxUploadBytes / megabyte)}
      slotProps={{ htmlInput: { min: 1024 / megabyte, max: 3, step: 'any' } }}
      onChange={e => { setLimit(e.target.value); save.reset(); }} helperText="Giới hạn cho mỗi tệp, tối đa 3 MB."/>
    <Box component="fieldset" sx={{ border: 0, p: 0, m: 0 }}>
      <Typography component="legend" variant="body2" fontWeight={700}>Định dạng được tải lên</Typography>
      {fileTypes.map(([type, label]) => <FormControlLabel key={type} label={label} control={<Checkbox checked={types.includes(type)}
        onChange={e => { setTypes(e.target.checked ? [...types, type] : types.filter(value => value !== type)); save.reset(); }}/>}/>)}
    </Box>
    {save.isError && <Alert severity="error">{message(save.error)}</Alert>}
    <Button sx={{ alignSelf: 'flex-start' }} variant="contained" type="submit" disabled={save.isPending || !valid}>Lưu chính sách</Button>
    {save.isSuccess && <Alert severity="success">Đã lưu chính sách.</Alert>}
  </Stack>;
}
export function SettingsPage() {
  const session = useSession(); const [company, setCompany] = useState(''); const companies = useQuery({ queryKey: ['companies'], queryFn: () => coreApi<Company[]>('/api/core/companies') });
  const query = company ? '?companyId=' + encodeURIComponent(company) : '';
  const policy = useQuery({ queryKey: ['file-policy', company], queryFn: () => coreApi<Policy>('/api/core/settings/file-policy' + query), enabled: session.data?.user.role === 'director' || !!company, retry: false });
  return <Stack spacing={2.5}>
    <Heading title="Chính sách tệp" description="Quy định dung lượng và định dạng tệp cho từng công ty."
      actions={<Button component={RouterLink} to="/sales/settings">Về Cài đặt</Button>}/>
    <Panel title="Áp dụng cho">
      <TextField select label="Công ty" value={company} onChange={e => setCompany(e.target.value)} sx={{ minWidth: 220, maxWidth: '100%' }}>
        <MenuItem value="">{session.data?.user.role === 'director' ? 'Toàn hệ thống' : 'Chọn công ty'}</MenuItem>
        {companies.data?.filter(c => c.active).map(c => <MenuItem key={c.id} value={c.id}>{c.name}</MenuItem>)}
      </TextField>
      <Typography variant="body2" color="text.secondary" mt={1}>Công ty có thể áp dụng giới hạn chặt hơn giới hạn chung.</Typography>
    </Panel>
    {policy.isLoading && <LoadingState label="Đang tải chính sách tệp"/>}
    {policy.isError && <Alert severity="error">{message(policy.error)}</Alert>}
    <QueryState error={companies.error}/>
    {policy.data && <Panel title="Điều kiện tải lên"><PolicyEditor key={company + ':' + policy.data.version} policy={policy.data} query={query}/></Panel>}
  </Stack>;
}
export function FilesPage() {
  const cache = useQueryClient(); const [company, setCompany] = useState(''); const [file, setFile] = useState<File | null>(null);
  const companies = useQuery({ queryKey: ['companies'], queryFn: () => coreApi<Company[]>('/api/core/companies') });
  const files = useQuery({ queryKey: ['files'], queryFn: () => coreApi<FileMetadata[]>('/api/core/files') });
  const upload = useMutation({ mutationFn: () => { if (!file || !company) throw new Error(); return uploadCoreFile(company, file); }, onSuccess: async () => { setFile(null); await cache.invalidateQueries({ queryKey: ['files'] }); } });
  const change = useMutation({ mutationFn: ({ f, reconcile }: { f: FileMetadata; reconcile: boolean }) => coreApi('/api/core/files/' + f.id + (reconcile ? '/reconcile' : ''), reconcile ? 'POST' : 'DELETE', undefined, f.version), onSuccess: () => cache.invalidateQueries({ queryKey: ['files'] }) });
  return <Stack spacing={3}><Heading title="Tệp quản trị" description="Tải lên và tra cứu tệp dùng cho công việc quản trị." actions={<Button component={RouterLink} to="/sales/settings">Về Cài đặt</Button>}/><Paper variant="outlined" sx={{ p: 3 }}><Stack spacing={2}>
    <TextField select label="Công ty sở hữu file" value={company} onChange={e => setCompany(e.target.value)}><MenuItem value="">Chọn công ty</MenuItem>{companies.data?.filter(c => c.active).map(c => <MenuItem key={c.id} value={c.id}>{c.name}</MenuItem>)}</TextField><TextField type="file" label="File PDF, PNG hoặc JPEG" slotProps={{ inputLabel: { shrink: true }, htmlInput: { accept: 'application/pdf,image/png,image/jpeg' } }} onChange={e => setFile((e.target as HTMLInputElement).files?.[0] ?? null)}/><Button variant="contained" disabled={!company || !file || upload.isPending} onClick={() => upload.mutate()}>Tải file lên</Button>{upload.isError && <Alert severity="error">{message(upload.error)}</Alert>}
    <LocalImagePreview file={file} alt="Ảnh quản trị đã chọn"/>
  </Stack></Paper>{change.isError && <Alert severity="error">{message(change.error)}</Alert>}{files.isError && <Alert severity="error">{message(files.error)}</Alert>}
    {files.isPending && <LoadingState label="Đang tải tệp quản trị"/>}
    {files.data?.length === 0 && <Typography color="text.secondary">Chưa có tệp quản trị.</Typography>}
    {files.data?.map(f => <Paper variant="outlined" key={f.id} sx={{ p: 2 }}>
      <Typography fontWeight={700} sx={{ overflowWrap: 'anywhere' }}>{f.name}</Typography>
      <Typography variant="body2" color="text.secondary">{Math.ceil(f.bytes / 1024)} KB · {f.state === 'Ready' ? 'Sẵn sàng' : f.state === 'Archived' ? 'Đã gỡ' : 'Chưa hoàn tất'}</Typography>
      {f.state === 'Ready' && isPreviewImage(f.contentType) && <ImagePreview compact alt={f.name} src={'/api/core/files/' + f.id + '/content?inline=true'}/>}
      <Box>{f.state === 'Ready' ? <><Link href={'/api/core/files/' + f.id + '/content'} sx={{ mr: 2 }}>Tải xuống</Link>
        <Button color="error" onClick={() => { if (window.confirm('Gỡ tệp ' + f.name + '?')) change.mutate({ f, reconcile: false }); }}>Gỡ tệp</Button></>
        : f.state !== 'Archived' && <Button onClick={() => change.mutate({ f, reconcile: true })}>Dọn tệp chưa hoàn tất</Button>}</Box>
    </Paper>)}</Stack>;
}
