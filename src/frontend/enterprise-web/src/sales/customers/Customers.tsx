import ListFilters from '../ListFilters';
import { useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { Link as RouterLink, Outlet, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { Alert, Box, Button, Chip, Collapse, Divider, Drawer, MenuItem, Stack, TextField, Typography } from '@mui/material';
import { salesApi, useCapabilities, useCatalogs, useLookups, useSalesQuery, queryString } from '../api';
import type { Customer, CustomerInput, Lookups, Page, Opportunity } from '../contracts';
import { DataTable, DetailLink, Fields, Heading, HistoryPanel, Pager, Panel, QueryState, RecordActions, sourceLabels, Stage, toValues, useNames, type FieldSpec } from '../shared';
import { businessDate, compactMoney, money } from '../money';

interface CustomerRow extends Pick<Customer, 'id' | 'name' | 'taxCode' | 'companyId' | 'ownerId' | 'industry' | 'region' | 'source'> {
  summary?: { phone: string; contactName: string; contactPhone: string; sourceDetail: string; open: number; openValue: string; won: number; overdue: boolean | null } | null;
}

export function scopeFields(lookups: Lookups, values: Record<string, string>, locked = false): FieldSpec[] {
  const owners = lookups.people.filter(p => p.role !== 'viewer' && p.companyId === values.companyId && (!p.businessUnitId || p.businessUnitId === values.businessUnitId));
  const unique = [...new Map(owners.map(p => [p.id, { value: p.id, label: p.displayName }])).values()];
  if (!unique.some(p => p.value === values.ownerId) && values.ownerId === lookups.currentUser.id) unique.push({ value: lookups.currentUser.id, label: lookups.currentUser.displayName });
  return [{ name: 'companyId', label: 'Công ty', required: true, disabled: locked, type: 'select', options: lookups.companies.map(c => ({ value: c.id, label: c.code })) }, { name: 'businessUnitId', label: 'Đơn vị kinh doanh', disabled: locked, type: 'select', options: [{ value: '', label: 'Toàn công ty' }, ...lookups.units.filter(b => b.companyId === values.companyId).map(b => ({ value: b.id, label: b.name }))] }, { name: 'ownerId', label: 'Người phụ trách', required: true, disabled: locked, type: 'select', options: unique }];
}
export function customerPayload(v: Record<string, string>): CustomerInput {
  return { companyId: v.companyId, businessUnitId: v.businessUnitId || null, ownerId: v.ownerId || null, name: v.name, taxCode: v.taxCode, phone: v.phone, address: v.address, industry: v.industry, region: v.region, source: v.source, sourceDetail: v.sourceDetail, contactName: v.contactName, contactPosition: v.contactPosition, contactPhone: v.contactPhone, email: v.email, note: v.note };
}
export default function Customers() {
  const [params, setParams] = useSearchParams();
  const page = Math.max(1, Number(params.get('page')) || 1);
  const [search, setSearch] = useState<string | null>(null);
  const sort = params.get('sort') || 'value';
  const [expanded, setExpanded] = useState(() => params.has('businessUnitId') || params.get('archived') === 'true' || sort !== 'value');
  const catalog = useCatalogs();
  const caps = useCapabilities();
  const names = useNames();
  const filters = { ...Object.fromEntries(params), page, size: 15, sort, includeSummary: true };
  const query = useSalesQuery<Page<CustomerRow>>(['customers', filters], '/customers' + queryString(filters));
  const filter = (key: string, value: string) => {
    const next = new URLSearchParams(params);
    if (value) next.set(key, value); else next.delete(key);
    next.delete('page');
    setParams(next);
  };
  const more = Number(params.has('businessUnitId')) + Number(params.get('archived') === 'true') + Number(sort !== 'value');
  return <Stack gap={2}>
    <Panel>
      <Stack gap={1.25}>
        <Heading title="Khách hàng" actions={<Stack direction="row" alignItems="center" flexWrap="wrap" gap={1}>
          <Stack component="form" direction="row" gap={.5} onSubmit={event => {
            event.preventDefault(); filter('search', (search ?? params.get('search') ?? '').trim()); setSearch(null);
          }}>
            <TextField label="Tìm khách hàng" placeholder="Tên, MST, điện thoại, liên hệ" value={search ?? params.get('search') ?? ''} onChange={event => setSearch(event.target.value)} sx={{ width: { xs: 185, sm: 235 } }}/>
            <Button type="submit" variant="outlined" sx={{ minWidth: 46 }}>Tìm</Button>
          </Stack>
          {([
            ['industry', 'Ngành nghề', catalog.data?.industries], ['region', 'Khu vực', catalog.data?.regions], ['source', 'Nguồn khách hàng', catalog.data?.sources],
          ] as const).map(([key, label, values]) => <TextField key={key} select label={label} value={params.get(key) || ''} onChange={event => filter(key, event.target.value)} sx={{ minWidth: 145, maxWidth: '100%' }}>
            <MenuItem value="">Tất cả</MenuItem>{values?.map(value => <MenuItem key={value} value={value}>{key === 'source' ? sourceLabels[value] || value : value}</MenuItem>)}
          </TextField>)}
          {caps.data?.canCreate && <Button variant="contained" color="success" component={RouterLink} to={{ pathname: 'new', search: params.toString() }}>Thêm khách hàng</Button>}
        </Stack>}/>
        <Stack direction="row" gap={1.5} alignItems="center" justifyContent="space-between" flexWrap="wrap">
          <Typography variant="body2" color="text.secondary">{query.data ? `${query.data.total} khách hàng` : ''}</Typography>
          <Button aria-expanded={expanded} aria-controls="customer-filters" variant={more ? 'outlined' : 'text'} onClick={() => setExpanded(!expanded)}>Bộ lọc khác{more ? ` (${more})` : ''}</Button>
        </Stack>
        <Collapse in={expanded} id="customer-filters">
          <Stack direction="row" flexWrap="wrap" gap={1}>
            <ListFilters kind="customer-scope"/>
            <TextField select label="Trạng thái hồ sơ" value={params.get('archived') || 'false'} onChange={event => filter('archived', event.target.value === 'true' ? 'true' : '')} sx={{ minWidth: 170 }}>
              <MenuItem value="false">Đang sử dụng</MenuItem><MenuItem value="true">Đã lưu trữ</MenuItem>
            </TextField>
            <TextField select label="Sắp xếp" value={sort} onChange={event => filter('sort', event.target.value === 'value' ? '' : event.target.value)} sx={{ minWidth: 175 }}>
              <MenuItem value="value">Giá trị đang theo</MenuItem><MenuItem value="name">Tên A–Z</MenuItem><MenuItem value="-name">Tên Z–A</MenuItem><MenuItem value="created">Mới tạo gần đây</MenuItem>
            </TextField>
          </Stack>
        </Collapse>
        <QueryState pending={query.isPending} error={query.error} retry={query.refetch}/>
        {query.data && <>
          <DataTable rows={query.data.items} label="Danh sách khách hàng" highlight={row => row.summary?.overdue === true} columns={[
            { label: 'Tên công ty', render: row => <><DetailLink to={row.id + queryString(Object.fromEntries(params))}>{row.name}</DetailLink>
              <Typography variant="caption" display="block" color="text.secondary">{[row.summary?.contactName, row.summary?.contactPhone].filter(Boolean).join(' · ')}</Typography>
              {row.summary?.overdue && <Typography variant="caption" color="error.dark">Có cơ hội quá hạn hoặc chậm</Typography>}</> },
            { label: 'Đơn vị', render: row => <Chip label={names.company(row.companyId)} size="small" sx={{ bgcolor: 'primary.light', color: 'primary.dark', fontWeight: 600 }}/> },
            { label: 'Mã số thuế', render: row => <Box component="span" sx={{ whiteSpace: 'nowrap' }}>{row.taxCode || '—'}</Box> },
            { label: 'Điện thoại', render: row => <Box component="span" sx={{ whiteSpace: 'nowrap' }}>{row.summary?.phone || '—'}</Box> },
            { label: 'Ngành nghề', render: row => row.industry || '—' },
            { label: 'Khu vực', render: row => row.region || '—' },
            { label: 'Nguồn', render: row => <>{sourceLabels[row.source] || row.source || '—'}{row.summary?.sourceDetail && <Typography variant="caption" display="block" color="text.secondary">{row.summary.sourceDetail}</Typography>}</> },
            { label: 'Sale phụ trách', render: row => names.person(row.ownerId) },
            { label: 'Đang theo', right: true, render: row => row.summary?.open ?? '—' },
            { label: 'Giá trị', right: true, render: row => row.summary ? <Box component="span" sx={{ whiteSpace: 'nowrap' }} title={money(row.summary.openValue)}>{compactMoney(row.summary.openValue)}</Box> : '—' },
            { label: 'Đã trúng', right: true, render: row => row.summary?.won ?? '—' },
          ]}/>
          {query.data.total > 15 && <Pager page={page} size={15} total={query.data.total} onPage={value => { const next = new URLSearchParams(params); next.set('page', String(value)); setParams(next); }}/>}
        </>}
      </Stack>
    </Panel>
    <Outlet/>
  </Stack>;
}
export function CustomerDrawer({ create = false }: { create?: boolean }) {
  const { id = '' } = useParams(); const navigate = useNavigate(); const [params] = useSearchParams(); const [editing, setEditing] = useState(create); const lookup = useLookups(); const catalogs = useCatalogs(); const caps = useCapabilities(create ? undefined : 'customers', create ? undefined : id);
  const customer = useSalesQuery<Customer>(['customer', id], '/customers/' + id, !create); const related = useSalesQuery<Page<Opportunity>>(['customer-opportunities', id], '/opportunities' + queryString({ customerId: id, page: 1, size: 10 }), !create);
  const close = () => navigate({ pathname: '/sales/customers', search: params.toString() }); const d = customer.data;
  if (create && !caps.data) return <QueryState pending error={caps.error}/>;
  if (create && !caps.data?.canCreate) return <Alert severity="error">Bạn chỉ có quyền xem; không thể tạo khách hàng.</Alert>;
  return <Drawer anchor="right" open onClose={close} slotProps={{ paper: { sx: { width: { xs: '100%', md: 760 }, bgcolor: 'background.default' } } }}><Stack sx={{ minHeight: '100%' }}><Box sx={{ p: 2, bgcolor: 'white', borderBottom: '1px solid', borderColor: 'divider', position: 'sticky', top: 0, zIndex: 2 }}><Stack direction="row" justifyContent="space-between" alignItems="center" gap={1}><Typography variant="h6" component="h2">{create ? 'Thêm khách hàng' : d?.name || 'Chi tiết khách hàng'}</Typography><Button onClick={close}>Đóng</Button></Stack>{d && <Typography variant="caption" color="text.secondary">{d.taxCode} · {businessDate(d.updatedAt)}</Typography>}</Box><Stack gap={2} p={2}><QueryState pending={lookup.isPending || catalogs.isPending || (!create && customer.isPending)} error={customer.error || lookup.error || catalogs.error}/>{lookup.data && catalogs.data && (create || d) && (editing ? <CustomerEditor customer={d} lookups={lookup.data} catalogs={catalogs.data} onSaved={() => { if (create) close(); else setEditing(false); }}/>: d && <><Panel title="Thông tin khách hàng" action={caps.data?.canEdit && <Button onClick={() => setEditing(true)}>Sửa khách hàng</Button>}><Box component="dl" sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', sm: '1fr 1fr' }, gap: 2, m: 0 }}>{[['Mã số thuế', d.taxCode], ['Điện thoại', d.phone], ['Địa chỉ', d.address], ['Lĩnh vực', d.industry], ['Khu vực', d.region], ['Nguồn', sourceLabels[d.source]], ['Chi tiết nguồn', d.sourceDetail], ['Đầu mối liên hệ', d.contactName], ['Chức vụ', d.contactPosition], ['Điện thoại liên hệ', d.contactPhone], ['Email', d.email], ['Ghi chú', d.note]].map(([label, value]) => <Box key={label} sx={{ minWidth: 0, overflowWrap: 'anywhere' }}><Typography component="dt" variant="caption" color="text.secondary">{label}</Typography><Typography component="dd" sx={{ m: 0, fontSize: 14 }}>{value || '—'}</Typography></Box>)}</Box><Divider sx={{ my: 2 }}/>{caps.data && <RecordActions kind="customers" id={d.id} ownerId={d.ownerId} version={d.version} caps={caps.data}/>}</Panel><Panel title="Cơ hội liên quan" action={<Button component={RouterLink} to={'/sales/opportunities?customerId=' + d.id}>Xem tất cả</Button>}><QueryState pending={related.isPending} error={related.error}/>{related.data && <DataTable rows={related.data.items} columns={[{ label: 'Cơ hội', render: o => <DetailLink to={'/sales/opportunities/' + o.id}>{o.name}</DetailLink> }, { label: 'Giai đoạn', render: o => <Stage value={o.stage}/> }, { label: 'Giá trị', render: o => money(o.value), right: true }]}/>}</Panel><HistoryPanel kind="customers" id={d.id}/></>)}{editing && !create && <Button onClick={() => { setEditing(false); void customer.refetch(); }}>Đóng biểu mẫu, tải bản mới để đối chiếu</Button>}</Stack></Stack></Drawer>;
}
function CustomerEditor({ customer, lookups, catalogs, onSaved }: { customer?: Customer; lookups: Lookups; catalogs: { sources: string[]; industries: string[]; regions: string[] }; onSaved: () => void }) {
  const [version] = useState(customer?.version); const [values, setValues] = useState<Record<string, string>>(() => customer ? toValues(customerPayload(toValues(customer))) : { companyId: lookups.companies[0]?.id || '', businessUnitId: lookups.units.some(b => b.id === lookups.people.find(p => p.id === lookups.currentUser.id)?.businessUnitId) ? lookups.people.find(p => p.id === lookups.currentUser.id)?.businessUnitId || '' : '', ownerId: lookups.currentUser.id, name: '', taxCode: '', phone: '', address: '', industry: '', region: '', source: '', sourceDetail: '', contactName: '', contactPosition: '', contactPhone: '', email: '', note: '' });
  const specs: FieldSpec[] = [{ name: 'name', label: 'Tên khách hàng', required: true, wide: true }, { name: 'taxCode', label: 'Mã số thuế', required: true }, { name: 'phone', label: 'Điện thoại', required: true }, ...scopeFields(lookups, values, !!customer), { name: 'industry', label: 'Lĩnh vực', required: true, type: 'select', options: [...new Set([...catalogs.industries, values.industry].filter(Boolean))].map(s => ({ value: s, label: s })) }, { name: 'region', label: 'Khu vực', required: true, type: 'select', options: [...new Set([...catalogs.regions, values.region].filter(Boolean))].map(s => ({ value: s, label: s })) }, { name: 'source', label: 'Nguồn khách hàng', required: true, type: 'select', options: catalogs.sources.map(s => ({ value: s, label: sourceLabels[s] || s })) }, { name: 'sourceDetail', label: 'Chi tiết nguồn / website' }, { name: 'address', label: 'Địa chỉ', required: true, wide: true }, { name: 'contactName', label: 'Đầu mối liên hệ', required: true }, { name: 'contactPosition', label: 'Chức vụ', required: true }, { name: 'contactPhone', label: 'Điện thoại liên hệ', required: true }, { name: 'email', label: 'Email', required: true, type: 'email' }, { name: 'note', label: 'Ghi chú', type: 'textarea', wide: true }];
  // Scope controls affect option lists before submission; payload remains the explicit CustomerInput contract.
  return <Panel title={customer ? 'Sửa thông tin khách hàng' : 'Thông tin khách hàng mới'}><CustomerEditForm initial={values} specs={specs} version={version} path={'/customers' + (customer ? '/' + customer.id : '')} create={!customer} onSaved={onSaved} scopeChange={(k, v) => setValues(old => ({ ...old, [k]: v }))}/></Panel>;
}
function CustomerEditForm({ initial, specs, version, path, create, onSaved, scopeChange }: { initial: Record<string, string>; specs: FieldSpec[]; version?: number; path: string; create: boolean; onSaved: () => void; scopeChange: (k: string, v: string) => void }) {
  // Keep the submitted version fixed for the life of this editor, including background refetches.
  const [values, setValues] = useState(initial); const [error, setError] = useState<Error | null>(null); const [pending, setPending] = useState(false); const cache = useQueryClient();
  return <Stack component="form" gap={2} onSubmit={async e => { e.preventDefault(); setPending(true); setError(null); try { await salesApi(path, create ? 'POST' : 'PUT', customerPayload(values), version); await cache.invalidateQueries({ queryKey: ['sales'] }); onSaved(); } catch (err) { setError(err instanceof Error ? err : new Error('Không lưu được dữ liệu')); } finally { setPending(false); } }}><Fields specs={specs} values={values} onChange={(k, v) => { setValues(old => ({ ...old, [k]: v, ...(k === 'companyId' ? { businessUnitId: '' } : {}) })); scopeChange(k, v); }}/><QueryState error={error}/><Button type="submit" variant="contained" disabled={pending}>{pending ? 'Đang lưu…' : create ? 'Tạo khách hàng' : 'Lưu khách hàng'}</Button>{error && <Alert severity="info">Nội dung nhập vẫn được giữ. Không có thay đổi nào được ghi đè khi yêu cầu thất bại.</Alert>}</Stack>;
}
