import { useState, type ReactNode } from 'react';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useSearchParams } from 'react-router-dom';
import { Alert, Box, Button, FormControlLabel, LinearProgress, MenuItem, Paper, Stack, Switch, TextField, Typography } from '@mui/material';
import { coreApi, CoreError, csrfToken } from '../core-api';
import { DetailDrawer, FormGrid } from '../procurement/shared';
import LoadingState from '../LoadingState';
import { Card, ConfirmDialog, DataTable, EmptyState, ErrorState, Facts, PageHeader, RouteTabs, StatTile, StatusIndicator, TileGrid, useToast } from '../ui';
import { when } from './audit-labels';
import { backupError, backupProblem, bytes, jobStates, kinds, packageState, stages, triggers, type BackupJob, type BackupOverview, type BackupPackage, type BackupPolicy } from './backup-model';
import { errorText } from './model';

type Page<T> = { total: number; items: T[] };
const root = '/api/core/backups';
const days = ['Chủ nhật', 'Thứ hai', 'Thứ ba', 'Thứ tư', 'Thứ năm', 'Thứ sáu', 'Thứ bảy'];
const tabs = [['', 'Bản sao lưu'], ['jobs', 'Lịch sử chạy'], ['policy', 'Lịch & thời gian lưu'], ['restore', 'Khôi phục']] as const;

export default function BackupsPage() {
  const [params] = useSearchParams();
  const cache = useQueryClient();
  const tab = tabs.find(([id]) => id === (params.get('tab') ?? ''))?.[0] ?? '';
  // While something runs, the overview polls; finishing refreshes the lists too.
  const overview = useQuery({ queryKey: ['backups', 'overview'], queryFn: () => coreApi<BackupOverview>(root), retry: false, refetchInterval: query => query.state.data?.active.length ? 2500 : 30_000 });
  const [creating, setCreating] = useState(false);
  const data = overview.data;
  const problem = data && backupProblem(data);
  const activity = data ? data.active.map(job => job.id + job.stage).join() + (data.lastRun?.id ?? '') + (data.lastTest?.id ?? '') + data.count : '';
  const refresh = () => cache.invalidateQueries({ queryKey: ['backups'] });
  return <Stack gap={2}>
    <PageHeader title="Sao lưu & khôi phục" status={data && <StatusIndicator tone={problem ? 'danger' : 'success'}>{problem ? 'Chưa sẵn sàng' : 'Sẵn sàng'}</StatusIndicator>}
      actions={<Button variant="contained" disabled={!data || Boolean(problem) || data.active.some(job => job.kind === 'backup')} onClick={() => setCreating(true)}>Sao lưu ngay</Button>}>
      Cơ sở dữ liệu và tệp đính kèm của Kinh doanh, Mua hàng, tài khoản, quyền và nhật ký.
    </PageHeader>
    {overview.error && <ErrorState message={errorText(overview.error)} retry={() => overview.refetch()}/>}
    {overview.isPending && <LoadingState label="Đang tải tình trạng sao lưu"/>}
    {data && <>
      {problem && <Alert severity="warning">{problem}</Alert>}
      {data.lastRun?.status === 'failed' && <Alert severity="error">Lần sao lưu lúc {when(data.lastRun.createdAt)} bị lỗi. {backupError(data.lastRun.errorCode)}</Alert>}
      {data.active.map(job => <ActiveJob key={job.id} job={job}/>)}
      <TileGrid label="Tình trạng sao lưu" min={190}>
        <StatTile label="Bản sao lưu gần nhất" value={when(data.lastSuccess?.createdAt)}/>
        <StatTile label="Bản khôi phục được gần nhất" value={when(data.lastRecoverable?.createdAt)} hint={data.lastRecoverable ? 'đã khôi phục thử ' + when(data.lastRecoverable.restoreTestedAt) : 'chưa khôi phục thử lần nào'} tone={data.count && !data.lastRecoverable ? 'warning' : undefined}/>
        <StatTile label="Lần chạy tiếp theo" value={data.policy.enabled ? when(data.nextRun) : 'Chưa bật lịch'}/>
        <StatTile label="Đang lưu" value={data.count + ' bản'} hint={bytes(data.totalBytes) + (data.runner?.freeBytes ? ', ổ còn trống ' + bytes(data.runner.freeBytes) : '')}/>
      </TileGrid>
      <RouteTabs label="Sao lưu" value={tab} items={tabs.map(([value, label]) => ({ value, label, to: value ? '?tab=' + value : '?' }))}/>
      {tab === '' && <Packages key="packages" activity={activity} overview={data} refresh={refresh}/>}
      {tab === 'jobs' && <Jobs activity={activity}/>}
      {tab === 'policy' && <Policy key={data.policy.version} policy={data.policy} overview={data} refresh={refresh}/>}
      {tab === 'restore' && <Restore overview={data} refresh={refresh}/>}
    </>}
    {creating && <CreateDialog policy={data?.policy} close={() => setCreating(false)} refresh={refresh}/>}
  </Stack>;
}

function ActiveJob({ job }: { job: BackupJob }) {
  return <Paper variant="outlined" role="status" sx={{ px: 2, py: 1.25, borderRadius: 2 }}>
    <Stack direction="row" justifyContent="space-between" gap={2}><Typography fontWeight={600}>{kinds[job.kind] ?? job.kind}: {stages[job.stage] ?? job.stage}</Typography>
      <Typography variant="body2" color="text.secondary">{job.stage === 'retry' ? 'Thử lại lúc ' + when(job.notBefore) : 'Yêu cầu lúc ' + when(job.createdAt)}</Typography></Stack>
    {job.errorCode && <Typography variant="body2" color="error">{backupError(job.errorCode)}</Typography>}
    {job.status === 'running' && <LinearProgress aria-label={kinds[job.kind]} sx={{ mt: 1, borderRadius: 1 }}/>}
  </Paper>;
}

function CreateDialog({ policy, close, refresh }: { policy?: BackupPolicy; close: () => void; refresh: () => Promise<unknown> }) {
  const toast = useToast();
  const [note, setNote] = useState('');
  const [keep, setKeep] = useState('');
  const save = useMutation({ mutationFn: () => coreApi(root, 'POST', { note: note.trim() || null, keepDays: keep ? Number(keep) : null }), onSuccess: async () => { toast('Đã xếp lịch sao lưu.'); close(); await refresh(); } });
  return <ConfirmDialog open title="Sao lưu ngay" confirmLabel="Bắt đầu sao lưu" busy={save.isPending} onClose={close} onConfirm={() => save.mutate()}>
    <Typography>Bản sao lưu chạy nền. Người dùng vẫn làm việc bình thường.</Typography>
    <TextField label="Ghi chú" value={note} onChange={event => setNote(event.target.value)} placeholder="Ví dụ: trước khi nhập dữ liệu tháng 12" slotProps={{ htmlInput: { maxLength: 200 } }}/>
    <TextField select label="Thời gian lưu" value={keep} onChange={event => setKeep(event.target.value)} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
      <MenuItem value="">{policy?.manualDays ? 'Theo cấu hình, ' + policy.manualDays + ' ngày' : 'Không tự xóa'}</MenuItem>
      {[7, 30, 90, 365].map(value => <MenuItem key={value} value={String(value)}>{value} ngày</MenuItem>)}
    </TextField>
    {save.error && <Alert severity="error">{errorText(save.error)}</Alert>}
  </ConfirmDialog>;
}

function Packages({ activity, overview, refresh }: { activity: string; overview: BackupOverview; refresh: () => Promise<unknown> }) {
  const toast = useToast();
  const [page, setPage] = useState(0);
  const [state, setState] = useState('available');
  const [detail, setDetail] = useState<BackupPackage>();
  const [testing, setTesting] = useState<BackupPackage>();
  const packages = useQuery({ queryKey: ['backups', 'packages', page, state, activity], queryFn: () => coreApi<Page<BackupPackage>>(root + '/packages?' + new URLSearchParams({ page: String(page + 1), size: '20', ...(state && { state }) })), placeholderData: keepPreviousData });
  const act = useMutation({ mutationFn: ({ row, action }: { row: BackupPackage; action: 'verify' | 'restore-test' }) => coreApi(root + '/' + row.id + '/' + action, 'POST'),
    onSuccess: async (_, { action }) => { toast(action === 'verify' ? 'Đã xếp lịch kiểm tra tệp.' : 'Đã xếp lịch khôi phục thử.'); setTesting(undefined); setDetail(undefined); await refresh(); },
    onError: error => { toast(errorText(error), 'error'); setTesting(undefined); } });
  const blocked = Boolean(overview.problem) || act.isPending;
  const usable = (row: BackupPackage) => row.state === 'available';
  return <Paper variant="outlined" sx={{ borderRadius: 2 }}>
    <DataTable label="Bản sao lưu" storageKey="backups" loading={packages.isPending} rows={packages.data?.items ?? []} rowKey={row => row.id} onOpen={setDetail} summary={packages.data && packages.data.total + ' bản'}
      toolbar={<TextField select size="small" label="Hiển thị" value={state} onChange={event => { setState(event.target.value); setPage(0); }} sx={{ minWidth: 150 }} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
        <MenuItem value="available">Đang lưu</MenuItem><MenuItem value="">Tất cả</MenuItem><MenuItem value="expired">Đã hết hạn</MenuItem><MenuItem value="corrupt">Bị hỏng</MenuItem><MenuItem value="missing">Mất tệp</MenuItem></TextField>}
      paging={{ page, size: 20, total: packages.data?.total ?? 0, onPage: setPage }} columns={[
        { id: 'at', label: 'Thời điểm', required: true, minWidth: 140, render: row => <>{when(row.createdAt)}{row.note && <Typography variant="caption" color="text.secondary" display="block">{row.note}</Typography>}</> },
        { id: 'trigger', label: 'Loại', render: row => triggers[row.trigger] ?? row.trigger },
        { id: 'state', label: 'Trạng thái', render: row => <StatusIndicator tone={packageState(row).tone}>{packageState(row).label}</StatusIndicator> },
        { id: 'bytes', label: 'Dung lượng', align: 'right', render: row => bytes(row.bytes) },
        { id: 'retain', label: 'Lưu đến', render: row => row.retainUntil ? when(row.retainUntil) : row.trigger === 'schedule' ? 'Theo lịch lưu' : 'Không giới hạn' },
        { id: 'by', label: 'Người tạo', hidden: true, render: row => row.createdBy ?? 'Tự động' },
        { id: 'action', label: 'Thao tác', required: true, align: 'right', render: row => <Stack direction="row" gap={.5} justifyContent="flex-end">
          {usable(row) && <Button size="small" disabled={blocked} onClick={() => setTesting(row)}>Khôi phục thử</Button>}<Button size="small" onClick={() => setDetail(row)}>Chi tiết</Button></Stack> },
      ]} empty={<EmptyState title="Chưa có bản sao lưu"/>}/>
    {packages.error && <ErrorState message={errorText(packages.error)} retry={() => packages.refetch()}/>}
    <DetailDrawer open={Boolean(detail)} close={() => setDetail(undefined)} title="Bản sao lưu" subtitle={detail && when(detail.createdAt)} badge={detail && <StatusIndicator tone={packageState(detail).tone}>{packageState(detail).label}</StatusIndicator>}
      footer={detail && usable(detail) && <><Button disabled={blocked} onClick={() => act.mutate({ row: detail, action: 'verify' })}>Kiểm tra tệp</Button><Button component="a" href={root + '/' + detail.id + '/content'} download>Tải xuống</Button>
        <Button variant="contained" disabled={blocked} onClick={() => setTesting(detail)}>Khôi phục thử</Button></>}>
      {detail && <Facts items={[['Loại', triggers[detail.trigger] ?? detail.trigger], ['Người tạo', detail.createdBy ?? 'Tự động'], ['Ghi chú', detail.note || '—'], ['Môi trường', detail.environment], ['Dung lượng', bytes(detail.bytes)],
        ['Cơ sở dữ liệu', detail.tables + ' bảng, ' + detail.rows.toLocaleString('vi-VN') + ' dòng'], ['Tệp đính kèm', detail.objects.toLocaleString('vi-VN') + ' tệp, ' + bytes(detail.objectBytes)], ['Phiên bản dữ liệu', detail.schemaVersion],
        ['Kiểm tra tệp gần nhất', when(detail.verifiedAt)], ['Khôi phục thử gần nhất', when(detail.restoreTestedAt)], ['Bản sao ở nơi thứ hai', detail.offsite ? 'Có' : 'Không'], ['Khóa mã hóa', detail.keyId], ['Tên tệp', detail.fileName],
        ['Mã kiểm tra SHA-256', <Typography key="sha" component="span" sx={{ fontFamily: 'monospace', fontSize: 12 }}>{detail.sha256}</Typography>]]}/>}
      <Typography variant="body2" color="text.secondary">Tệp tải xuống đã được mã hóa. Cần đúng khóa của máy chủ mới mở được.</Typography>
    </DetailDrawer>
    <ConfirmDialog open={Boolean(testing)} title="Khôi phục thử bản sao lưu này?" confirmLabel="Khôi phục thử" busy={act.isPending} onClose={() => setTesting(undefined)} onConfirm={() => { if (testing) act.mutate({ row: testing, action: 'restore-test' }); }}>
      <Typography>Hệ thống nạp bản {when(testing?.createdAt)} vào một cơ sở dữ liệu riêng, đối chiếu từng bảng, tài khoản, quyền và tệp rồi xóa bản nạp thử. Dữ liệu đang dùng không thay đổi.</Typography>
    </ConfirmDialog>
  </Paper>;
}

const reportLabels: Record<string, string> = { tables: 'Bảng', tablesMatched: 'Bảng khớp', rows: 'Dòng dữ liệu', objects: 'Tệp', objectsMatched: 'Tệp khớp', bytes: 'Dung lượng', expired: 'Bản hết hạn đã xóa', constraints: 'Ràng buộc', indexes: 'Chỉ mục', triggers: 'Trigger',
  users: 'Tài khoản', activeUsers: 'Tài khoản hoạt động', directors: 'Giám đốc', instance: 'Hệ thống nguồn', seconds: 'Số giây' };
function Jobs({ activity }: { activity: string }) {
  const [page, setPage] = useState(0);
  const [kind, setKind] = useState('');
  const [detail, setDetail] = useState<BackupJob>();
  const jobs = useQuery({ queryKey: ['backups', 'jobs', page, kind, activity], queryFn: () => coreApi<Page<BackupJob>>(root + '/jobs?' + new URLSearchParams({ page: String(page + 1), size: '20', ...(kind && { kind }) })), placeholderData: keepPreviousData });
  const duration = (job: BackupJob) => job.startedAt && job.finishedAt ? Math.max(1, Math.round((Date.parse(job.finishedAt) - Date.parse(job.startedAt)) / 1000)) + ' giây' : '—';
  return <Paper variant="outlined" sx={{ borderRadius: 2 }}>
    <DataTable label="Lịch sử chạy" loading={jobs.isPending} rows={jobs.data?.items ?? []} rowKey={row => row.id} onOpen={setDetail} summary={jobs.data && jobs.data.total + ' lần chạy'} paging={{ page, size: 20, total: jobs.data?.total ?? 0, onPage: setPage }}
      toolbar={<TextField select size="small" label="Công việc" value={kind} onChange={event => { setKind(event.target.value); setPage(0); }} sx={{ minWidth: 170 }} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}>
        <MenuItem value="">Tất cả</MenuItem>{Object.entries(kinds).map(([id, label]) => <MenuItem key={id} value={id}>{label}</MenuItem>)}</TextField>} columns={[
        { id: 'at', label: 'Yêu cầu lúc', required: true, render: row => when(row.createdAt) }, { id: 'kind', label: 'Công việc', required: true, render: row => kinds[row.kind] ?? row.kind }, { id: 'trigger', label: 'Nguồn', render: row => triggers[row.trigger] ?? row.trigger },
        { id: 'by', label: 'Người yêu cầu', render: row => row.requestedBy ?? 'Tự động' }, { id: 'duration', label: 'Thời gian chạy', align: 'right', render: duration },
        { id: 'status', label: 'Kết quả', minWidth: 200, render: row => <><StatusIndicator tone={jobStates[row.status]?.tone ?? 'neutral'}>{jobStates[row.status]?.label ?? row.status}</StatusIndicator>{row.errorCode && <Typography variant="caption" color="text.secondary" display="block">{backupError(row.errorCode)}</Typography>}</> },
        { id: 'open', label: 'Chi tiết', align: 'right', render: row => <Button size="small" onClick={() => setDetail(row)}>Xem</Button> },
      ]} empty={<EmptyState title="Chưa có lần chạy nào"/>}/>
    {jobs.error && <ErrorState message={errorText(jobs.error)} retry={() => jobs.refetch()}/>}
    <DetailDrawer open={Boolean(detail)} close={() => setDetail(undefined)} title={detail ? kinds[detail.kind] ?? detail.kind : ''} subtitle={detail && when(detail.createdAt)}>
      {detail && <Facts items={[['Kết quả', jobStates[detail.status]?.label ?? detail.status], ['Số lần thử', detail.attempts], ['Bắt đầu', when(detail.startedAt)], ['Kết thúc', when(detail.finishedAt)], ...(detail.errorCode ? [['Nguyên nhân', backupError(detail.errorCode)] as [string, ReactNode]] : []),
        ...Object.entries(detail.report ?? {}).filter(([key, value]) => reportLabels[key] && ['string', 'number'].includes(typeof value)).map(([key, value]) => [reportLabels[key], key === 'bytes' ? bytes(Number(value)) : typeof value === 'number' ? value.toLocaleString('vi-VN') : String(value)] as [string, ReactNode])]}/>}
    </DetailDrawer>
  </Paper>;
}

function Policy({ policy, overview, refresh }: { policy: BackupPolicy; overview: BackupOverview; refresh: () => Promise<unknown> }) {
  const toast = useToast();
  const [draft, setDraft] = useState(policy);
  const [manual, setManual] = useState(policy.manualDays === null ? '' : String(policy.manualDays));
  const save = useMutation({ mutationFn: () => {
    const { version, ...rest } = draft;
    const input: Partial<BackupPolicy> = { ...rest };
    delete input.updatedAt;
    return coreApi(root + '/policy', 'PUT', { ...input, manualDays: manual ? Number(manual) : null }, version);
  }, onSuccess: async () => { toast('Đã lưu lịch sao lưu.'); await refresh(); } });
  const time = String(Math.floor(draft.minuteOfDay / 60)).padStart(2, '0') + ':' + String(draft.minuteOfDay % 60).padStart(2, '0');
  const number = (key: 'dailyDays' | 'weeklyWeeks' | 'monthlyMonths' | 'preMigrationDays', label: string, unit: string) => <TextField type="number" label={label} helperText={unit} value={draft[key]} onChange={event => setDraft({ ...draft, [key]: Number(event.target.value) })} slotProps={{ htmlInput: { min: 1 } }}/>;
  return <Card title="Lịch tự động & thời gian lưu"><Stack component="form" gap={2.5} onSubmit={event => { event.preventDefault(); save.mutate(); }}>
    <FormControlLabel label="Tự động sao lưu" control={<Switch checked={draft.enabled} onChange={event => setDraft({ ...draft, enabled: event.target.checked })}/>}/>
    <FormGrid>
      <TextField select label="Tần suất" value={draft.frequency} onChange={event => setDraft({ ...draft, frequency: event.target.value as BackupPolicy['frequency'] })}>
        <MenuItem value="hourly">Mỗi giờ</MenuItem><MenuItem value="daily">Hằng ngày</MenuItem><MenuItem value="weekly">Hằng tuần</MenuItem></TextField>
      {draft.frequency === 'weekly' && <TextField select label="Ngày trong tuần" value={draft.dayOfWeek} onChange={event => setDraft({ ...draft, dayOfWeek: Number(event.target.value) })}>{days.map((day, index) => <MenuItem key={day} value={index}>{day}</MenuItem>)}</TextField>}
      {draft.frequency === 'hourly' ? <TextField type="number" label="Phút trong giờ" value={draft.minuteOfDay % 60} onChange={event => setDraft({ ...draft, minuteOfDay: Number(event.target.value) })} slotProps={{ htmlInput: { min: 0, max: 59 } }}/>
        : <TextField type="time" label="Giờ chạy (giờ Việt Nam)" value={time} onChange={event => { const [hour, minute] = event.target.value.split(':').map(Number); if (Number.isFinite(hour) && Number.isFinite(minute)) setDraft({ ...draft, minuteOfDay: hour * 60 + minute }); }} slotProps={{ inputLabel: { shrink: true } }}/>}
    </FormGrid>
    <Typography variant="body2" color="text.secondary">Nếu máy chủ tắt đúng giờ chạy, hệ thống sẽ chạy bù một lần khi hoạt động lại.</Typography>
    <FormControlLabel label="Khôi phục thử sau mỗi lần sao lưu tự động" control={<Switch checked={draft.testAfterBackup} onChange={event => setDraft({ ...draft, testAfterBackup: event.target.checked })}/>}/>
    <Typography component="h3" fontWeight={650}>Thời gian lưu</Typography>
    <Box sx={{ display: 'grid', gap: 2, gridTemplateColumns: 'repeat(auto-fit,minmax(170px,1fr))' }}>
      {number('dailyDays', 'Bản hằng ngày', 'ngày')}{number('weeklyWeeks', 'Bản hằng tuần', 'tuần')}{number('monthlyMonths', 'Bản hằng tháng', 'tháng')}{number('preMigrationDays', 'Bản trước nâng cấp', 'ngày')}
      <TextField type="number" label="Bản thủ công" helperText="ngày, để trống nếu không tự xóa" value={manual} onChange={event => setManual(event.target.value)} slotProps={{ htmlInput: { min: 1 } }}/>
    </Box>
    <Typography variant="body2" color="text.secondary">Hệ thống luôn giữ lại bản khôi phục được gần nhất, kể cả khi đã hết hạn.</Typography>
    <Facts items={[['Nơi lưu thứ hai', overview.runner?.offsite ? 'Đang chép sang nơi thứ hai' : 'Chưa cấu hình trên máy chủ'], ['Lần chạy tiếp theo', policy.enabled ? when(overview.nextRun) : 'Chưa bật lịch']]}/>
    {save.error && <Alert severity="error">{errorText(save.error)}</Alert>}
    <Button type="submit" variant="contained" loading={save.isPending} sx={{ alignSelf: 'flex-start' }}>Lưu cấu hình</Button>
  </Stack></Card>;
}

async function upload(file: File) {
  const response = await fetch(root + '/import', { method: 'POST', credentials: 'same-origin', body: file, headers: { 'X-CSRF-TOKEN': await csrfToken(), 'Content-Type': 'application/octet-stream' } });
  if (!response.ok) { const problem = await response.json().catch(() => ({})) as { code?: string; title?: string }; throw new CoreError(response.status, problem.code, problem.title); }
}

function Restore({ overview, refresh }: { overview: BackupOverview; refresh: () => Promise<unknown> }) {
  const toast = useToast();
  const [file, setFile] = useState<File>();
  const send = useMutation({ mutationFn: upload, onSuccess: async () => { setFile(undefined); toast('Đã tải lên. Hệ thống đang kiểm tra bản sao lưu.'); await refresh(); } });
  const report = overview.lastTest?.report;
  return <Box sx={{ display: 'grid', gap: 2, alignItems: 'start', gridTemplateColumns: { xs: 'minmax(0,1fr)', lg: '1fr 1fr' } }}>
    <Stack gap={2}>
      <Card title="Lần khôi phục thử gần nhất">{overview.lastTest ? <Stack gap={1.5}>
        <Facts items={[['Thời điểm', when(overview.lastTest.finishedAt ?? overview.lastTest.createdAt)], ['Kết quả', <StatusIndicator key="state" tone={jobStates[overview.lastTest.status]?.tone ?? 'neutral'}>{jobStates[overview.lastTest.status]?.label ?? overview.lastTest.status}</StatusIndicator>],
          ...(report ? [['Bảng khớp', report.tablesMatched + ' trong ' + report.tables], ['Tệp khớp', report.objectsMatched + ' trong ' + report.objects]] as [string, ReactNode][] : [])]}/>
        {overview.lastTest.errorCode && <Alert severity="error">{backupError(overview.lastTest.errorCode)}</Alert>}</Stack> : <EmptyState title="Chưa khôi phục thử lần nào">Chọn một bản ở tab Bản sao lưu rồi bấm Khôi phục thử.</EmptyState>}</Card>
      <Card title="Nhập bản sao lưu" description="Dùng khi cần đưa lại bản đã tải xuống trước đó của chính môi trường này."><Stack gap={1.5} alignItems="flex-start">
        <Button component="label" variant="outlined" disabled={send.isPending}>{file ? file.name : 'Chọn tệp .intechbak'}<input hidden type="file" accept=".intechbak" onChange={event => { setFile(event.target.files?.[0]); send.reset(); event.target.value = ''; }}/></Button>
        {file && <Typography variant="body2">{bytes(file.size)}</Typography>}
        {send.error && <Alert severity="error">{errorText(send.error)}</Alert>}
        <Button variant="contained" disabled={!file || Boolean(overview.problem)} loading={send.isPending} onClick={() => { if (file) send.mutate(file); }}>Tải lên và kiểm tra</Button>
      </Stack></Card>
    </Stack>
    <Card title="Khôi phục hệ thống thật"><Stack gap={1.5}>
      <Alert severity="info">Trang này không ghi đè dữ liệu đang dùng. Khôi phục thật do người vận hành máy chủ thực hiện khi hệ thống đã dừng.</Alert>
      <Box component="ol" sx={{ m: 0, pl: 2.5, '& li': { mb: .75 } }}>
        <li>Chọn bản có trạng thái Khôi phục được và ghi lại tên tệp.</li><li>Tạo thêm một bản sao lưu của trạng thái hiện tại.</li><li>Dừng ERP, giữ nguyên cơ sở dữ liệu và kho tệp hiện tại.</li>
        <li>Nạp bản sao lưu vào cơ sở dữ liệu và kho tệp mới bằng lệnh khôi phục trên máy chủ.</li><li>Đăng nhập thử, kiểm tra đề xuất, cơ hội và mở một tệp đính kèm.</li><li>Chuyển ERP sang nơi mới. Khi có sự cố, trỏ lại nơi cũ.</li>
      </Box>
      <Typography variant="body2" color="text.secondary">Lệnh và các bước chi tiết nằm trong tài liệu docs/operations/BACKUP-RESTORE.md.</Typography>
    </Stack></Card>
  </Box>;
}
