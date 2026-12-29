import { useEffect, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Box, Button, Paper, Stack, TextField, Typography } from '@mui/material';
import { DetailDrawer } from '../procurement/shared';
import { DataTable, EmptyState, ErrorState, Facts, FilterBar, PageHeader, StatusIndicator } from '../ui';
import { actionLabel, auditActions, auditModules, outcomes, when } from './audit-labels';
import { errorText, roleLabel } from './model';
import { useAuditSearch, type AuditItem } from './queries';

const fieldNames: Record<string, string> = { Role: 'Vai trò', Active: 'Hoạt động', Memberships: 'Phạm vi', Scopes: 'Phạm vi', Enabled: 'Được dùng', Permissions: 'Quyền', Name: 'Tên', Code: 'Mã', Note: 'Ghi chú', Error: 'Lỗi', Before: 'Trước', After: 'Sau' };
const title = (key: string) => key[0].toUpperCase() + key.slice(1);
const label = (key: string) => fieldNames[title(key)] ?? key;
function show(key: string, value: unknown): string {
  if (value === null || value === undefined || value === '') return '—';
  if (typeof value === 'boolean') return value ? 'Có' : 'Không';
  if (title(key) === 'Role' && typeof value === 'string') return roleLabel(value);
  if (Array.isArray(value)) return value.length ? value.map(item => typeof item === 'object' ? JSON.stringify(item) : String(item)).join('\n') : 'Không có';
  return typeof value === 'object' ? JSON.stringify(value) : typeof value === 'string' || typeof value === 'number' ? String(value) : '—';
}
const record = (value: unknown): Record<string, unknown> | undefined => value && typeof value === 'object' && !Array.isArray(value) ? value as Record<string, unknown> : undefined;
const startOf = (day: string) => day && new Date(day + 'T00:00:00+07:00').toISOString();
const endOf = (day: string) => day && new Date(new Date(day + 'T00:00:00+07:00').getTime() + 86_400_000).toISOString();

export default function AuditPage() {
  const [params, setParams] = useSearchParams();
  const [detail, setDetail] = useState<AuditItem>();
  const [text, setText] = useState(params.get('q') ?? '');
  const page = Math.max(1, Number(params.get('page')) || 1);
  const size = [25, 50, 100].includes(Number(params.get('size'))) ? Number(params.get('size')) : 25;
  const values = Object.fromEntries(['module', 'outcome', 'action', 'actorId'].map(key => [key, params.get(key) ?? '']));
  const query = new URLSearchParams({ page: String(page), size: String(size) });
  for (const [key, value] of Object.entries({ q: params.get('q') ?? '', ...values, from: startOf(params.get('from') ?? ''), to: endOf(params.get('to') ?? '') })) if (value) query.set(key, value);
  const audit = useAuditSearch(query);
  const patch = (changes: Record<string, string>) => setParams(previous => { for (const [key, value] of Object.entries({ page: '', ...changes })) if (value) previous.set(key, value); else previous.delete(key); return previous; }, { replace: true, preventScrollReset: true });
  useEffect(() => {
    if (text.trim() === (params.get('q') ?? '')) return;
    const timer = window.setTimeout(() => patch({ q: text.trim() }), 350);
    return () => window.clearTimeout(timer);
  });
  const details = record(detail?.details);
  const before = record(details?.before ?? details?.Before);
  const after = record(details?.after ?? details?.After);
  const other = Object.entries(details ?? {}).filter(([key]) => !(before && after && ['Before', 'After'].includes(title(key))));
  const day = (key: 'from' | 'to', name: string) => <TextField key={key} type="date" label={name} value={params.get(key) ?? ''} onChange={event => patch({ [key]: event.target.value })} slotProps={{ inputLabel: { shrink: true } }}/>;
  return <Stack gap={2}>
    <PageHeader title="Nhật ký quản trị">Lịch sử chỉ đọc trong phạm vi bạn quản lý.</PageHeader>
    {audit.error && <ErrorState message={errorText(audit.error)} retry={() => audit.refetch()}/>}
    <Paper variant="outlined" sx={{ borderRadius: 2 }}>
      <FilterBar search={{ label: 'Tìm trong nhật ký', placeholder: 'Người thực hiện, đối tượng, mã thao tác', value: text, onChange: setText }} values={values} onChange={(key, value) => patch({ [key]: value, ...(key === 'actorId' && { name: '' }) })}
        onClear={() => { setText(''); patch({ q: '', module: '', outcome: '', action: '', actorId: '', name: '', from: '', to: '' }); }} extra={[day('from', 'Từ ngày'), day('to', 'Đến ngày')]} filters={[
          { key: 'module', label: 'Phân hệ', options: Object.entries(auditModules).map(([id, name]) => ({ id, label: name })) },
          { key: 'outcome', label: 'Kết quả', options: Object.entries(outcomes).map(([id, value]) => ({ id, label: value.label })) },
          { key: 'action', label: 'Thao tác', advanced: true, options: Object.entries(auditActions).map(([id, name]) => ({ id, label: name })).sort((a, b) => a.label.localeCompare(b.label, 'vi')) },
          ...(values.actorId ? [{ key: 'actorId', label: 'Người thực hiện', options: [{ id: values.actorId, label: params.get('name') ?? audit.data?.items[0]?.actor?.name ?? 'Đang chọn' }] }] : []),
        ]}/>
      <DataTable label="Nhật ký quản trị" storageKey="audit" loading={audit.isPending} rows={audit.data?.items ?? []} rowKey={row => row.id} onOpen={setDetail} summary={audit.data && audit.data.total.toLocaleString('vi-VN') + ' sự kiện'}
        paging={{ page: page - 1, size, total: audit.data?.total ?? 0, sizes: [25, 50, 100], onPage: value => patch({ page: value ? String(value + 1) : '' }), onSize: value => patch({ size: String(value) }) }} columns={[
          { id: 'at', label: 'Thời gian', required: true, width: 140, render: row => when(row.at) },
          { id: 'actor', label: 'Người thực hiện', minWidth: 140, render: row => row.actor?.name ?? (row.action === 'login' ? 'Chưa xác định' : 'Hệ thống') },
          { id: 'action', label: 'Thao tác', required: true, minWidth: 190, render: row => <>{actionLabel(row.action)}<Typography variant="caption" color="text.secondary" display="block">{row.action}</Typography></> },
          { id: 'module', label: 'Phân hệ', render: row => auditModules[row.module] ?? row.module },
          { id: 'target', label: 'Đối tượng', minWidth: 150, render: row => row.target ?? '—' },
          { id: 'company', label: 'Công ty', hidden: true, render: row => row.company ?? '—' },
          { id: 'outcome', label: 'Kết quả', render: row => <StatusIndicator tone={outcomes[row.outcome]?.tone ?? 'neutral'}>{outcomes[row.outcome]?.label ?? row.outcome}</StatusIndicator> },
          { id: 'open', label: 'Chi tiết', required: true, align: 'right', render: row => <Button size="small" aria-label={'Xem chi tiết ' + actionLabel(row.action) + ' ' + when(row.at)} onClick={() => setDetail(row)}>Xem</Button> },
        ]} empty={<EmptyState title="Không có sự kiện phù hợp">Thử mở rộng khoảng ngày hoặc bỏ bớt bộ lọc.</EmptyState>}/>
    </Paper>
    <DetailDrawer open={Boolean(detail)} close={() => setDetail(undefined)} title={detail ? actionLabel(detail.action) : ''} subtitle={detail && when(detail.at)}>
      {detail && <Stack gap={2}>
        <Facts items={[['Người thực hiện', detail.actor?.name ?? 'Hệ thống'], ['Đối tượng', detail.target ?? '—'], ['Phân hệ', auditModules[detail.module] ?? detail.module], ['Công ty', detail.company ?? '—'],
          ['Kết quả', outcomes[detail.outcome]?.label ?? detail.outcome], ['Mã thao tác', detail.action]]}/>
        {before && after && <DataTable label="So sánh trước và sau" rows={[...new Set([...Object.keys(before), ...Object.keys(after)])]} rowKey={key => key} columns={[
          { id: 'field', label: 'Thông tin', render: key => label(key) }, { id: 'before', label: 'Trước', render: key => <Multiline>{show(key, before[key])}</Multiline> },
          { id: 'after', label: 'Sau', render: key => <Multiline strong={show(key, before[key]) !== show(key, after[key])}>{show(key, after[key])}</Multiline> }]}/>}
        {other.length > 0 && <Facts items={other.map(([key, value]) => [label(key), <Multiline key={key}>{show(key, value)}</Multiline>])}/>}
        {!details && <Typography color="text.secondary">Sự kiện này không lưu nội dung thay đổi.</Typography>}
        <Typography variant="caption" color="text.secondary">Mã tra cứu: {detail.correlationId}</Typography>
      </Stack>}
    </DetailDrawer>
  </Stack>;
}
const Multiline = ({ children, strong }: { children: string; strong?: boolean }) => <Box component="span" sx={{ whiteSpace: 'pre-line', overflowWrap: 'anywhere', fontWeight: strong ? 650 : 400 }}>{children}</Box>;
