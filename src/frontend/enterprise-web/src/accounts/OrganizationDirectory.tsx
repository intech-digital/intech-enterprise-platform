import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, Button, Checkbox, FormControlLabel, MenuItem, Stack, TextField } from '@mui/material';
import { coreApi, type Company } from '../core-api';
import LoadingState from '../LoadingState';
import { DetailDrawer, FormGrid, PageHeader, Register, Section } from '../procurement/shared';
import { useSession } from '../session';
import { OrganizationTabs } from './OrganizationTabs';
import { errorText } from './model';

type Kind = 'department' | 'position';
type Entry = { id: string; companyId: string; code: string; name: string; active: boolean; version: number };
type EntryInput = Omit<Entry, 'id' | 'version'>;
type RelationInput = { companyId: string; departmentId: string | null; positionId: string | null };
type Relations = { version: number; canEdit: boolean; items: (RelationInput & { id: string })[] };
const labels = { department: 'Phòng ban', position: 'Chức vụ' };
const blankEntry: EntryInput = { companyId: '', code: '', name: '', active: true };
const blankRelation: RelationInput = { companyId: '', departmentId: null, positionId: null };
const endpoint = (kind: Kind) => '/api/core/organization-directory/' + kind;

function useEntries(kind: Kind) {
  const actor = useSession().data?.user.id;
  return useQuery({ queryKey: ['organization-directory', actor, kind], queryFn: () => coreApi<Entry[]>(endpoint(kind)) });
}

export function DepartmentsPage() { return <DirectoryPage kind="department"/>; }
export function PositionsPage() { return <DirectoryPage kind="position"/>; }

function DirectoryPage({ kind }: { kind: Kind }) {
  const session = useSession().data;
  const cache = useQueryClient();
  const directory = useEntries(kind);
  const companies = useQuery({ queryKey: ['account-companies', session?.user.id], queryFn: () => coreApi<Company[]>('/api/core/companies') });
  const [company, setCompany] = useState('');
  const [search, setSearch] = useState('');
  const [edit, setEdit] = useState<Entry | 'new' | null>(null);
  const [draft, setDraft] = useState(blankEntry);
  const companyLabel = (id: string) => companies.data?.find(row => row.id === id)?.name ?? '—';
  const canManage = (id: string) => session?.user.role === 'director'
    || session?.memberships.some(row => row.companyId === id && row.businessUnitId === null) === true;
  const companyChoices = (companies.data ?? []).filter(row => row.active && canManage(row.id));
  const save = useMutation({ mutationFn: () => edit && edit !== 'new'
    ? coreApi(endpoint(kind) + '/' + edit.id, 'PUT', draft, edit.version) : coreApi(endpoint(kind), 'POST', draft),
  onSuccess: async () => { setEdit(null); await cache.invalidateQueries({ queryKey: ['organization-directory', session?.user.id, kind] }); } });
  const open = (entry: Entry | 'new') => {
    save.reset();
    setEdit(entry);
    setDraft(entry === 'new' ? { ...blankEntry, companyId: company } : { companyId: entry.companyId, code: entry.code, name: entry.name, active: entry.active });
  };
  const rows = (directory.data ?? []).filter(row => (!company || row.companyId === company)
    && (row.code + ' ' + row.name).toLocaleLowerCase('vi').includes(search.trim().toLocaleLowerCase('vi')));
  return <Stack gap={2}>
    <PageHeader title={labels[kind]} actions={companyChoices.length > 0 && <Button variant="contained" onClick={() => open('new')}>Thêm {labels[kind].toLocaleLowerCase('vi')}</Button>}/>
    <OrganizationTabs value={kind === 'department' ? 'departments' : 'positions'}/>
    <Stack direction={{ xs: 'column', sm: 'row' }} gap={1.5}>
      <TextField size="small" label="Tìm theo mã hoặc tên" value={search} onChange={event => setSearch(event.target.value)}/>
      <TextField size="small" select label="Công ty" value={company} onChange={event => setCompany(event.target.value)} sx={{ minWidth: 200 }}>
        <MenuItem value="">Tất cả</MenuItem>{(companies.data ?? []).filter(row => canManage(row.id)).map(row => <MenuItem key={row.id} value={row.id}>{row.name}</MenuItem>)}
      </TextField>
    </Stack>
    {(directory.isPending || companies.isPending) && <LoadingState label="Đang tải danh mục tổ chức"/>}
    {(directory.error || companies.error) && <Alert severity="error">{errorText(directory.error ?? companies.error)}</Alert>}
    {directory.data && <Register title={labels[kind]} rows={rows} rowKey={row => row.id} headings={['Mã', 'Tên', 'Công ty', 'Trạng thái', 'Thao tác']}
      render={row => [row.code, row.name, companyLabel(row.companyId), row.active ? 'Đang hoạt động' : 'Ngừng hoạt động',
        canManage(row.companyId) && <Button key="edit" onClick={() => open(row)}>Chỉnh sửa</Button>]}/>}
    <DetailDrawer title={edit === 'new' ? 'Thêm ' + labels[kind].toLocaleLowerCase('vi') : 'Chỉnh sửa ' + labels[kind].toLocaleLowerCase('vi')}
      open={edit !== null} close={() => { if (!save.isPending) setEdit(null); }}
      footer={<><Button disabled={save.isPending} onClick={() => setEdit(null)}>Hủy</Button>
        <Button variant="contained" loading={save.isPending} disabled={!draft.companyId || !draft.code.trim() || !draft.name.trim()} onClick={() => save.mutate()}>Lưu thay đổi</Button></>}>
      <TextField size="small" select label="Công ty" value={draft.companyId} disabled={edit !== 'new'}
        onChange={event => setDraft({ ...draft, companyId: event.target.value })}>
        <MenuItem value="">Chọn công ty</MenuItem>
        {(edit === 'new' ? companyChoices : companies.data ?? []).map(row => <MenuItem key={row.id} value={row.id}>{row.name}</MenuItem>)}
      </TextField>
      <FormGrid>
        <TextField size="small" required label="Mã" value={draft.code} onChange={event => setDraft({ ...draft, code: event.target.value })}/>
        <TextField size="small" required label="Tên" value={draft.name} onChange={event => setDraft({ ...draft, name: event.target.value })}/>
      </FormGrid>
      <FormControlLabel label="Đang hoạt động" control={<Checkbox checked={draft.active} onChange={event => setDraft({ ...draft, active: event.target.checked })}/>}/>
      {save.error && <Alert severity="error">{errorText(save.error)}</Alert>}
    </DetailDrawer>
  </Stack>;
}

export function AccountAffiliations({ id, companies, wholeCompany, onChanged }: {
  id: string; companies: Company[]; wholeCompany: (company: string) => boolean; onChanged: () => Promise<void>;
}) {
  const actor = useSession().data?.user.id;
  const apiPath = '/api/core/users/' + id + '/affiliations';
  const [draft, setDraft] = useState(blankRelation);
  const relations = useQuery({ queryKey: ['account-affiliations', actor, id], queryFn: () => coreApi<Relations>(apiPath) });
  const departments = useEntries('department');
  const positions = useEntries('position');
  const change = useMutation({ mutationFn: (entry?: string) => entry
    ? coreApi(apiPath + '/' + entry, 'DELETE', undefined, relations.data?.version)
    : coreApi(apiPath, 'POST', draft, relations.data?.version), onSuccess: async () => {
    setDraft(blankRelation);
    await Promise.all([relations.refetch(), onChanged()]);
  } });
  const companyChoices = companies.filter(row => row.active && wholeCompany(row.id));
  const error = relations.error ?? departments.error ?? positions.error ?? change.error;
  const select = (kind: Kind, key: 'departmentId' | 'positionId', rows: Entry[]) => <TextField size="small" select label={labels[kind]}
    value={draft[key] ?? ''} disabled={!draft.companyId || change.isPending}
    onChange={event => setDraft({ ...draft, [key]: event.target.value || null })}>
    <MenuItem value="">Chưa chọn</MenuItem>
    {rows.filter(row => row.active && row.companyId === draft.companyId).map(row => <MenuItem key={row.id} value={row.id}>{row.name}</MenuItem>)}
  </TextField>;
  return <Section title="Tổ chức trực thuộc">
    {(relations.isPending || departments.isPending || positions.isPending) && <LoadingState label="Đang tải quan hệ tổ chức"/>}
    {error && <Alert severity="error" action={<Button onClick={() => { change.reset(); void relations.refetch(); }}>Tải lại</Button>}>{errorText(error)}</Alert>}
    {relations.data && <Register title="Quan hệ tổ chức trực thuộc" rows={relations.data.items} rowKey={row => row.id}
      headings={['Công ty', 'Phòng ban', 'Chức vụ', 'Thao tác']} render={row => [companies.find(item => item.id === row.companyId)?.name ?? '—',
        departments.data?.find(item => item.id === row.departmentId)?.name ?? '—', positions.data?.find(item => item.id === row.positionId)?.name ?? '—',
        relations.data?.canEdit && wholeCompany(row.companyId) && <Button key="remove" disabled={change.isPending} onClick={() => change.mutate(row.id)}>Gỡ quan hệ</Button>]}/>}
    {relations.data?.canEdit && companyChoices.length > 0 && <>
      <FormGrid>
        <TextField size="small" select label="Công ty trực thuộc" value={draft.companyId} disabled={change.isPending}
          onChange={event => setDraft({ ...blankRelation, companyId: event.target.value })}>
          <MenuItem value="">Chọn công ty</MenuItem>{companyChoices.map(row => <MenuItem key={row.id} value={row.id}>{row.name}</MenuItem>)}
        </TextField>
        {select('department', 'departmentId', departments.data ?? [])}
        {select('position', 'positionId', positions.data ?? [])}
      </FormGrid>
      <Button variant="outlined" sx={{ alignSelf: 'start' }} loading={change.isPending} disabled={!draft.companyId || !(draft.departmentId || draft.positionId)}
        onClick={() => change.mutate(undefined)}>Thêm quan hệ tổ chức</Button>
    </>}
  </Section>;
}
