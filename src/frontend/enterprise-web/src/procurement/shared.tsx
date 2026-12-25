import { useId, useRef, useState, type FormEvent, type ReactNode } from 'react';
import { Alert, Box, Button, Chip, Divider, Link, MenuItem, Paper, Stack, Table, TableBody, TableCell, TableContainer, TableHead, TableRow, TextField, Typography } from '@mui/material';
import { Link as RouterLink } from 'react-router-dom';
import { useIsMutating, useMutation, useQueryClient } from '@tanstack/react-query';
import LoadingState from '../LoadingState';
import { command, download, ProcurementError, type Choice, type Outcome, type Request } from './api';

export function PageHeader({ title, children, actions }: { title: string; children?: ReactNode; actions?: ReactNode }) {
  return <Stack component="header" direction={{ xs: 'column', sm: 'row' }} gap={1.25} justifyContent="space-between" alignItems={{ sm: 'center' }} sx={{ minWidth: 0 }}>
    <Stack gap={.35}><Typography component="h1" variant="h4" fontWeight={800}>{title}</Typography>
      {children && <Typography variant="body2" color="text.secondary">{children}</Typography>}</Stack>
    {actions && <Stack direction="row" flexWrap="wrap" gap={1}>{actions}</Stack>}
  </Stack>;
}

export function Section({ title, children }: { title: string; children: ReactNode }) {
  const id = useId();
  return <Paper component="section" aria-labelledby={id} variant="outlined" sx={{ borderRadius: 2, overflow: 'hidden', minWidth: 0 }}>
    <Typography id={id} component="h2" variant="h6" fontWeight={750} sx={{ px: { xs: 1.5, md: 2 }, py: 1.25 }}>{title}</Typography>
    <Divider/><Stack spacing={1.5} sx={{ p: { xs: 1.5, md: 2 } }}>{children}</Stack>
  </Paper>;
}

export function Pending({ loading, error, retry }: { loading?: boolean; error?: Error | null; retry?: () => void }) {
  if (loading) return <LoadingState compact label="Đang tải dữ liệu mua hàng"/>;
  if (!error) return null;
  return <Alert severity="error" action={error instanceof ProcurementError && error.status === 401
    ? <Button component={RouterLink} to="/login" color="inherit">Đăng nhập lại</Button>
    : retry && <Button color="inherit" onClick={retry}>Tải lại</Button>}>{error.message}</Alert>;
}

export function Register<T>({ title, rows, headings, render, rowKey }: {
  title: string; rows: T[]; headings: string[]; render: (row: T) => ReactNode[]; rowKey: (row: T) => string;
}) {
  if (!rows.length) return <Alert severity="info" variant="outlined">Chưa có dữ liệu trong phạm vi này.</Alert>;
  return <TableContainer sx={{ border: 1, borderColor: 'divider', borderRadius: 1.5 }} tabIndex={0} role="region" aria-label={title}>
    <Table size="small" aria-label={title}><TableHead><TableRow sx={{ bgcolor: 'action.hover' }}>
      {headings.map(label => <TableCell key={label} sx={{ fontWeight: 750, whiteSpace: 'nowrap' }}>{label}</TableCell>)}
    </TableRow></TableHead><TableBody>{rows.map(row => <TableRow hover key={rowKey(row)}>
      {render(row).map((cell, index) => <TableCell key={headings[index]}>{cell ?? '—'}</TableCell>)}
    </TableRow>)}</TableBody></Table>
  </TableContainer>;
}

export function Pagination({ offset, count, change, size = 25 }: { offset: number; count: number; change: (value: number) => void; size?: number }) {
  if (count <= size) return null;
  return <Stack direction="row" justifyContent="flex-end" alignItems="center" gap={1}>
    <Typography variant="body2" color="text.secondary">{offset + 1}–{Math.min(offset + size, count)} / {count}</Typography>
    <Button size="small" disabled={!offset} onClick={() => change(Math.max(0, offset - size))}>Trang trước</Button>
    <Button size="small" disabled={offset + size >= count} onClick={() => change(offset + size)}>Trang sau</Button>
  </Stack>;
}

export function Pick({ label, value, set, choices, all, disabled, required }: {
  label: string; value: string; set: (id: string) => void; choices: Choice[]; all?: string; disabled?: boolean; required?: boolean;
}) {
  return <TextField select size="small" margin="dense" label={label} value={value} onChange={e => set(e.target.value)}
    disabled={disabled} required={required} sx={{ minWidth: { xs: '100%', sm: 185 } }}>
    <MenuItem value="">{all ?? 'Chọn…'}</MenuItem>
    {choices.map(item => <MenuItem key={item.id} value={item.id}>{item.code && item.code !== item.name ? item.code + ' · ' : ''}{item.name}</MenuItem>)}
  </TextField>;
}

const statuses: Record<string, string> = {
  draft: 'Nháp', pending: 'Chờ duyệt', pricing: 'Chờ áp giá', approved: 'Đã duyệt', rejected: 'Từ chối',
  revoked: 'Đã thu hồi', archived: 'Đã lưu trữ', closed: 'Đã đóng', unresolved: 'Cần đối soát', late: 'Trễ',
  risk: 'Có rủi ro', done: 'Hoàn thành', empty: 'Chưa có dòng', open: 'Đang thực hiện', overdue: 'Quá hạn',
  soon: 'Sắp đến hạn', paid: 'Đã trả đủ', posted: 'Đã ghi chi', out: 'Hết hàng', low: 'Sắp hết', ok: 'Đủ tồn', none: 'Chưa có tồn',
};
export const statusLabel = (value: string | null | undefined) => value ? statuses[value] ?? value : '—';
export function Status({ value }: { value?: string | null }) {
  const color = value === 'approved' || value === 'done' || value === 'paid' || value === 'posted' ? 'success'
    : value === 'late' || value === 'overdue' || value === 'rejected' || value === 'out' ? 'error'
      : value === 'pending' || value === 'risk' || value === 'low' || value === 'soon' ? 'warning' : 'default';
  return <Chip size="small" color={color} variant={color === 'default' ? 'outlined' : 'filled'} label={statusLabel(value)}/>;
}

export const number = (value?: number | null) => value == null ? '—' : new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 8 }).format(value);
export const money = (value?: number | null) => value == null ? '—' : number(value) + ' ₫';
export const date = (value?: string | null) => !value ? '—' : value.slice(0, 10).split('-').reverse().join('/');
export const procLink = (to: string, text: ReactNode) => <Link component={RouterLink} to={to} underline="hover">{text}</Link>;
export const choice = (id: string, name: string): Choice => ({ id, name });

export function CommandForm({ label, request, children, disabled, confirm, inline, onDone }: {
  label: string; request: () => Request; children?: ReactNode; disabled?: boolean; confirm?: string; inline?: boolean; onDone?: (result: Outcome) => void;
}) {
  const cache = useQueryClient();
  const saving = useIsMutating({ mutationKey: ['procurement', 'command'] }) > 0;
  const intent = useRef<{ request: Request; key: string } | null>(null);
  const [asked, setAsked] = useState(false);
  const result = useMutation({
    mutationKey: ['procurement', 'command'],
    mutationFn: ({ request: payload, key }: { request: Request; key: string }) => command(payload, key),
    onSuccess: async outcome => {
      intent.current = null;
      await cache.invalidateQueries({ queryKey: ['procurement'] });
      onDone?.(outcome);
    },
  });

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (saving || disabled) return;
    if (confirm && !asked) { setAsked(true); return; }
    const payload = request();
    const previous = intent.current;
    const sameBody = payload.body instanceof File ? payload.body === previous?.request.body : JSON.stringify(payload.body) === JSON.stringify(previous?.request.body);
    if (!previous || payload.path !== previous.request.path || payload.method !== previous.request.method || !sameBody)
      intent.current = { request: payload, key: crypto.randomUUID() };
    setAsked(false);
    result.mutate(intent.current!);
  }

  return <Box component="form" onSubmit={submit} aria-busy={saving} sx={{ minWidth: 0 }}>
    <Stack spacing={1}>
      {children && <Stack direction={inline ? { xs: 'column', sm: 'row' } : 'column'} flexWrap="wrap" gap={1} alignItems={inline ? { sm: 'center' } : undefined}>{children}</Stack>}
      {asked && <Alert severity="warning" action={<Button color="inherit" onClick={() => setAsked(false)}>Hủy</Button>}>{confirm}</Alert>}
      <Button variant="contained" type="submit" disabled={disabled || saving} sx={{ alignSelf: 'flex-start' }}>
        {result.isPending ? 'Đang xử lý…' : asked ? 'Xác nhận ' + label.toLowerCase() : label}
      </Button>
      <Pending error={result.error} retry={result.error instanceof ProcurementError && [409, 412].includes(result.error.status)
        ? () => { void cache.invalidateQueries({ queryKey: ['procurement'] }); result.reset(); } : undefined}/>
      {result.isSuccess && <Alert severity="success" role="status">Đã lưu{result.data.state ? ' · ' + statusLabel(result.data.state) : ''}.</Alert>}
    </Stack>
  </Box>;
}

export function ExportButton({ path, name, disabled, children }: { path: string; name: string; disabled?: boolean; children?: ReactNode }) {
  const result = useMutation({ mutationFn: () => download(path, name) });
  return <Stack alignItems="flex-start" spacing={.5}><Button variant="outlined" disabled={disabled || result.isPending} onClick={() => result.mutate()}>{children ?? 'Xuất Excel'}</Button><Pending error={result.error}/></Stack>;
}
