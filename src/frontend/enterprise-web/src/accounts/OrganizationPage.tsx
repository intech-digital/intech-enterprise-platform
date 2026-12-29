import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link as RouterLink, useSearchParams } from 'react-router-dom';
import { Alert, Box, Button, FormControlLabel, Link, MenuItem, Paper, Stack, Switch, TextField, Typography } from '@mui/material';
import { coreApi, type Company, type Unit } from '../core-api';
import { useWorkspace } from '../procurement/api';
import { DetailDrawer, FormGrid } from '../procurement/shared';
import { normalizeVietnamese } from '../sales/liveFilters';
import LoadingState from '../LoadingState';
import { useSession } from '../session';
import { Card, DataTable, EmptyState, ErrorState, Facts, FilterBar, PageHeader, StatusIndicator, useToast, type Column } from '../ui';
import { accountUrl, errorText, roleLabel, type DirectoryUser } from './model';
import { OrganizationTabs } from './OrganizationTabs';
import { useAccountDirectory, useOrganizations } from './queries';

type Entry = { id: string; companyId: string; code: string; name: string; active: boolean };
type Kind = 'companies' | 'units';
type Draft = { id?: string; version?: number; kind: Kind; companyId: string; code: string; name: string; line: string; location: string; active: boolean };
const State = ({ active }: { active: boolean }) => <StatusIndicator tone={active ? 'success' : 'neutral'}>{active ? 'Đang hoạt động' : 'Ngừng hoạt động'}</StatusIndicator>;
const isUnit = (row: Company | Unit): row is Unit => 'companyId' in row;

export default function OrganizationPage() {
  const [params, setParams] = useSearchParams();
  const cache = useQueryClient();
  const toast = useToast();
  const session = useSession().data;
  const actor = session?.user.id;
  const { companies, units } = useOrganizations();
  const users = useAccountDirectory(session?.administration?.users === true);
  const departments = useQuery({ queryKey: ['organization-directory', actor, 'department'], queryFn: () => coreApi<Entry[]>('/api/core/organization-directory/department') });
  const workspace = useWorkspace();
  const [viewing, view] = useState<Company | Unit>();
  const [draft, setDraft] = useState<Draft>();
  const mode = params.get('view') === 'units' ? 'units' : params.get('view') === 'companies' ? 'companies' : 'tree';
  const director = session?.user.role === 'director';
  const canManage = (id: string) => director || session?.memberships.some(row => row.companyId === id && row.businessUnitId === null) === true;
  const all = companies.data ?? [];
  const allUnits = units.data ?? [];
  const companyName = (id: string) => all.find(row => row.id === id)?.name ?? 'Ngoài phạm vi hiển thị';
  const members = (row: Company | Unit) => (users.data ?? []).filter(user => user.active && user.memberships.some(grant => isUnit(row) ? grant.businessUnitId === row.id : grant.companyId === row.id));
  const projects = (row: Company | Unit) => workspace.data?.projects.filter(project => isUnit(row) ? project.businessUnitId === row.id : project.companyId === row.id).length;
  const save = useMutation({ mutationFn: (value: Draft) => coreApi('/api/core/' + value.kind + (value.id ? '/' + value.id : ''), value.id ? 'PUT' : 'POST',
    value.kind === 'companies' ? { code: value.code, name: value.name, active: value.active } : { companyId: value.companyId, code: value.code, name: value.name, line: value.line, location: value.location, active: value.active }, value.version),
  onSuccess: async () => { setDraft(undefined); toast('Đã lưu cơ cấu tổ chức.'); await Promise.all([['companies'], ['units'], ['account-companies'], ['account-units'], ['administration-summary']].map(queryKey => cache.invalidateQueries({ queryKey }))); } });
  const edit = (kind: Kind, row?: Company | Unit, companyId = '') => { save.reset(); view(undefined); setDraft({ id: row?.id, version: row?.version, kind, code: row?.code ?? '', name: row?.name ?? '', active: row?.active ?? true,
    companyId: row && isUnit(row) ? row.companyId : companyId, line: row && isUnit(row) ? row.line : '', location: row && isUnit(row) ? row.location : '' }); };
  const values = { company: params.get('company') ?? '', state: params.get('state') ?? '' };
  const search = params.get('q') ?? '';
  const term = normalizeVietnamese(search.trim());
  const patch = (changes: Record<string, string>) => setParams(previous => { for (const [key, value] of Object.entries(changes)) if (value) previous.set(key, value); else previous.delete(key); return previous; }, { replace: true, preventScrollReset: true });
  const matches = (row: Company | Unit) => (!values.state || row.active === (values.state === 'active')) && (!values.company || !isUnit(row) || row.companyId === values.company)
    && normalizeVietnamese([row.code, row.name, isUnit(row) ? companyName(row.companyId) : ''].join(' ')).includes(term);
  const nameColumn = { id: 'name', label: 'Tên', required: true, minWidth: 180, sort: (row: Company) => row.name, render: (row: Company) => <Link component="button" type="button" fontWeight={600} textAlign="left" onClick={() => view(row)}>{row.name}</Link> };
  const common = [{ id: 'code', label: 'Mã', sort: (row: Company) => row.code, render: (row: Company) => row.code }, nameColumn];
  const counts = [
    ...(users.data ? [{ id: 'people', label: 'Nhân viên', align: 'right' as const, sort: (row: Company) => members(row).length, render: (row: Company) => members(row).length }] : []),
    ...(workspace.data ? [{ id: 'projects', label: 'Dự án được xem', align: 'right' as const, sort: (row: Company) => projects(row), render: (row: Company) => projects(row) }] : []),
    { id: 'state', label: 'Trạng thái', sort: (row: Company) => row.active ? 0 : 1, render: (row: Company) => <State active={row.active}/> },
  ];
  const companyColumns: Column<Company>[] = [...common, { id: 'units', label: 'Đơn vị', align: 'right', render: row => allUnits.filter(unit => unit.companyId === row.id).length }, ...counts];
  const unitColumns: Column<Unit>[] = [...common, { id: 'company', label: 'Công ty', minWidth: 150, sort: row => companyName(row.companyId), render: row => companyName(row.companyId) }, { id: 'line', label: 'Ngành hàng', render: row => row.line || '—' }, { id: 'location', label: 'Địa điểm', render: row => row.location || '—' }, ...counts];
  const error = companies.error ?? units.error;
  const canAdd = mode === 'units' ? all.some(row => row.active && canManage(row.id)) : director;
  const people = viewing ? members(viewing) : [];

  return <Stack gap={2}>
    <PageHeader title="Cơ cấu tổ chức" actions={canAdd && <Button variant="contained" onClick={() => edit(mode === 'units' ? 'units' : 'companies', undefined, values.company)}>{mode === 'units' ? 'Thêm đơn vị' : 'Thêm công ty'}</Button>}/>
    <OrganizationTabs value={mode}/>
    {(companies.isPending || units.isPending) && <LoadingState label="Đang tải công ty và đơn vị"/>}
    {error && <ErrorState message={errorText(error)} retry={() => { void companies.refetch(); void units.refetch(); }}/>}
    {companies.data && units.data && (mode === 'tree' ? all.length ? <Box sx={{ display: 'grid', gap: 2, alignItems: 'start', gridTemplateColumns: 'repeat(auto-fill,minmax(min(100%,340px),1fr))' }}>
      {all.map(company => { const own = allUnits.filter(unit => unit.companyId === company.id); const rooms = (departments.data ?? []).filter(row => row.companyId === company.id && row.active);
        return <Card key={company.id} title={company.name} description={company.code + (users.data ? ' · ' + members(company).length + ' nhân viên' : '')} action={<Button size="small" aria-label={'Chi tiết ' + company.name} onClick={() => view(company)}>Chi tiết</Button>}><Stack gap={1.5}>
          {!company.active && <State active={false}/>}
          <Branch title="Đơn vị" empty="Chưa có đơn vị" rows={own.map(unit => <Button key={unit.id} fullWidth onClick={() => view(unit)} sx={{ justifyContent: 'flex-start', textAlign: 'left' }}>{unit.name}{!unit.active && ' (ngừng hoạt động)'}</Button>)}/>
          <Branch title="Phòng ban" empty="Chưa có phòng ban" rows={rooms.map(row => <Typography key={row.id}>{row.name}</Typography>)}/>
        </Stack></Card>; })}
    </Box> : <Card><EmptyState title="Chưa có công ty trong phạm vi quản lý"/></Card> : <Paper variant="outlined" sx={{ borderRadius: 2 }}>
      <FilterBar search={{ label: 'Tìm theo mã hoặc tên', value: search, onChange: value => patch({ q: value }) }} values={values} onChange={(key, value) => patch({ [key]: value })} onClear={() => patch({ q: '', company: '', state: '' })} filters={[
        ...(mode === 'units' ? [{ key: 'company', label: 'Công ty', options: all.map(row => ({ id: row.id, label: row.name })) }] : []), { key: 'state', label: 'Trạng thái', options: [{ id: 'active', label: 'Đang hoạt động' }, { id: 'inactive', label: 'Ngừng hoạt động' }] }]}/>
      {mode === 'units' ? <DataTable label="Đơn vị" rows={allUnits.filter(matches)} rowKey={row => row.id} onOpen={view} columns={unitColumns}/> : <DataTable label="Công ty" rows={all.filter(matches)} rowKey={row => row.id} onOpen={view} columns={companyColumns}/>}
    </Paper>)}
    <DetailDrawer title={viewing?.name ?? 'Thông tin tổ chức'} subtitle={viewing?.code} badge={viewing && <State active={viewing.active}/>} open={Boolean(viewing)} close={() => view(undefined)}
      footer={viewing && canManage(isUnit(viewing) ? viewing.companyId : viewing.id) && <Button variant="contained" onClick={() => edit(isUnit(viewing) ? 'units' : 'companies', viewing)}>Chỉnh sửa</Button>}>
      {viewing && <Stack gap={2}>
        <Facts items={isUnit(viewing) ? [['Công ty', companyName(viewing.companyId)], ['Ngành hàng', viewing.line || '—'], ['Địa điểm', viewing.location || '—'], ['Dự án được xem', projects(viewing) ?? '—']] : [['Mã công ty', viewing.code], ['Dự án được xem', projects(viewing) ?? '—']]}/>
        {!isUnit(viewing) && <Card title="Đơn vị" flush action={canManage(viewing.id) && viewing.active && <Button size="small" onClick={() => edit('units', undefined, viewing.id)}>Thêm đơn vị</Button>}>
          <DataTable label="Đơn vị của công ty" rows={allUnits.filter(unit => unit.companyId === viewing.id)} rowKey={row => row.id} onOpen={view} columns={[...common, { id: 'state', label: 'Trạng thái', render: row => <State active={row.active}/> }]} empty={<EmptyState title="Chưa có đơn vị"/>}/></Card>}
        {users.data && <Card title={'Nhân viên trong phạm vi · ' + people.length} flush action={people.length > 0 && <Button size="small" component={RouterLink} to={'/admin/users?' + new URLSearchParams(isUnit(viewing) ? { company: viewing.companyId, unit: viewing.id } : { company: viewing.id })}>Mở danh sách</Button>}>
          <DataTable label="Nhân viên trong phạm vi" rows={people.slice(0, 20)} rowKey={row => row.id} columns={personColumns} empty={<EmptyState title="Chưa có nhân viên"/>}/></Card>}
      </Stack>}
    </DetailDrawer>
    <DetailDrawer title={(draft?.id ? 'Chỉnh sửa ' : 'Thêm ') + (draft?.kind === 'units' ? 'đơn vị' : 'công ty')} open={Boolean(draft)} close={() => { if (!save.isPending) setDraft(undefined); }}
      footer={<><Button disabled={save.isPending} onClick={() => setDraft(undefined)}>Hủy</Button><Button variant="contained" loading={save.isPending} disabled={!draft?.code.trim() || !draft.name.trim() || draft.kind === 'units' && !draft.companyId}
        onClick={() => { if (draft) save.mutate(draft); }}>Lưu thay đổi</Button></>}>
      {draft && <Stack gap={2}>
        {draft.kind === 'units' && <TextField required select label="Công ty" value={draft.companyId} disabled={Boolean(draft.id)} onChange={event => setDraft({ ...draft, companyId: event.target.value })}>
          {all.filter(row => row.active && canManage(row.id) || row.id === draft.companyId).map(row => <MenuItem key={row.id} value={row.id}>{row.name}</MenuItem>)}</TextField>}
        <FormGrid>
          <TextField required label="Tên" value={draft.name} onChange={event => setDraft({ ...draft, name: event.target.value })}/><TextField required label="Mã" value={draft.code} onChange={event => setDraft({ ...draft, code: event.target.value })}/>
          {draft.kind === 'units' && <><TextField label="Ngành hàng" value={draft.line} onChange={event => setDraft({ ...draft, line: event.target.value })}/><TextField label="Địa điểm" value={draft.location} onChange={event => setDraft({ ...draft, location: event.target.value })}/></>}
        </FormGrid>
        <FormControlLabel label="Đang hoạt động" control={<Switch checked={draft.active} onChange={event => setDraft({ ...draft, active: event.target.checked })}/>}/>
        {draft.id && !draft.active && <Alert severity="warning">Quyền của người dùng trong {draft.kind === 'units' ? 'đơn vị' : 'công ty'} này sẽ ngừng hiệu lực.</Alert>}
        {save.error && <Alert severity="error">{errorText(save.error)}</Alert>}
      </Stack>}
    </DetailDrawer>
  </Stack>;
}
const personColumns: Column<DirectoryUser>[] = [{ id: 'name', label: 'Nhân viên', render: row => <Link data-record-detail component={RouterLink} to={accountUrl(row.id, 'profile')}>{row.displayName}</Link> },
  { id: 'position', label: 'Chức vụ', render: row => row.position || row.affiliations?.find(item => item.position)?.position || '—' }, { id: 'role', label: 'Vai trò ERP', render: row => roleLabel(row.role) }];
const Branch = ({ title, rows, empty }: { title: string; rows: React.ReactNode[]; empty: string }) => <Box><Typography variant="body2" color="text.secondary" mb={.5}>{title}</Typography>
  {rows.length ? <Stack component="ul" gap={.5} sx={{ m: 0, pl: 1.5, borderLeft: 2, borderColor: 'divider', listStyle: 'none' }}>{rows.map((row, index) => <li key={index}>{row}</li>)}</Stack> : <Typography variant="body2" color="text.secondary">{empty}</Typography>}</Box>;
