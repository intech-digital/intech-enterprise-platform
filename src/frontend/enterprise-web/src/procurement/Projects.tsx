import { useState } from 'react';
import { Alert, Button, Checkbox, FormControlLabel, Stack, Tab, Tabs, TextField, Typography } from '@mui/material';
import { useLocation, useSearchParams } from 'react-router-dom';
import { permits, ProcurementError, query, useProcurement, type Choice, type Page, type Project } from './api';
import { emptyLine, MaterialLines, Participant, validLines, WorkbookForm, type EditLine } from './forms';
import { CommandForm, ExportButton, PageHeader, Pagination, Pending, Pick, Register, Section, choice, date, money, number, procLink } from './shared';
import { useProcurementContext } from './Workspace';
import Administration from './Administration';
import { procurementPage, procurementScreens, procurementTarget } from './navigation';

interface ProjectDetail extends Choice { hasNorm: boolean | null; version: number; projectType: string | null; contractAfterVat: number | null }
interface Material extends Choice { unitId: string; unit: string }
interface Norm { id: string; revision: number; previousRevisionId: string | null; sourceNumber: string | null; recordedAt: string }
interface NormDetail { lines: { id: string; materialId: string | null; materialCode: string; unitSnapshot: string; quantity: number; referencePrice: number | null }[] }
interface CodeRequest { id: string; proposedCode: string; description: string; batchAnchorRevisionId: string | null }

function ProjectCreate() {
  const { workspace } = useProcurementContext();
  const [scope, choose] = useState('');
  const [code, setCode] = useState('');
  const [name, setName] = useState('');
  const [hasNorm, setNorm] = useState(true);
  const item = workspace.creation[Number(scope)];
  return <Section title="Tạo công trình"><CommandForm label="Tạo công trình" disabled={scope === '' || !code.trim() || !name.trim()}
    request={() => ({ path: '/projects', body: { companyId: item.companyId, businessUnitId: item.businessUnitId, code, name, hasNorm } })}>
    <Pick label="Công ty và đơn vị" value={scope} set={choose} choices={workspace.creation.map((row, i) => choice(String(i), [row.company, row.unit].filter(Boolean).join(' · ')))}/>
    <TextField label="Mã công trình" size="small" value={code} onChange={e => setCode(e.target.value)} required/>
    <TextField label="Tên công trình" size="small" value={name} onChange={e => setName(e.target.value)} required/>
    <FormControlLabel control={<Checkbox checked={hasNorm} onChange={e => setNorm(e.target.checked)}/>} label="Áp định mức"/>
  </CommandForm><Typography variant="caption">Quyền xem và thao tác của công trình mới do ERP cấp theo phạm vi tổ chức.</Typography></Section>;
}

function ProjectConfiguration({ project, value }: { project: Project; value?: ProjectDetail }) {
  const [name, setName] = useState(value?.name ?? project.name);
  const [hasNorm, norm] = useState(value?.hasNorm === true);
  const [projectType, setType] = useState(value?.projectType ?? '');
  const [contract, setContract] = useState(value?.contractAfterVat?.toString() ?? '');
  const [code, setCode] = useState('');
  const [warehouse, setWarehouse] = useState('');
  const [dependencies, show] = useState(false);
  const canConfigure = permits(project, 'project.configure', true);
  const canReadPrice = permits(project, 'price.read', true);
  const warehouses = useProcurement<Page<Choice>>(permits(project, 'inventory.read', true) ? '/projects/' + project.id + '/warehouses' : null);
  const info = useProcurement<Record<string, number>>(dependencies ? '/projects/' + project.id + '/archive-dependencies' : null);
  const fields: Record<string, string> = { norms: 'Định mức', proposals: 'Đề xuất', moves: 'Bút toán kho', warehouses: 'Kho',
    materials: 'Vật tư', suppliers: 'Nhà cung cấp', requests: 'Yêu cầu mã', inspections: 'Biên bản kiểm tra', documents: 'Chứng từ', policies: 'Cấu hình nghiệp vụ' };
  return <Stack gap={2}>
    <Section title="Thông tin công trình">
      <Typography>{project.code} · {project.company}{project.unit && ' · ' + project.unit}</Typography>
      {value && <Typography variant="body2" color="text.secondary">{value.hasNorm == null ? 'Chưa cấu hình định mức' : value.hasNorm ? 'Có áp định mức' : 'Công trình không áp định mức'}</Typography>}
      {canReadPrice && value?.contractAfterVat != null && <Typography variant="body2">Hợp đồng sau VAT {money(value.contractAfterVat)}</Typography>}
      {canConfigure && value && <CommandForm label="Lưu cấu hình" disabled={!name.trim() || (!!contract && (!Number.isFinite(Number(contract)) || Number(contract) < 0))} request={() => ({
        path: '/projects/' + project.id + '/configuration', method: 'PUT', body: { expectedVersion: value.version, name, hasNorm, projectType,
          ...(canReadPrice && contract !== (value.contractAfterVat?.toString() ?? '') ? { contractAfterVat: contract ? Number(contract) : null, clearContract: contract === '' } : {}) },
      })} inline><TextField label="Tên công trình" size="small" value={name} onChange={e => setName(e.target.value)} required/>
        <FormControlLabel control={<Checkbox checked={hasNorm} onChange={e => norm(e.target.checked)}/>} label="Áp định mức"/>
        <Pick label="Loại công trình" value={projectType} set={setType} choices={[choice('xay-lap', 'Xây lắp'), choice('bao-tri', 'Bảo trì'), choice('do-kiem', 'Đo kiểm'), choice('bao-hanh', 'Bảo hành')]} all="Chưa chọn"/>
        {canReadPrice && <TextField label="Hợp đồng sau VAT (VND)" size="small" type="number" value={contract} onChange={e => setContract(e.target.value)}/>}
      </CommandForm>}
      {canConfigure && <Button sx={{ alignSelf: 'flex-start' }} onClick={() => show(!dependencies)}>Kiểm tra phụ thuộc công trình</Button>}
      {dependencies && <><Pending loading={info.isPending} error={info.error}/>
        {info.data && <Register title="Hồ sơ phụ thuộc" headings={['Nhóm hồ sơ', 'Số lượng']} rows={Object.entries(info.data)} rowKey={entry => entry[0]}
          render={([key, total]) => [fields[key] ?? key, total]}/>}
        {info.data && value && (Object.values(info.data).every(count => count === 0) ?
          <CommandForm label="Lưu trữ công trình" confirm="Công trình trống sẽ được đưa ra khỏi danh sách làm việc."
            request={() => ({path: '/projects/' + project.id + '/archive', method: 'PUT', body: { expectedVersion: value.version, confirm: true }})}/> :
          <Typography variant="body2" color="text.secondary">Công trình còn hồ sơ hoặc cấu hình cần bảo toàn.</Typography>)}
      </>}
    </Section>
    <Section title="Kho công trình">
      <Pending error={warehouses.error}/>
      {warehouses.data && <Register title="Kho công trình" rows={warehouses.data.items} rowKey={row => row.id} headings={['Mã kho', 'Tên kho']} render={row => [row.code, row.name]}/>}
      {canConfigure && <CommandForm label="Thêm kho" disabled={!code || !warehouse} inline
        request={() => ({ path: '/projects/' + project.id + '/warehouses', body: { code, name: warehouse } })}>
        <TextField label="Mã kho" size="small" value={code} onChange={e => setCode(e.target.value)} required/>
        <TextField label="Tên kho" size="small" value={warehouse} onChange={e => setWarehouse(e.target.value)} required/>
      </CommandForm>}
    </Section>
  </Stack>;
}

function Catalog({ project }: { project: Project }) {
  const path = '/projects/' + project.id;
  const [search, find] = useState('');
  const [offset, page] = useState(0);
  const [unitCode, setUnitCode] = useState('');
  const [unitName, setUnitName] = useState('');
  const [unitId, setUnit] = useState('');
  const [code, setCode] = useState('');
  const [name, setName] = useState('');
  const [aliasId, setAliasTarget] = useState('');
  const [alias, setAlias] = useState('');
  const canRead = permits(project, 'catalog.read', true) || permits(project, 'catalog.maintain', true);
  const canWrite = permits(project, 'catalog.maintain', true);
  const materials = useProcurement<Page<Material>>(canRead ? path + '/materials' + query({ search, offset }) : null);
  const units = useProcurement<Choice[]>(path + '/material-units');
  return <Section title="Thư viện mã hạng mục">
    {canRead && <><TextField size="small" label="Tìm mã, tên hoặc mã thay thế" value={search} onChange={e => { find(e.target.value); page(0); }}/>
      <Pending loading={materials.isPending} error={materials.error}/>
      {materials.data && <><Register title="Thư viện vật tư" rows={materials.data.items} rowKey={row => row.id}
        headings={['Mã vật tư', 'Nội dung', 'Đơn vị tính']} render={row => [row.code, row.name, row.unit]}/>
        <Pagination count={materials.data.count} offset={offset} change={page}/></>}
    </>}
    {canWrite && <><CommandForm label="Thêm đơn vị tính" inline disabled={!unitCode || !unitName}
      request={() => ({ path: path + '/material-units', body: { code: unitCode, name: unitName } })}>
      <TextField label="Mã đơn vị" size="small" value={unitCode} onChange={e => setUnitCode(e.target.value)} required/>
      <TextField label="Tên đơn vị" size="small" value={unitName} onChange={e => setUnitName(e.target.value)} required/>
    </CommandForm>
    <CommandForm label="Thêm vật tư" disabled={!code || !name || !unitId} inline
      request={() => ({ path: path + '/materials', body: { code, name, unitId } })}>
      <TextField label="Mã vật tư" size="small" value={code} onChange={e => setCode(e.target.value)} required/>
      <TextField label="Tên vật tư" size="small" value={name} onChange={e => setName(e.target.value)} required/>
      <Pick label="Đơn vị tính" value={unitId} set={setUnit} choices={units.data ?? []}/>
    </CommandForm>
    <CommandForm label="Thêm mã thay thế" disabled={!alias || !aliasId} inline
      request={() => ({ path: path + '/materials/' + aliasId + '/aliases', body: { value: alias } })}>
      <Pick label="Vật tư áp dụng" value={aliasId} set={setAliasTarget} choices={materials.data?.items ?? []}/>
      <TextField label="Mã thay thế" size="small" value={alias} onChange={e => setAlias(e.target.value)} required/>
    </CommandForm></>}
  </Section>;
}

type ConventionPolicy = { revision: number; settings: { pairs: { category: string; type: string }[]; brands: string[]; origins: string[] } };
function NewMaterialCode({ project }: { project: Project }) {
  const root = '/projects/' + project.id;
  const canRequest = permits(project, 'catalog.request', true);
  const [form, setForm] = useState({ category: '', type: '', specification: '', brand: '', origin: '', unit: '', name: '' });
  const [signer, setSigner] = useState('');
  const [second, setSecond] = useState('');
  const rules = useProcurement<ConventionPolicy>(canRequest ? root + '/configuration/code-conventions' : null);
  const units = useProcurement<Choice[]>(canRequest ? root + '/material-units' : null);
  const requests = useProcurement<Page<CodeRequest>>(permits(project, 'catalog.read', true) ? root + '/code-requests' : null);
  const settings = rules.data?.settings;
  const choices = (keys: string[]) => [...new Set(keys)].map(key => choice(key, key));
  return <Stack gap={2}>
    {canRequest && <Section title="Lập phiếu tạo mã mới">
      <Pending loading={rules.isPending || units.isPending} error={units.error ?? (rules.error instanceof ProcurementError && rules.error.status === 404 ? null : rules.error)}/>
      {rules.error instanceof ProcurementError && rules.error.status === 404 && <Alert severity="info">
        Dự án chưa có quy ước đặt mã. {procLink('/procurement/projects' + query({ project: project.id, view: 'conventions' }), 'Mở Thư viện quy ước')}
      </Alert>}
      {settings && <CommandForm label="Trình ký tạo mã" disabled={!form.category || !form.type || !form.specification.trim()
        || !form.origin || !form.unit || !form.name.trim() || !signer || second === signer}
        request={() => ({ path: root + '/code-requests/batch',
          body: { policyRevision: rules.data?.revision, lines: [form], signers: [signer, second].filter(Boolean) } })}>
        <Pick label="Hạng mục" value={form.category} set={category => setForm({ ...form, category, type: '' })}
          choices={choices(settings.pairs.map(row => row.category))}/>
        <Pick label="Loại vật tư" value={form.type} set={type => setForm({ ...form, type })}
          choices={choices(settings.pairs.filter(row => row.category === form.category).map(row => row.type))}/>
        <TextField label="Thông số" size="small" value={form.specification} onChange={event => setForm({ ...form, specification: event.target.value })}/>
        <Pick label="Hãng sản xuất" value={form.brand} set={brand => setForm({ ...form, brand })} choices={choices(settings.brands)} all="Không chọn hãng"/>
        <Pick label="Xuất xứ" value={form.origin} set={origin => setForm({ ...form, origin })} choices={choices(settings.origins)}/>
        <Pick label="Đơn vị tính" value={form.unit} set={unit => setForm({ ...form, unit })}
          choices={(units.data ?? []).flatMap(item => item.code ? [choice(item.code, item.name)] : [])}/>
        <TextField label="Tên vật tư" size="small" value={form.name} onChange={event => setForm({ ...form, name: event.target.value })}/>
        <Participant label="Người ký 1" project={project.id} kind="catalog" value={signer} set={setSigner}/>
        <Participant label="Người ký 2" project={project.id} kind="catalog" value={second} set={setSecond}/>
      </CommandForm>}
    </Section>}
    <Section title="Phiếu tạo mã mới">
    <Pending loading={permits(project, 'catalog.read', true) && requests.isPending} error={requests.error}/>
    {requests.data && <Register title="Yêu cầu cấp mã" rows={requests.data.items} rowKey={row => row.id}
      headings={['Mã đề nghị', 'Nội dung', 'Nhóm']} render={row => [row.proposedCode, row.description, row.batchAnchorRevisionId ? 'Lô mã' : 'Phiếu chính']}/>}
    </Section>
  </Stack>;
}

function ReasonPolicy({ project }: { project: Project }) {
  const path = '/projects/' + project.id + '/configuration/reasons';
  const data = useProcurement<{ revision: number; reasons: string[] }>(path);
  return <Section title="Lý do phát sinh">
    <Pending loading={data.isPending} error={data.error}/>
    {data.data && <Reasons key={data.data.revision} path={path} policy={data.data}/>}
  </Section>;
}

function Reasons({ path, policy }: { path: string; policy: { revision: number; reasons: string[] } }) {
  const [value, setValue] = useState(policy.reasons.join('\n'));
  const reasons = value.split('\n').map(row => row.trim()).filter(Boolean);
  return <CommandForm label="Lưu danh sách lý do" disabled={reasons.length > 100 || reasons.some(row => row.length > 120)}
    confirm="Danh sách này sẽ thay thế danh sách lý do hiện hành bằng một phiên bản mới."
    request={() => ({ path, body: { reasons, expectedRevision: policy.revision } })}>
    <TextField size="small" multiline minRows={3} label="Mỗi dòng một lý do" value={value} onChange={event => setValue(event.target.value)}
      helperText={'Phiên bản ' + policy.revision + ' · ' + reasons.length + '/100 lý do'}/>
  </CommandForm>;
}

function Convention({ project }: { project: Project }) {
  const root = '/projects/' + project.id;
  const path = root + '/configuration/code-conventions';
  const write = permits(project, 'business_config.write', true);
  const current = useProcurement<ConventionPolicy>(path);
  const units = useProcurement<Choice[]>(root + '/material-units');
  const [tab, setTab] = useState('cats');
  const [search, setSearch] = useState('');
  const [pairs, setPairs] = useState('');
  const [brands, setBrands] = useState('');
  const [origins, setOrigins] = useState('');
  const toList = (text: string) => text.split(',').map(item => item.trim()).filter(Boolean);
  if (current.isError && !(current.error instanceof ProcurementError && current.error.status === 404)) return <Pending error={current.error}/>;
  const definitions = [['cats', 'Hạng mục'], ['catmap', 'Loại theo hạng mục'], ['types', 'Loại vật tư'], ['brands', 'Hãng sản xuất'],
    ['countries', 'Xuất xứ'], ['units', 'Đơn vị tính']] as const;
  const settings = current.data?.settings;
  const pair = tab === 'catmap';
  const codes = tab === 'cats' ? settings?.pairs.map(row => row.category) : tab === 'types' ? settings?.pairs.map(row => row.type)
    : tab === 'brands' ? settings?.brands : settings?.origins;
  const rows = tab === 'units' ? (units.data ?? []).map(unit => [unit.code ?? '', unit.name]) : pair
    ? (settings?.pairs ?? []).map(row => [row.category, row.type]) : [...new Set(codes ?? [])].map(code => [code]);
  return <Section title="Thư viện quy ước đặt mã">
    <Typography variant="body2">Hạng mục _ Loại _ Thông số _ Hãng _ Xuất xứ. Số thập phân viết bằng chữ c.</Typography>
    <Tabs value={tab} onChange={(_, value: string) => { setTab(value); setSearch(''); }} variant="scrollable" scrollButtons="auto" aria-label="Thư viện quy ước">
      {definitions.map(([id, label]) => <Tab key={id} value={id} label={label}/>)}
    </Tabs>
    <TextField label="Tìm mã hoặc tên" size="small" value={search} onChange={event => setSearch(event.target.value)}/>
    <Pending loading={tab === 'units' ? units.isPending : current.isPending} error={tab === 'units' ? units.error : null}/>
    <Register title={definitions.find(([id]) => id === tab)?.[1] ?? 'Quy ước'}
      rows={rows.filter(row => row.join(' ').toLocaleLowerCase('vi').includes(search.toLocaleLowerCase('vi')))} rowKey={row => row.join('/')}
      headings={tab === 'units' ? ['ĐVT', 'Ghi chú'] : pair ? ['Mã hạng mục', 'Mã loại vật tư'] : ['Mã']} render={row => row}/>
    {write && <CommandForm label="Lưu phiên bản quy ước" disabled={current.isPending || !pairs.trim() || !origins.trim()} request={() => ({
      path, body: { expectedRevision: current.data?.revision ?? 0, settings: {
        pairs: toList(pairs).map(pair => { const [category, type] = pair.split('/'); return { category, type }; }), brands: toList(brands), origins: toList(origins),
      } },
    })}>
      <TextField size="small" label="Cặp mã hạng mục / loại" placeholder="P1/Q1, P2/Q2" value={pairs} onChange={e => setPairs(e.target.value)} required/>
      <TextField size="small" label="Mã hãng sản xuất" value={brands} onChange={e => setBrands(e.target.value)}/>
      <TextField size="small" label="Mã xuất xứ" value={origins} onChange={e => setOrigins(e.target.value)} required/>
    </CommandForm>}
  </Section>;
}

function Norms({ project, view = 'all' }: { project: Project; view?: 'all' | 'norm' | 'norm-request' }) {
  const root = '/projects/' + project.id;
  const canWrite = permits(project, 'norm.write', true);
  const canRead = permits(project, 'norm.read', true);
  const canPrice = permits(project, 'norm.price', true);
  const [lines, setLines] = useState<EditLine[]>([emptyLine()]);
  const [selected, select] = useState('');
  const [last, setLast] = useState('');
  const [signer, setSigner] = useState('');
  const [second, setSecond] = useState('');
  const [third, setThird] = useState('');
  const [pricer, choosePricer] = useState('');
  const [mode, changeMode] = useState(view === 'norm-request' ? 'supplements' : 'new');
  const [priceLine, setPriceLine] = useState('');
  const [price, setPrice] = useState('');
  const register = useProcurement<Page<Norm>>(canRead ? root + '/norms' : null);
  const revision = selected || last || register.data?.items[0]?.id || '';
  const materials = useProcurement<Page<Material>>(canWrite ? root + '/materials?limit=100' : null);
  const detail = useProcurement<NormDetail>(canRead && revision ? root + '/norms/' + revision : null);
  const editable = lines.map(row => ({ materialId: row.materialId, quantity: Number(row.quantity), referencePrice: row.price ? Number(row.price) : null }));
  const signers = [signer, second, third].filter(Boolean);
  return <Stack gap={2}>
    {canRead && <Section title="Lịch sử định mức">
      <Pending loading={register.isPending} error={register.error}/>
      <Pick label="Phiên bản định mức" value={revision} set={select}
        choices={(register.data?.items ?? []).map(row => choice(row.id, 'Phiên bản ' + row.revision + ' · ' + date(row.recordedAt)))}/>
      <Pending loading={Boolean(revision) && detail.isPending} error={detail.error}/>
      {detail.data && <Register title="Dòng định mức" rows={detail.data.lines} rowKey={row => row.id} headings={['Mã hàng', 'ĐVT', 'Định mức', 'Đơn giá']}
        render={row => [row.materialCode, row.unitSnapshot, number(row.quantity), money(row.referencePrice)]}/>}
      {revision && permits(project, 'report.export', true) && <ExportButton path={root + '/norms/' + revision + '/export'} name="Dinh muc.xlsx"/>}
    </Section>}
    {canWrite && <Section title={view === 'norm-request' ? 'Lập đề xuất định mức vật tư' : 'Lập định mức'}>
      <Pick label="Nghiệp vụ định mức" value={mode} set={changeMode} choices={[
        ...(view !== 'norm-request' ? [choice('new', 'Định mức mới / thay thế')] : []),
        ...(view !== 'norm' ? [choice('supplements', 'Bổ sung định mức'), choice('pricing-first', 'Bổ sung áp giá trước')] : [])]}/>
      <CommandForm label={mode === 'supplements' ? 'Trình duyệt bổ sung' : 'Lưu định mức'} disabled={!validLines(lines)
        || mode === 'supplements' && (!revision || !pricer || signers.length !== 3) || mode === 'pricing-first' && !pricer}
        request={() => ({ path: root + '/norms' + (mode === 'new' ? '' : '/' + mode),
          body: { previousRevisionId: revision || null, lines: editable, ...(mode !== 'new' ? { pricerId: pricer } : {}), ...(mode === 'supplements' ? { signers } : {}) } })}
        onDone={result => { setLast(mode === 'supplements' ? result.relatedId ?? result.id : result.id); select(''); }}>
        <MaterialLines items={materials.data?.items ?? []} lines={lines} change={setLines} variant="norm" price={canPrice && mode === 'new'}/>
        {mode !== 'new' && <Participant project={project.id} kind="pricer" label="Nhân sự áp giá" value={pricer} set={choosePricer}/>}
        {mode === 'supplements' && <>
          <Participant project={project.id} kind="norm" label="Kiểm soát viên định mức" value={signer} set={setSigner}/>
          <Participant project={project.id} kind="norm" label="Trưởng phòng dự án" value={second} set={setSecond}/>
          <Participant project={project.id} kind="norm" label="Giám đốc định mức" value={third} set={setThird}/>
        </>}
      </CommandForm>
      {mode === 'new' && revision && <CommandForm label="Trình ký định mức" disabled={!signer}
        request={() => ({ path: root + '/norms/' + revision + '/submit', body: { signers: [signer, second].filter(Boolean) } })}>
        <Participant project={project.id} kind="norm" label="Người ký định mức" value={signer} set={setSigner}/>
        <Participant project={project.id} kind="norm" label="Người ký thứ hai" value={second} set={setSecond}/>
      </CommandForm>}
    </Section>}
    {canWrite && view !== 'norm-request' && <Section title="Nhập định mức từ Excel"><WorkbookForm id={project.id} kind="norm" done={result => { setLast(result.id); select(''); }}/></Section>}
    {canPrice && revision && <Section title="Áp giá và trình ký">
      <CommandForm label="Trình ký giá" disabled={!priceLine || Number(price) <= 0 || (mode === 'pricing-first' ? signers.length === 0 || signers.length > 2 : signers.length !== 3)}
        request={() => ({ path: root + (mode === 'pricing-first' ? '/norms/pricing-first/submit' : '/norms/pricing'),
          body: { previousRevisionId: revision, signers, values: [{ lineId: priceLine, unitPrice: Number(price) }] } })}>
        <Pick label="Dòng áp giá" value={priceLine} set={setPriceLine} choices={(detail.data?.lines ?? []).map(row => choice(row.id, row.materialCode))}/>
        <TextField size="small" label="Giá đề nghị" type="number" value={price} onChange={e => setPrice(e.target.value)} required/>
        <Participant project={project.id} kind="norm-price" label="Người duyệt giá thứ nhất" value={signer} set={setSigner}/>
        <Participant project={project.id} kind="norm-price" label="Người duyệt giá thứ hai" value={second} set={setSecond}/>
        {mode !== 'pricing-first' && <Participant project={project.id} kind="norm-price" label="Người duyệt giá thứ ba" value={third} set={setThird}/>}
      </CommandForm>
    </Section>}
  </Stack>;
}

export default function Projects() {
  const { workspace, projects, project } = useProcurementContext();
  const location = useLocation();
  const [params] = useSearchParams();
  const screen = procurementPage(location.pathname, params);
  const mode = screen?.view ?? 'detail';
  const root = project ? '/projects/' + project.id : null;
  const config = mode === 'detail' && (permits(project, 'project.read') || permits(project, 'project.configure', true));
  const data = useProcurement<ProjectDetail>(config ? root : null);
  return <Stack gap={2}><PageHeader title={screen?.label ?? 'Dự án triển khai'}>{project?.name}</PageHeader>
    {!project && <><Section title={mode === 'detail' ? 'Danh sách dự án' : 'Chọn dự án'}>
      <Register title="Dự án triển khai" headings={['Mã dự án', 'Tên dự án', 'Công ty', 'Đơn vị']}
        rows={mode === 'detail' ? projects : projects.filter(row => screen?.actions.some(action => permits(row, action)))}
        rowKey={row => row.id} render={row => {
          const selected = new URLSearchParams(params);
          selected.set('project', row.id);
          const target = screen && procurementTarget(screen, selected);
          return [row.code, procLink(target ? target.pathname + '?' + target.search : '/procurement/projects' + query({ project: row.id }), row.name), row.company, row.unit];
        }}/>
    </Section>{mode === 'detail' && workspace.creation.length > 0 && <ProjectCreate/>}</>}
    {project && <ProjectScreen key={project.id + ':' + mode} mode={mode} project={project} detail={data.data} error={data.error}/>}
  </Stack>;
}

function ProjectScreen({ mode, project, detail, error }: { mode: string; project: Project; detail?: ProjectDetail; error: Error | null }) {
  const current = procurementScreens.find(item => item.to === '/procurement/projects' && item.view === (mode === 'detail' ? undefined : mode));
  if (current && !current.actions.some(action => permits(project, action)))
    return <Alert severity="info">Bạn chưa được cấp quyền ở dự án này.</Alert>;
  switch (mode) {
    case 'detail': return <><Pending error={error}/><ProjectConfiguration key={detail?.version} project={project} value={detail}/></>;
    case 'catalog': return <Catalog project={project}/>;
    case 'code-request': return <NewMaterialCode project={project}/>;
    case 'conventions': return <Convention project={project}/>;
    case 'reasons': return <ReasonPolicy project={project}/>;
    case 'norm': return <Norms project={project} view="norm"/>;
    case 'norm-request': return <Norms project={project} view="norm-request"/>;
    case 'access': return <Administration project={project}/>;
    case 'import': return <ImportFiles project={project}/>;
    default: return null;
  }
}

function ImportFiles({ project }: { project: Project }) {
  const forms = [
    { id: 'norm', label: 'Định mức', allowed: permits(project, 'norm.write', true) },
    { id: 'proposal', label: 'Đề xuất vật tư', allowed: permits(project, 'proposal.write', true) },
    { id: 'quote', label: 'So sánh nhà cung cấp', allowed: permits(project, 'evaluation.write', true) },
    { id: 'catalog', label: 'Mã vật tư', allowed: permits(project, 'catalog.request', true) },
  ] as const;
  const choices = forms.filter(row => row.allowed);
  const [selection, select] = useState('');
  const selected = choices.find(row => row.id === selection)?.id ?? choices[0]?.id;
  return <Section title="Nhập file">
    <Tabs value={selected ?? false} onChange={(_, value: string) => select(value)} aria-label="Loại file" variant="scrollable" scrollButtons="auto">
      {choices.map(row => <Tab key={row.id} value={row.id} label={row.label}/>)}
    </Tabs>
    {selected === 'quote'
      ? procLink('/procurement/proposals' + query({ project: project.id, view: 'quotes' }), 'Chọn đề xuất để nhập bảng so sánh nhà cung cấp')
      : selected && <WorkbookForm key={selected} id={project.id} kind={selected}/>}
  </Section>;
}
