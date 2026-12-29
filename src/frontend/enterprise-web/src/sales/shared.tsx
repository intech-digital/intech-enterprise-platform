import { historyActions, historyText } from './historyLabels';
import { alpha } from '@mui/material/styles';
import { useId, useState, type ReactNode, type FormEvent } from 'react';
import { useIsMutating, useMutation, useQueryClient } from '@tanstack/react-query';
import { Link as RouterLink, Navigate } from 'react-router-dom';
import { Alert, Box, Button, Chip, Dialog, DialogActions, DialogContent, DialogTitle, MenuItem, Paper, Stack, Table, TableBody, TableCell, TableHead, TableRow, TextField, Typography } from '@mui/material';
import { CoreError } from '../core-api';
import LoadingState from '../LoadingState';
import { EmptyState } from '../ui/feedback';
import { useOverflow } from '../ui/DataTable';
import { PageHeader } from '../ui/layout';
import { color } from '../ui/tokens';
import { openRecordDetails, recordDetailsStyle } from '../recordDetails';
import { useLookups, useSalesQuery, salesApi, salesError } from './api';
import type { Capabilities, Care, History, Page } from './contracts';
import { businessDate, compactMoney, money } from './money';
import { useFormContinuation } from './opportunities/formContinuation';
import { ownersForScope } from './formScope';

export const stageLabels: Record<string, string> = { moi: 'Tiếp nhận', khao_sat: 'Khảo sát', bao_gia: 'Báo giá', cham_soc: 'Chăm sóc', thuong_thao: 'Thương thảo', ket_thuc: 'Chờ xác nhận', trung: 'Trúng', mat: 'Mất', khong_cs: 'Không chăm sóc' };
export const sourceLabels: Record<string, string> = { website: 'Website', marketing: 'Marketing', 'gioi-thieu': 'Giới thiệu', 'trien-lam': 'Triển lãm / Hội chợ', 'khach-cu': 'Khách hàng cũ', 'sale-tu-tim': 'Sale tự tìm', 'doi-tac': 'Đối tác', khac: 'Khác' };
export function Stage({ value }: { value: string }) {
  const tone = value === 'trung' ? 'success' : value === 'mat' ? 'error' : 'primary';
  return <Chip label={stageLabels[value] || value} size="small" sx={{ bgcolor: value === 'khong_cs' ? 'grey.100' : `${tone}.light`, color: value === 'khong_cs' ? 'text.secondary' : `${tone}.dark`, fontWeight: 600, minHeight: 22 }}/>;
}
export function Heading({ title, description, actions }: { title: string; description?: string; actions?: ReactNode }) { return <PageHeader title={title} actions={actions}>{description}</PageHeader>; }
export function Panel({ title, children, action }: { title?: string; children: ReactNode; action?: ReactNode }) { return <Paper component="section" variant="outlined" sx={{ p: { xs: 1.75, sm: 2 }, minWidth: 0, borderRadius: 2 }}>{(title || action) && <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1} mb={1.5}><Typography component="h2" variant="h6">{title}</Typography>{action}</Stack>}{children}</Paper>; }
export function QueryState({ pending, error, retry }: { pending?: boolean; error?: Error | null; retry?: () => unknown }) {
  if (error instanceof CoreError && error.status === 401) return <Navigate to="/login" replace/>;
  if (error) return <Alert severity="error" action={retry && <Button color="inherit" onClick={() => { void retry(); }}>Thử lại</Button>}>{salesError(error)}</Alert>;
  if (pending) return <LoadingState/>;
  return null;
}
export interface Column<T> { label: string; render: (row: T) => ReactNode; right?: boolean; width?: string }
export function DataTable<T extends { id?: string; key?: string }>({ rows, columns, empty = 'Chưa có dữ liệu phù hợp. Thử đổi bộ lọc hoặc thêm hồ sơ mới.', label = 'Bảng dữ liệu', highlight }: { rows: T[]; columns: Column<T>[]; empty?: string; label?: string; highlight?: (row: T) => boolean }) {
  const { ref, overflow } = useOverflow();
  if (!rows.length) return <EmptyState title={empty}/>;
  return <Box ref={ref} {...(overflow && { tabIndex: 0, role: 'region', 'aria-label': label + ' (cuộn ngang)' })} sx={{ minWidth: 0, overflowX: 'auto' }}><Table size="small" aria-label={label} sx={{
    tableLayout: columns.some(column => column.width) ? 'fixed' : 'auto',
    '& th': { whiteSpace: 'normal' }, '& td': { overflowWrap: 'break-word', verticalAlign: 'middle' }, '& td[align="right"]': { fontVariantNumeric: 'tabular-nums' },
    '@media(max-width:700px)': {
      '& thead': { display: 'none' },
      '& tr': { display: 'grid', py: 1, borderBottom: '1px solid', borderColor: 'divider' },
      '& td': { display: 'grid', gridTemplateColumns: '110px minmax(0,1fr)', gap: 1, border: 0, py: .5, textAlign: 'left' },
      '& td::before': { content: 'attr(data-label)', color: 'text.secondary', fontSize: 12 },
    },
  }}>
    <TableHead><TableRow>{columns.map(c => <TableCell key={c.label} align={c.right ? 'right' : 'left'} sx={{ width: c.width }}>{c.label}</TableCell>)}</TableRow></TableHead>
    <TableBody>{rows.map((row, index) => <TableRow key={row.id || row.key || index} onClick={openRecordDetails}
      sx={[recordDetailsStyle, !!highlight?.(row) && { bgcolor: alpha(color.danger, .035) }]}>
      {columns.map(c => <TableCell key={c.label} data-label={c.label} align={c.right ? 'right' : 'left'}><Box component="div" sx={{ minWidth: 0 }}>{c.render(row)}</Box></TableCell>)}
    </TableRow>)}</TableBody>
  </Table></Box>;
}
export function Pager({ page, size, total, onPage, pending }: {
  page: number; size: number; total: number; onPage: (page: number) => void; pending?: boolean;
}) {
  return <Stack direction="row" alignItems="center" flexWrap="wrap" gap={1.5} mt={2}>
    <Typography variant="caption" color="text.secondary">{total} hồ sơ · Trang {page}/{Math.max(1, Math.ceil(total / size))}</Typography>
    <Stack direction="row" gap={1}>
      <Button disabled={pending || page <= 1} onClick={() => onPage(page - 1)}>Trước</Button>
      <Button disabled={pending || page * size >= total} onClick={() => onPage(page + 1)}>Sau</Button>
    </Stack>
  </Stack>;
}
export interface FieldSpec { name: string; label: string; type?: 'text' | 'email' | 'date' | 'money' | 'textarea' | 'select'; required?: boolean; options?: { value: string; label: string }[]; wide?: boolean; disabled?: boolean; helper?: string }
export function Fields({ specs, values, onChange }: { specs: FieldSpec[]; values: Record<string, string>; onChange: (name: string, value: string) => void }) { const fieldId=useId(); return <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', sm: 'repeat(2,minmax(0,1fr))' }, gap: 2 }}>{specs.map(s => <TextField key={s.name} id={fieldId+s.name} label={s.label} value={values[s.name] || ''} required={s.required} disabled={s.disabled} fullWidth select={s.type === 'select'} multiline={s.type === 'textarea'} minRows={s.type === 'textarea' ? 3 : undefined} type={s.type === 'email' || s.type === 'date' ? s.type : 'text'} helperText={s.helper || (s.type === 'money' ? 'VND · nhập số, dấu chấm cho phần thập phân' : undefined)} slotProps={{ inputLabel: s.type === 'date' ? { shrink: true } : undefined, htmlInput: { maxLength: s.type === 'textarea' ? 4000 : s.type === 'money' ? 21 : 500, inputMode: s.type === 'money' ? 'decimal' : undefined, pattern: s.type === 'money' ? '(0|[1-9][0-9]{0,17})([.][0-9]{1,2})?' : undefined } }} sx={{ gridColumn: s.wide ? '1/-1' : undefined, '& .MuiFormHelperText-root.Mui-disabled': { color: 'text.secondary' } }} onChange={e => onChange(s.name, e.target.value)}>{s.type === 'select' && [...(s.options?.some(option => option.value === '') ? [] : [<MenuItem key="empty" value="">Chọn {s.label.toLowerCase()}</MenuItem>]), ...(s.options || []).map(o => <MenuItem key={o.value} value={o.value}>{o.label}</MenuItem>)]}</TextField>)}</Box>; }
export const toValues = (input: object): Record<string, string> => Object.fromEntries(Object.entries(input).map(([k, v]) => [k, v == null ? '' : String(v)]));
export function useCommand(onSuccess?: () => unknown, mutationKey?: readonly unknown[]) { const cache = useQueryClient(); return useMutation({ mutationKey, mutationFn: ({ path, body, version, method = 'PUT' }: { path: string; body?: unknown; version?: number; method?: string }) => salesApi(path, method, body, version), onSuccess: async () => { await cache.invalidateQueries({ queryKey: ['sales'] }); onSuccess?.(); } }); }
export function CommandForm({ initial, specs, path, method = 'PUT', version, submit = 'Lưu thay đổi', onSaved, transform, continueInSession = false, onClose, closeLabel = 'Đóng biểu mẫu chăm sóc' }: { initial: Record<string, string>; specs: FieldSpec[]; path: string; method?: string; version?: number; submit?: string; onSaved?: () => unknown; transform?: (v: Record<string, string>) => unknown; continueInSession?: boolean; onClose?: () => void; closeLabel?: string }) {
  const form = useFormContinuation(initial, version, continueInSession ? `${method}:${path}` : undefined);
  const command = useCommand(() => { form.clear(); onSaved?.(); }, form.key);
  const savingElsewhere = useIsMutating({ mutationKey: form.key, exact: true, predicate: () => !!form.key });
  const pending = command.isPending || savingElsewhere > 0;
  return <Stack component="form" spacing={2} onSubmit={(event: FormEvent) => {
    event.preventDefault();
    if (pending || form.changedOnServer) return;
    command.mutate({ path, method, version: form.baseVersion, body: transform ? transform(form.values) : form.values });
  }}>
    {continueInSession && <Typography variant="caption" color="text.secondary">Nội dung chưa lưu được giữ khi đóng biểu mẫu trong phiên này.</Typography>}
    {form.changedOnServer && <Alert severity="warning" action={<Button onClick={form.reset}>Nạp dữ liệu mới</Button>}>Hồ sơ đã thay đổi trên máy chủ. Đối chiếu phần đang nhập trước khi nạp lại.</Alert>}
    <Box component="fieldset" disabled={pending} sx={{ border: 0, p: 0, m: 0, minWidth: 0 }}>
      <Fields specs={specs} values={form.values} onChange={(key, value) => form.setValues(old => ({ ...old, [key]: value }))}/>
    </Box>
    {command.isError && <QueryState error={command.error}/>}
    <Stack direction="row" flexWrap="wrap" gap={1}>
      <Button type="submit" variant="contained" color={continueInSession ? 'success' : 'primary'} disabled={pending || form.changedOnServer}>{pending ? 'Đang lưu…' : submit}</Button>
      {onClose && <Button type="button" variant="outlined" onClick={onClose} disabled={pending}>{closeLabel}</Button>}
      {command.isSuccess && <Typography role="status" color="success.main" alignSelf="center">Đã lưu từ máy chủ</Typography>}
    </Stack>
  </Stack>;
}
export function useNames() {
  const lookup = useLookups();
  return {
    lookup,
    person: (id?: string | null) => {
      if (!id || id === '00000000-0000-0000-0000-000000000000') return 'Chưa phân công';
      const data = lookup.data;
      if (data?.currentUser.id === id) return data.currentUser.displayName;
      return data?.people.find(p => p.id === id)?.displayName
        || data?.historicalPeople?.find(p => p.id === id)?.displayName
        || 'Nhân sự chưa xác định';
    },
    company: (id: string) => lookup.data?.companies.find(c => c.id === id)?.code || 'Công ty',
    unit: (id?: string | null) => lookup.data?.units.find(u => u.id === id)?.name || 'Toàn công ty',
  };
}
export function HistoryPanel({ kind, id, cares = [], onShowAll }: {
  kind: 'customers' | 'opportunities'; id: string; cares?: Care[]; onShowAll?: () => void;
}) {
  const [page, setPage] = useState(1);
  const { person } = useNames();
  const size = onShowAll ? 4 : 20;
  const query = useSalesQuery<Page<History>>(['history', kind, id, page, size], `/${kind}/${id}/history?page=${page}&size=${size}`);
  const rows = query.data?.items;
  const careById = new Map(cares.map(care => [care.id, care]));
  return <Panel title="Lịch sử hoạt động" action={onShowAll && !!query.data?.total
    ? <Button onClick={onShowAll} size="small">Xem toàn bộ ({query.data.total})</Button>
    : undefined}>
    <QueryState pending={query.isPending} error={query.error} retry={query.refetch}/>
    {rows?.length === 0 && <Typography variant="body2" color="text.secondary">Chưa có hoạt động được ghi nhận.</Typography>}
    {!!rows?.length && <Box component="ol" aria-label="Các hoạt động" sx={{ listStyle: 'none', p: 0, pl: 2.25, ml: .75, my: 0, borderLeft: '2px solid ' + color.line }}>
      {rows.map(entry => {
        const action = entry.newStage ? `${stageLabels[entry.previousStage] || 'Tạo mới'} → ${stageLabels[entry.newStage] || entry.newStage}` : historyActions[entry.action] || entry.action || 'Cập nhật hồ sơ';
        const care = entry.action === 'care_saved' || entry.action === 'care_completed' ? careById.get(entry.text) : undefined;
        const content = care?.content || (/^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(entry.text) ? '' : historyText(entry.text));
        return <Box component="li" key={entry.id} sx={{
          position: 'relative', pb: 1.75, '&:last-child': { pb: 0 },
          '&::before': { content: '""', position: 'absolute', left: -24, top: 13, width: 9, height: 9,
            bgcolor: 'primary.main', border: '2px solid white', boxShadow: '0 0 0 1px ' + color.lineStrong, borderRadius: '50%' },
        }}>
          <Box sx={{ bgcolor: color.sunken, borderRadius: 1.25, px: 1.5, py: 1, overflowWrap: 'anywhere' }}>
            <Stack direction="row" gap={{ xs: .5, sm: 1.5 }} flexWrap="wrap" alignItems="baseline">
              <Typography component="strong" variant="body2" fontWeight={700}>{action}{care?.type ? ' · ' + care.type : ''}</Typography>
              <Typography component="time" dateTime={entry.businessDate} variant="caption" color="text.secondary">{businessDate(entry.businessDate)}</Typography>
              <Typography variant="caption" color="text.secondary">{entry.actorLabel || person(entry.actorId)}</Typography>
            </Stack>
            {content && <Typography variant="body2" sx={{ mt: .5, whiteSpace: 'pre-wrap' }}>{care && 'Nội dung hiện tại: '}{content}</Typography>}
            {care?.nextAction && <Typography variant="caption" display="block" color="text.secondary" mt={.5}>
              Kế hoạch hiện tại: {care.nextAction}{care.nextDate && ' · ' + businessDate(care.nextDate)}
            </Typography>}
          </Box>
        </Box>;
      })}
    </Box>}
    {!onShowAll && query.data && (query.data.total > size || page > 1) &&
      <Pager page={page} size={size} total={query.data.total} onPage={setPage}/>}
  </Panel>;
}
export function RecordActions({ kind, id, companyId, businessUnitId, version, caps, ownerId }: { kind: 'customers' | 'opportunities'; id: string; companyId: string; businessUnitId: string | null; version: number; caps: Capabilities; ownerId: string | null }) {
  const [action, setAction] = useState<'reassign' | 'archive' | null>(null); const [baseVersion,setBaseVersion]=useState(version); const [reason, setReason] = useState(''); const [owner, setOwner] = useState(''); const lookup = useLookups(); const command = useCommand(() => { setAction(null); setReason(''); });
  const me = lookup.data?.currentUser;
  const take = caps.canReassign && me?.role === 'sale';
  const options = lookup.data ? ownersForScope(lookup.data, companyId, businessUnitId).filter(person => person.value !== ownerId) : [];
  return <><Stack direction="row" gap={1} flexWrap="wrap">{take && <Button variant="contained" loading={command.isPending && !action} onClick={() => command.mutate({ path: `/${kind}/${id}/reassign`, method: 'POST', version, body: { ownerId: me.id, reason: '' } })}>Nhận xử lý</Button>}
    {caps.canReassign && !take && <Button disabled={!options.length} onClick={() => { command.reset(); setBaseVersion(version); setOwner(''); setAction('reassign'); }}>Phân công lại</Button>}{(caps.canArchive || caps.canRestore) && <Button color={caps.canRestore ? 'primary' : 'error'} onClick={() => { command.reset(); setBaseVersion(version); setAction('archive'); }}>{caps.canRestore ? 'Khôi phục hồ sơ' : 'Lưu trữ hồ sơ'}</Button>}</Stack>{!action && <QueryState error={command.error}/>}<Dialog open={!!action} onClose={() => { if (!command.isPending) setAction(null); }} fullWidth maxWidth="sm"><DialogTitle>{action === 'reassign' ? 'Phân công lại người phụ trách' : caps.canRestore ? 'Khôi phục hồ sơ' : 'Lưu trữ hồ sơ'}</DialogTitle><Box component="form" onSubmit={e => { e.preventDefault(); command.mutate({ path: `/${kind}/${id}/${action}`, method: 'POST', version:baseVersion, body: action === 'reassign' ? { ownerId: owner, reason } : { archived: !caps.canRestore, reason } }); }}><DialogContent><Stack gap={2}>{action === 'reassign' && <Fields values={{ owner }} onChange={(_, v) => setOwner(v)} specs={[{ name: 'owner', label: 'Người phụ trách mới', required: true, type: 'select', options }]}/>}<TextField label="Lý do" value={reason} required fullWidth multiline minRows={2} slotProps={{ htmlInput: { minLength: 10, maxLength: 4000 } }} helperText="Ít nhất 10 ký tự. Thao tác được ghi lịch sử." onChange={e => setReason(e.target.value)}/><QueryState error={command.error}/></Stack></DialogContent><DialogActions><Button onClick={() => setAction(null)} disabled={command.isPending}>Hủy</Button><Button type="submit" variant="contained" disabled={command.isPending}>Xác nhận</Button></DialogActions></Box></Dialog></>;
}
/** The exact amount, or a compact one with the exact amount on hover when it is too long for a list or tile (from 1.000 tỷ). */
export function Money({ value }: { value?: string | null }) {
  const exact = money(value);
  return value && exact.length > 19 ? <span title={exact}>{compactMoney(value)}</span> : <>{exact}</>;
}
export function DetailLink({ to, children, onNavigate }: { to: string; children: ReactNode; onNavigate?: () => void }) { return <Button component={RouterLink} to={to} data-record-detail onClick={onNavigate} sx={{ justifyContent: 'flex-start', textAlign: 'left', p: 0, minHeight: 32, fontWeight: 600, lineHeight: 1.5 }}>{children}</Button>; }
