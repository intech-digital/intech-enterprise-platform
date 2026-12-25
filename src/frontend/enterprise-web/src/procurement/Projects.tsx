import { useEffect, useId, useState } from 'react';
import { Alert, Box, Button, FormControlLabel, Stack, Switch, Tab, Tabs, TextField, Typography } from '@mui/material';
import { useIsMutating, useQuery } from '@tanstack/react-query';
import { useLocation, useNavigate, useSearchParams } from 'react-router-dom';
import { permits, previewCode, ProcurementError, query, useProcurement, type Choice, type Page, type Project } from './api';
import { emptyLine, MaterialLines, Participant, validLines, QuotationWorkbook, WorkbookForm, type EditLine } from './forms';
import { DecimalField, CommandForm, DetailButton, DetailDrawer, ExportButton, PageHeader, Pagination, Pending, Pick, Register, Section, Status, choice, date, money, number, procLink, statusLabel } from './shared';
import { useProcurementContext } from './Workspace';
import Administration, { AccessMatrix } from './Administration';
import { procurementPage, procurementScreens } from './navigation';
import type { Proposal } from './Proposals';

interface ProjectDetail extends Choice { hasNorm: boolean | null; version: number; projectType: string | null; contractAfterVat: number | null }
interface Material extends Choice { unitId: string; unit: string }
interface Norm { id: string; revision: number; previousRevisionId: string | null; sourceNumber: string | null; recordedAt: string }
interface NormPricingLine { id: string; materialCode: string; unitSnapshot: string | null; quantity: number | null; referencePrice?: number | null }
interface NormDetail { lines: (NormPricingLine & { materialId: string | null })[] }
interface CodeRequest { id: string; proposedCode: string; description: string; batchAnchorRevisionId: string | null }

function ProjectCreate({ close }: { close: () => void }) {
  const { workspace } = useProcurementContext();
  const formId = useId();
  const saving = useIsMutating({ mutationKey: ['procurement', 'command'] }) > 0;
  const [scope, choose] = useState('');
  const [code, setCode] = useState('');
  const [name, setName] = useState('');
  const [hasNorm, setNorm] = useState(true);
  const item = workspace.creation[Number(scope)];
  const disabled = scope === '' || !item || !code.trim() || !name.trim();
  return <DetailDrawer open close={close} title="Tạo dự án" footer={<>
    <Button onClick={close}>Hủy</Button>
    <Button type="submit" form={formId} variant="contained" disabled={disabled || saving}>{saving ? 'Đang tạo…' : 'Tạo dự án'}</Button>
  </>}>
    <CommandForm formId={formId} label="Tạo dự án" disabled={disabled} onDone={close}
      request={() => ({ path: '/projects', body: { companyId: item.companyId, businessUnitId: item.businessUnitId, code, name, hasNorm } })}>
      <TextField label="Tên dự án" size="small" value={name} onChange={e => setName(e.target.value)} required slotProps={{ inputLabel: { shrink: true } }}/>
      <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', md: 'minmax(0, 1fr) minmax(0, 1fr)' }, gap: 1.5 }}>
        <TextField label="Mã dự án" size="small" value={code} onChange={e => setCode(e.target.value)} required slotProps={{ inputLabel: { shrink: true } }}/>
        <Pick label="Công ty và đơn vị" value={scope} set={choose} choices={workspace.creation.map((row, i) => choice(String(i), [row.company, row.unit].filter(Boolean).join(' · ')))}/>
      </Box>
      <NormSwitch value={hasNorm} change={setNorm}/>
    </CommandForm>
  </DetailDrawer>;
}

function NormSwitch({ value, change }: { value: boolean; change: (checked: boolean) => void }) {
  return <Box>
    <FormControlLabel control={<Switch checked={value} onChange={event => change(event.target.checked)}/>} label="Áp định mức"/>
    <Typography variant="body2" color="text.secondary">
      {value ? 'Đề xuất vật tư được đối chiếu với định mức của dự án.' : 'Dự án có thể lập đề xuất theo luồng dành cho dự án không áp định mức.'}
    </Typography>
  </Box>;
}

function ProjectConfiguration({ project, value }: { project: Project; value?: ProjectDetail }) {
  const [name, setName] = useState(value?.name ?? project.name);
  const [hasNorm, norm] = useState(value?.hasNorm === true);
  const [projectType, setType] = useState(value?.projectType ?? '');
  const [contract, setContract] = useState(value?.contractAfterVat?.toString() ?? '');
  const [code, setCode] = useState('');
  const [warehouse, setWarehouse] = useState('');
  const [dependencies, show] = useState(false);
  const [editing, edit] = useState(false);
  const canConfigure = permits(project, 'project.configure', true);
  const canReadPrice = permits(project, 'price.read', true);
  const warehouses = useProcurement<Page<Choice>>(permits(project, 'inventory.read', true) ? '/projects/' + project.id + '/warehouses' : null);
  const info = useProcurement<Record<string, number>>(dependencies ? '/projects/' + project.id + '/archive-dependencies' : null);
  const fields: Record<string, string> = { norms: 'Định mức', proposals: 'Đề xuất', moves: 'Bút toán kho', warehouses: 'Kho',
    materials: 'Vật tư', suppliers: 'Nhà cung cấp', requests: 'Yêu cầu mã', inspections: 'Biên bản kiểm tra', documents: 'Chứng từ', policies: 'Cấu hình nghiệp vụ' };
  return <Stack gap={2}>
    <Section title="Thông tin dự án">
      <Typography>{project.code} · {project.company}{project.unit && ' · ' + project.unit}</Typography>
      {value && <Typography variant="body2" color="text.secondary">{value.hasNorm == null ? 'Chưa cấu hình định mức' : value.hasNorm ? 'Có áp định mức' : 'Dự án không áp định mức'}</Typography>}
      {canReadPrice && value?.contractAfterVat != null && <Typography variant="body2">Hợp đồng sau VAT {money(value.contractAfterVat)}</Typography>}
      {canConfigure && value && !editing && <Button sx={{ alignSelf: 'flex-start' }} variant="outlined" onClick={() => edit(true)}>Chỉnh sửa thông tin dự án</Button>}
      {canConfigure && value && editing && <CommandForm label="Lưu cấu hình" onDone={() => edit(false)} disabled={!name.trim() || (!!contract && (!Number.isFinite(Number(contract)) || Number(contract) < 0))} request={() => ({
        path: '/projects/' + project.id + '/configuration', method: 'PUT', body: { expectedVersion: value.version, name, hasNorm, projectType,
          ...(canReadPrice && contract !== (value.contractAfterVat?.toString() ?? '') ? { contractAfterVat: contract ? Number(contract) : null, clearContract: contract === '' } : {}) },
      })}><TextField label="Tên dự án" size="small" value={name} onChange={e => setName(e.target.value)} required/>
        <NormSwitch value={hasNorm} change={norm}/>
        <Pick label="Loại dự án" value={projectType} set={setType} choices={[choice('xay-lap', 'Xây lắp'), choice('bao-tri', 'Bảo trì'), choice('do-kiem', 'Đo kiểm'), choice('bao-hanh', 'Bảo hành')]} all="Chưa chọn"/>
        {canReadPrice && <DecimalField label="Hợp đồng sau VAT (VND)" size="small" value={contract} change={value => setContract(value)}/>}
        <Button sx={{ alignSelf: 'flex-start' }} onClick={() => {
          setName(value.name); norm(value.hasNorm === true); setType(value.projectType ?? ''); setContract(value.contractAfterVat?.toString() ?? ''); edit(false);
        }}>Hủy chỉnh sửa</Button>
      </CommandForm>}
      {canConfigure && <Button sx={{ alignSelf: 'flex-start' }} onClick={() => show(!dependencies)}>Kiểm tra phụ thuộc dự án</Button>}
      {dependencies && <><Pending loading={info.isPending} error={info.error}/>
        {info.data && <Register title="Hồ sơ phụ thuộc" headings={['Nhóm hồ sơ', 'Số lượng']} rows={Object.entries(info.data)} rowKey={entry => entry[0]}
          render={([key, total]) => [fields[key] ?? key, total]}/>}
        {info.data && value && (Object.values(info.data).every(count => count === 0) ?
          <CommandForm label="Lưu trữ dự án" confirm="Dự án trống sẽ được đưa ra khỏi danh sách làm việc."
            request={() => ({path: '/projects/' + project.id + '/archive', method: 'PUT', body: { expectedVersion: value.version, confirm: true }})}/> :
          <Typography variant="body2" color="text.secondary">Dự án còn hồ sơ hoặc cấu hình cần bảo toàn.</Typography>)}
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
  const [category, setCategory] = useState('');
  const [type, setType] = useState('');
  const [filterUnit, setFilterUnit] = useState('');
  const [selected, selectMaterial] = useState('');
  const canRead = permits(project, 'catalog.read', true) || permits(project, 'catalog.maintain', true);
  const canWrite = permits(project, 'catalog.maintain', true);
  const materials = useProcurement<Page<Material>>(canRead ? path + '/materials' + query({ search, offset, category, type, unitId: filterUnit }) : null);
  const units = useProcurement<Choice[]>(path + '/material-units');
  const policy = useProcurement<ConventionPolicy>(permits(project, 'catalog.read', true) ? path + '/configuration/code-conventions' : null);
  const detail = useProcurement<{ material: Choice & { version: number }; aliases: string[]; shared: boolean }>(selected ? path + '/materials/' + selected : null);
  const pairs = policy.data?.settings.pairs ?? [];
  return <Section title="Thư viện mã hạng mục">
    {canRead && <><Stack direction={{ xs: 'column', md: 'row' }} gap={1} flexWrap="wrap">
      <TextField size="small" label="Tìm mã, tên hoặc mã thay thế" value={search} onChange={e => { find(e.target.value); page(0); }}/>
      {pairs.length > 0 && <Pick label="Lọc hạng mục" value={category} set={value => { setCategory(value); setType(''); page(0); }} all="Tất cả"
        choices={[...new Set(pairs.map(row => row.category))].map(value => choice(value, value))}/>}
      {category && <Pick label="Lọc loại vật tư" value={type} set={value => { setType(value); page(0); }} all="Tất cả"
        choices={pairs.filter(row => row.category === category).map(row => choice(row.type, row.type))}/>}
      <Pick label="Lọc đơn vị tính" value={filterUnit} set={value => { setFilterUnit(value); page(0); }} all="Tất cả" choices={units.data ?? []}/>
      </Stack>
      <Pending loading={materials.isPending} error={materials.error}/>
      {materials.data && <><Register title="Thư viện vật tư" rows={materials.data.items} rowKey={row => row.id}
        headings={['Mã vật tư', 'Nội dung', 'Đơn vị tính']}
        render={row => [<DetailButton onClick={() => selectMaterial(row.id)}>{row.code}</DetailButton>, row.name, row.unit]}/>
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
    <DetailDrawer open={Boolean(selected)} title={detail.data?.material.code ?? 'Chi tiết vật tư'} close={() => selectMaterial('')}>
      <Pending loading={Boolean(selected) && detail.isPending} error={detail.error}/>
      {detail.data && <>
        <Typography>{detail.data.material.name}</Typography>
        <Typography color="text.secondary">Mã thay thế · {detail.data.aliases.join(', ') || 'Chưa có'}</Typography>
        {canWrite && !detail.data.shared && <MaterialName key={selected + ':' + detail.data.material.version} path={path + '/materials/' + selected} material={detail.data.material}/>}
        {detail.data.shared && <Typography variant="body2">Mã này được dùng ở nhiều dự án. Hồ sơ chỉ cho xem tại đây.</Typography>}
      </>}
    </DetailDrawer>
  </Section>;
}

function MaterialName({ path, material }: { path: string; material: Choice & { version: number } }) {
  const [name, setName] = useState(material.name);
  return <CommandForm label="Lưu tên vật tư" disabled={!name.trim() || name.trim() === material.name}
    request={() => ({ path, method: 'PUT', body: { name, expectedVersion: material.version } })}>
    <TextField size="small" label="Tên vật tư mới" value={name} onChange={event => setName(event.target.value)}
      slotProps={{ htmlInput: { maxLength: 400 } }}/>
  </CommandForm>;
}

type ConventionPolicy = { revision: number; settings: { pairs: { category: string; type: string }[]; brands: string[]; origins: string[] } };
function NewMaterialCode({ project }: { project: Project }) {
  const root = '/projects/' + project.id;
  const canRequest = permits(project, 'catalog.request', true);
  const [form, setForm] = useState({ category: '', type: '', specification: '', brand: '', origin: '', unit: '', name: '' });
  const [pasted, paste] = useState('');
  const [batch, setBatch] = useState<typeof form[]>([]);
  const [pasteError, setPasteError] = useState('');
  const [signer, setSigner] = useState('');
  const [second, setSecond] = useState('');
  const rules = useProcurement<ConventionPolicy>(canRequest ? root + '/configuration/code-conventions' : null);
  const units = useProcurement<Choice[]>(canRequest ? root + '/material-units' : null);
  const requests = useProcurement<Page<CodeRequest>>(permits(project, 'catalog.read', true) ? root + '/code-requests' : null);
  const settings = rules.data?.settings;
  const [debounced, setDebounced] = useState({ form, batch });
  useEffect(() => {
    const timer = window.setTimeout(() => setDebounced({ form, batch }), 400);
    return () => window.clearTimeout(timer);
  }, [form, batch]);
  const lines = batch.length ? batch : [form];
  const ready = Boolean(settings && (!pasted.trim() || batch.length) && lines.every(row => row.category && row.type && row.specification.trim() && row.origin && row.unit && row.name.trim()));
  const fresh = debounced.form === form && debounced.batch === batch;
  const preview = useQuery({
    queryKey: ['procurement', 'code-preview', project.id, rules.data?.revision, debounced],
    enabled: canRequest && ready && fresh, retry: false,
    queryFn: ({ signal }) => previewCode<{ code: string; error: string | null }[]>(root + '/code-requests/preview',
      { policyRevision: rules.data?.revision, lines: debounced.batch.length ? debounced.batch : [debounced.form] }, signal),
  });
  const candidates = fresh ? preview.data : undefined;
  const similar = useProcurement<Page<Material>>(candidates && !batch.length && permits(project, 'catalog.read', true)
    ? root + '/materials' + query({ search: form.category + '_' + form.type + '_', limit: 5 }) : null);
  const choices = (keys: string[]) => [...new Set(keys)].map(key => choice(key, key));
  function parseBatch() {
    const rows = pasted.split(/\r?\n/).filter(line => line.trim()).map(line => line.split('\t').map(value => value.trim()));
    if (!rows.length || rows.length > 50 || rows.some(row => row.length !== 7 || row.some((value, index) => !value && index !== 3))) {
      setPasteError('Cần từ 1 đến 50 dòng, mỗi dòng đủ 7 cột. Có thể để trống cột hãng sản xuất.');
      return;
    }
    setPasteError('');
    setBatch(rows.map(([category, type, specification, brand, origin, unit, name]) => ({ category, type, specification, brand, origin, unit, name })));
  }
  return <Stack gap={2}>
    {canRequest && <Section title="Lập phiếu tạo mã mới">
      <Pending loading={rules.isPending || units.isPending} error={units.error ?? (rules.error instanceof ProcurementError && rules.error.status === 404 ? null : rules.error)}/>
      {rules.error instanceof ProcurementError && rules.error.status === 404 && <Alert severity="info">
        Dự án chưa có quy ước đặt mã. {procLink('/procurement/projects' + query({ project: project.id, view: 'conventions' }), 'Mở Thư viện quy ước')}
      </Alert>}
      {settings && <CommandForm label="Trình ký tạo mã" disabled={!ready || !signer || second === signer || !candidates
        || candidates.length !== lines.length || candidates.some(row => row.error)}
        request={() => ({ path: root + '/code-requests/batch',
          body: { policyRevision: rules.data?.revision, lines, signers: [signer, second].filter(Boolean) } })}
        onDone={() => { setBatch([]); paste(''); setForm({ category: '', type: '', specification: '', brand: '', origin: '', unit: '', name: '' }); }}>
        <details open={batch.length > 0}>
          <summary>Dán nhiều dòng từ Excel hoặc bảng Word</summary>
          <Stack gap={1} mt={1}>
            <Typography variant="body2">Thứ tự cột là hạng mục, loại, thông số, hãng, xuất xứ, đơn vị tính, tên vật tư. Dán dữ liệu cách nhau bằng tab, bỏ dòng tiêu đề.</Typography>
            <TextField size="small" multiline minRows={3} maxRows={8} label="Dữ liệu vật tư" value={pasted}
              onChange={event => { paste(event.target.value); setBatch([]); setPasteError(''); }} slotProps={{ htmlInput: { maxLength: 40000 } }}/>
            <Stack direction="row" gap={1}>
              <Button variant="outlined" type="button" disabled={!pasted.trim()} onClick={parseBatch}>Kiểm tra lô mã</Button>
              <Button type="button" onClick={() => { setBatch([]); paste(''); setPasteError(''); }}>Xóa dữ liệu đã dán</Button>
            </Stack>
            {pasteError && <Alert severity="warning">{pasteError}</Alert>}
          </Stack>
        </details>
        {!pasted.trim() && <>
        <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', md: 'repeat(2, minmax(0, 1fr))' }, gap: 1.5 }}>
        <Pick label="Hạng mục" value={form.category} set={category => setForm({ ...form, category, type: '' })}
          choices={choices(settings.pairs.map(row => row.category))}/>
        <Pick label="Loại vật tư" value={form.type} set={type => setForm({ ...form, type })}
          choices={choices(settings.pairs.filter(row => row.category === form.category).map(row => row.type))}/>
        <TextField label="Thông số" size="small" value={form.specification} onChange={event => setForm({ ...form, specification: event.target.value })}/>
        <Pick label="Hãng sản xuất" value={form.brand} set={brand => setForm({ ...form, brand })} choices={choices(settings.brands)} all="Không chọn hãng"/>
        <Pick label="Xuất xứ" value={form.origin} set={origin => setForm({ ...form, origin })} choices={choices(settings.origins)}/>
        <Pick label="Đơn vị tính" value={form.unit} set={unit => setForm({ ...form, unit })}
          choices={(units.data ?? []).flatMap(item => item.code ? [choice(item.code, item.name)] : [])}/>
        </Box>
        <TextField label="Tên vật tư" size="small" value={form.name} onChange={event => setForm({ ...form, name: event.target.value })}/>
        </>}
        {ready && <Pending loading={preview.isFetching} error={preview.error}/>}
        {ready && candidates && <Register title="Mã dự kiến" rows={candidates.map((row, index) => ({ ...row, index }))} rowKey={row => String(row.index)}
          headings={['Mã dự kiến', 'Tên vật tư', 'ĐVT', 'Kiểm tra']}
          render={row => [row.code, lines[row.index].name, lines[row.index].unit, row.error === 'duplicate_material_structure' ? 'Trùng cấu trúc mã'
            : row.error ? 'Kiểm tra thành phần mã và đơn vị tính' : 'Hợp lệ']}/>}
        {similar.data && similar.data.items.length > 0 && <Register title="Mã cùng hạng mục và loại" rows={similar.data.items}
          rowKey={row => row.id} headings={['Mã cùng loại', 'Tên vật tư', 'ĐVT']} render={row => [row.code, row.name, row.unit]}/>}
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

interface ReasonList { revision: number; reasons: string[]; usage: { reason: string; count: number }[]; classification?: Record<string, boolean> | null }
function ReasonPolicy({ project }: { project: Project }) {
  const path = '/projects/' + project.id + '/configuration/reasons';
  const data = useProcurement<ReasonList>(path);
  return <Section title="Lý do phát sinh">
    <Pending loading={data.isPending} error={data.error}/>
    {data.data && <Reasons key={data.data.revision} path={path} policy={data.data}/>}
  </Section>;
}

function Reasons({ path, policy }: { path: string; policy: ReasonList }) {
  const [rows, setRows] = useState(() => policy.reasons.map((value, id) => ({ id, value, loss: policy.classification?.[value] })));
  const [nextId, setNextId] = useState(policy.reasons.length);
  const [newReason, setNewReason] = useState('');
  const reasons = rows.map(row => row.value.trim());
  const duplicate = new Set(reasons.map(reason => reason.toLocaleLowerCase('vi'))).size !== reasons.length;
  const used = new Map((policy.usage ?? []).map(row => [row.reason, row.count]));
  const classification = Object.fromEntries(rows.flatMap(row => row.loss == null ? [] : [[row.value.trim(), row.loss]]));
  const unchanged = JSON.stringify(reasons) === JSON.stringify(policy.reasons) &&
    rows.every(row => row.loss === policy.classification?.[row.value]);
  return <CommandForm label="Lưu danh sách lý do" disabled={duplicate || reasons.some(row => !row || row.length > 120)
      || unchanged}
    confirm="Danh sách này sẽ thay thế danh sách lý do hiện hành bằng một phiên bản mới."
    request={() => ({ path, body: { reasons, classification, expectedRevision: policy.revision } })}>
    <Typography variant="body2" color="text.secondary">Phiên bản {policy.revision} · {rows.length}/100 lý do · {rows.filter(row => row.loss).length} tính thất thoát</Typography>
    {duplicate && <Alert severity="warning">Danh sách có lý do trùng.</Alert>}
    <Register title="Lý do đã cấu hình" rows={rows} rowKey={row => String(row.id)} headings={['Lý do phát sinh', 'Phân loại', 'Số dòng đã dùng', 'Thao tác']}
      render={(row) => [<TextField size="small" fullWidth value={row.value} disabled={used.has(row.value)} slotProps={{ htmlInput: { 'aria-label': 'Lý do ' + (row.id + 1), maxLength: 120 } }}
        onChange={event => setRows(current => current.map(item => item.id === row.id ? { ...item, value: event.target.value } : item))}/>,
      <Pick label={'Phân loại lý do ' + (row.id + 1)} value={row.loss == null ? '' : row.loss ? 'loss' : 'regular'} all="Chưa phân loại"
        set={value => setRows(current => current.map(item => item.id === row.id ? { ...item, loss: value ? value === 'loss' : undefined } : item))}
        choices={[choice('loss', 'Thất thoát'), choice('regular', 'Không thất thoát')]}/>, used.get(row.value) ?? 0,
      <Button type="button" color="error" disabled={used.has(row.value)} onClick={() => setRows(current => current.filter(item => item.id !== row.id))}>Bỏ khỏi danh sách</Button>]}/>
    <Stack direction={{ xs: 'column', sm: 'row' }} gap={1}>
      <TextField size="small" fullWidth label="Thêm lý do mới" value={newReason} onChange={event => setNewReason(event.target.value)}
        slotProps={{ htmlInput: { maxLength: 120 } }}/>
      <Button type="button" variant="outlined" disabled={!newReason.trim() || rows.length >= 100} onClick={() => {
        setRows(current => [...current, { id: nextId, value: newReason.trim(), loss: undefined }]); setNextId(nextId + 1); setNewReason('');
      }}>Thêm lý do</Button>
    </Stack>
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
  const [offset, page] = useState(0);
  const [editing, edit] = useState<string[]>();
  const [historyOpen, openHistory] = useState(false);
  const [restoreRevision, setRestoreRevision] = useState('');
  const history = useProcurement<{ revision: number; recordedAt: string | null }[]>(write && historyOpen ? path + '/history' : null);
  if (current.isError && !(current.error instanceof ProcurementError && current.error.status === 404)) return <Pending error={current.error}/>;
  const definitions = [['cats', 'Hạng mục'], ['catmap', 'Loại theo hạng mục'], ['types', 'Loại vật tư'], ['brands', 'Hãng sản xuất'],
    ['countries', 'Xuất xứ'], ['units', 'Đơn vị tính']] as const;
  const settings = current.data?.settings;
  const pair = tab === 'catmap';
  const pairs = settings?.pairs ?? [];
  const rowsByTab: Record<string, string[][]> = {
    cats: [...new Set(pairs.map(row => row.category))].map(code => [code]),
    catmap: pairs.map(row => [row.category, row.type]),
    types: [...new Set(pairs.map(row => row.type))].map(code => [code]),
    brands: (settings?.brands ?? []).map(code => [code]),
    countries: (settings?.origins ?? []).map(code => [code]),
    units: (units.data ?? []).map(unit => [unit.code ?? '', unit.name]),
  };
  const rows = rowsByTab[tab].filter(row => row.join(' ').toLocaleLowerCase('vi').includes(search.trim().toLocaleLowerCase('vi')));
  const writable = write && Boolean(settings) && ['catmap', 'brands', 'countries'].includes(tab) && !current.isPending;
  return <Section title="Thư viện quy ước đặt mã">
    <Alert severity="info" icon={false}>
      <Typography variant="subtitle2" fontWeight={750}>Cấu trúc mã vật tư</Typography>
      <Typography variant="body2">Hạng mục _ Loại _ Thông số _ Hãng _ Xuất xứ</Typography>
      <Typography variant="body2">Dùng dấu gạch ngang giữa các thông số. Viết 0,58 thành 0c58.</Typography>
    </Alert>
    {write && !settings && !current.isPending && <ConventionInitialize path={path}/>}
    <Tabs value={tab} onChange={(_, value: string) => { setTab(value); setSearch(''); page(0); }} variant="scrollable" scrollButtons="auto" aria-label="Thư viện quy ước">
      {definitions.map(([id, label]) => <Tab key={id} value={id} label={label + ' (' + rowsByTab[id].length + ')'}/>)}
    </Tabs>
    <Stack direction="row" gap={1} flexWrap="wrap">
      <TextField label="Tìm mã hoặc tên" size="small" value={search} onChange={event => { setSearch(event.target.value); page(0); }}/>
      {writable && <Button variant="contained" onClick={() => edit([])}>Thêm mã quy ước</Button>}
      {write && ['cats', 'types'].includes(tab) && <Button onClick={() => { setTab('catmap'); page(0); setSearch(''); }}>Sửa cặp hạng mục và loại</Button>}
      {write && settings && <Button onClick={() => { openHistory(true); setRestoreRevision(''); }}>Lịch sử quy ước</Button>}
    </Stack>
    <Pending loading={tab === 'units' ? units.isPending : current.isPending} error={tab === 'units' ? units.error : null}/>
    <Register title={definitions.find(([id]) => id === tab)?.[1] ?? 'Quy ước'}
      rows={rows.slice(offset, offset + 25)} rowKey={row => row.join('/')}
      headings={[...(tab === 'units' ? ['ĐVT', 'Tên đơn vị'] : pair ? ['Mã hạng mục', 'Mã loại vật tư'] : ['Mã']), ...(writable ? ['Thao tác'] : [])]}
      render={row => writable ? [...row, <DetailButton onClick={() => edit(row)}>Chỉnh sửa</DetailButton>] : row}/>
    <Pagination offset={offset} count={rows.length} change={page}/>
    <DetailDrawer open={writable && Boolean(editing)} close={() => edit(undefined)} title={editing?.length ? 'Chỉnh sửa quy ước' : 'Thêm quy ước'}>
      {editing && writable && <ConventionEntry key={tab + ':' + current.data?.revision} path={path} tab={tab}
        policy={current.data} original={editing} close={() => { edit(undefined); page(0); }}/>}
    </DetailDrawer>
    <DetailDrawer open={historyOpen && write} close={() => openHistory(false)} title="Lịch sử quy ước">
      <Pending loading={historyOpen && history.isPending} error={history.error}/>
      {history.data && <Register title="Phiên bản quy ước" rows={history.data} rowKey={row => String(row.revision)}
        headings={['Phiên bản', 'Ngày ghi', 'Trạng thái']} render={row => [row.revision, date(row.recordedAt), row.revision === current.data?.revision ? 'Đang áp dụng' : 'Lịch sử']}/>}
      {history.data && current.data && history.data.length > 1 && <CommandForm label="Khôi phục phiên bản" disabled={!restoreRevision}
        confirm={'Dùng nội dung phiên bản ' + restoreRevision + ' để tạo phiên bản quy ước mới?'}
        request={() => ({ path: path + '/restore', body: { expectedRevision: current.data?.revision, revision: Number(restoreRevision), confirm: true } })}
        onDone={() => { setRestoreRevision(''); openHistory(false); page(0); }}>
        <Pick label="Phiên bản cần khôi phục" value={restoreRevision} set={setRestoreRevision}
          choices={history.data.filter(row => row.revision !== current.data?.revision).map(row => choice(String(row.revision), 'Phiên bản ' + row.revision))}/>
      </CommandForm>}
    </DetailDrawer>
  </Section>;
}

function ConventionInitialize({ path }: { path: string }) {
  const [category, setCategory] = useState('');
  const [type, setType] = useState('');
  const [origin, setOrigin] = useState('');
  return <CommandForm label="Tạo phiên bản quy ước đầu tiên" inline disabled={[category, type, origin].some(value => !/^[A-Z0-9.-]{1,32}$/.test(value))}
    request={() => ({ path, body: { expectedRevision: 0, settings: { pairs: [{ category, type }], brands: [], origins: [origin] } } })}>
    <TextField label="Mã hạng mục đầu tiên" size="small" value={category} onChange={event => setCategory(event.target.value.toUpperCase())}/>
    <TextField label="Mã loại đầu tiên" size="small" value={type} onChange={event => setType(event.target.value.toUpperCase())}/>
    <TextField label="Mã xuất xứ đầu tiên" size="small" value={origin} onChange={event => setOrigin(event.target.value.toUpperCase())}/>
  </CommandForm>;
}

function ConventionEntry({ path, tab, policy, original, close }: {
  path: string; tab: string; policy?: ConventionPolicy; original: string[]; close: () => void;
}) {
  const [code, setCode] = useState(original[0] ?? '');
  const [type, setType] = useState(original[1] ?? '');
  const pair = tab === 'catmap';
  const settings = policy?.settings ?? { pairs: [], brands: [], origins: [] };
  const current = pair ? settings.pairs.map(row => [row.category, row.type]) : (tab === 'brands' ? settings.brands : settings.origins).map(row => [row]);
  const other = current.filter(row => row.join('/') !== original.join('/'));
  const next = pair ? [code, type] : [code];
  const duplicate = other.some(row => row.join('/') === next.join('/'));
  const save = (remove: boolean) => {
    const entries = remove ? other : [...other, next];
    const replacement = pair ? { pairs: entries.map(([category, type]) => ({ category, type })) }
      : { [tab === 'brands' ? 'brands' : 'origins']: entries.map(row => row[0]) };
    return { path, body: { expectedRevision: policy?.revision ?? 0, settings: { ...settings, ...replacement } } };
  };
  const field = (label: string, value: string, set: (value: string) => void) =>
    <TextField label={label} size="small" value={value} onChange={event => set(event.target.value.toUpperCase())}
      slotProps={{ htmlInput: { maxLength: 32 } }} required/>;
  return <>
    <CommandForm label="Lưu phiên bản quy ước" disabled={duplicate || next.some(value => !/^[A-Z0-9.-]{1,32}$/.test(value))}
      request={() => save(false)} onDone={close}>
      {field(pair ? 'Mã hạng mục' : 'Mã', code, setCode)}
      {pair && field('Mã loại vật tư', type, setType)}
      {duplicate && <Alert severity="warning">Mã đã có trong danh sách.</Alert>}
      <Typography variant="caption">Chỉ dùng chữ cái A–Z, chữ số, dấu chấm và gạch ngang.</Typography>
    </CommandForm>
    {original.length > 0 && <CommandForm label="Bỏ quy ước" disabled={tab !== 'brands' && other.length === 0}
      confirm={'Bỏ ' + original.join('/') + ' khỏi phiên bản quy ước mới?'} request={() => save(true)} onDone={close}/>}
  </>;
}

interface NormRecord extends Norm {
  projectId: string; code: string; name: string; author: string | null; state: string; effective: boolean; lines: number; amount: number | null;
}
function NormRegister() {
  const navigate = useNavigate();
  const { project, projects, company, unit, projectType } = useProcurementContext();
  const [params] = useSearchParams();
  const [search, setSearch] = useState('');
  const [state, setState] = useState('');
  const [offset, page] = useState(0);
  const [detail, select] = useState<NormRecord>();
  const readable = (project ? [project] : projects).some(row => permits(row, 'norm.read', true));
  const register = useProcurement<Page<NormRecord> & { summary: { state: string; count: number }[] }>(readable
    ? '/norm-register' + query({ projectId: project?.id, companyId: company, unitId: unit, projectType, search, state, offset }) : null);
  const rows = useProcurement<NormDetail>(detail ? '/projects/' + detail.projectId + '/norms/' + detail.id : null);
  const link = (id: string, revision?: string) => {
    const next = new URLSearchParams(params);
    next.set('project', id);
    next.set('view', 'norm-request');
    next.set('edit', '1');
    if (revision) next.set('revision', revision);
    return '/procurement/projects?' + next;
  };
  const writers = (project ? [project] : projects).filter(row => permits(row, 'norm.write', true));
  const pricers = (project ? [project] : projects).filter(row => permits(row, 'norm.price', true));
  return <Section title="Sổ hồ sơ định mức">
    {writers.length > 0 && <Pick label="Lập đề xuất định mức cho dự án" value="" set={id => {
      if (id) navigate(link(id));
    }} choices={writers.map(row => choice(row.id, row.code + ' · ' + row.name))}/>}
    {pricers.length > 0 && <Pick label="Mở trang áp giá của dự án" value="" set={id => {
      if (id) navigate(link(id) + '&pricing=1');
    }} choices={pricers.map(row => choice(row.id, row.code + ' · ' + row.name))}/>}
    {readable && <>
      <Stack direction="row" flexWrap="wrap" gap={1}>
        <TextField size="small" label="Tìm dự án hoặc số hồ sơ" value={search} onChange={event => { setSearch(event.target.value); page(0); }}/>
        <Pick label="Trạng thái hồ sơ" value={state} set={value => { setState(value); page(0); }}
          choices={(register.data?.summary ?? []).map(row => choice(row.state, statusLabel(row.state) + ' (' + row.count + ')'))} all="Tất cả"/>
      </Stack>
      <Pending loading={register.isPending} error={register.error}/>
      {register.data && <>
        <Register sticky title="Hồ sơ định mức" rows={register.data.items} rowKey={row => row.id}
          headings={['Hồ sơ', 'Dự án', 'Người lập', 'Ngày ghi', 'Số dòng', 'Tổng vật tư', 'Trạng thái', 'Hiệu lực']}
          render={row => [<DetailButton onClick={() => select(row)}>{row.sourceNumber ?? 'Phiên bản ' + row.revision}</DetailButton>,
            row.code + ' · ' + row.name, row.author, date(row.recordedAt), row.lines, money(row.amount), <Status value={row.state}/>,
            row.effective ? 'Đang áp dụng' : '—']}/>
        <Pagination offset={offset} count={register.data.count} change={page}/>
      </>}
    </>}
    <DetailDrawer open={Boolean(detail)} title={detail?.sourceNumber ?? 'Hồ sơ định mức'} subtitle={detail?.name} wide close={() => select(undefined)}
      footer={detail && procLink(link(detail.projectId, detail.id), 'Mở trang định mức')}>
      <Pending loading={Boolean(detail) && rows.isPending} error={rows.error}/>
      {rows.data && <Register sticky title="Vật tư" rows={rows.data.lines} rowKey={row => row.id} headings={['Mã', 'ĐVT', 'Số lượng', 'Đơn giá']}
        render={row => [row.materialCode, row.unitSnapshot, number(row.quantity), money(row.referencePrice)]}/>}
    </DetailDrawer>
  </Section>;
}

function Norms({ project, view = 'all' }: { project: Project; view?: 'all' | 'norm' | 'norm-request' }) {
  const root = '/projects/' + project.id;
  const canWrite = permits(project, 'norm.write', true);
  const canRead = permits(project, 'norm.read', true);
  const canPrice = permits(project, 'norm.price', true);
  const [lines, setLines] = useState<EditLine[]>([emptyLine()]);
  const [params] = useSearchParams();
  const [selected, select] = useState(params.get('revision') ?? '');
  const [tab, setTab] = useState(canPrice && (params.get('pricing') === '1' || !canWrite && (view === 'norm-request' || !canRead)) ? 'pricing'
    : view === 'norm-request' || !canRead ? 'approval' : 'materials');
  const [search, setSearch] = useState('');
  const [last, setLast] = useState('');
  const [signer, setSigner] = useState('');
  const [second, setSecond] = useState('');
  const [third, setThird] = useState('');
  const [pricer, choosePricer] = useState('');
  const [mode, changeMode] = useState(view === 'norm-request' ? 'supplements' : 'new');
  const [prices, setPrices] = useState<Record<string, string>>({});
  const [pricingFlow, setPricingFlow] = useState('');
  const register = useProcurement<Page<Norm>>(canRead ? root + '/norms' : null);
  const revision = selected || last || register.data?.items[0]?.id || '';
  const materials = useProcurement<Page<Material>>(canWrite ? root + '/materials?limit=100' : null);
  const detail = useProcurement<NormDetail>(canRead && revision ? root + '/norms/' + revision : null);
  const pricingDraft = useProcurement<{ revisionId: string | null; lines: NormPricingLine[] }>(canPrice && tab === 'pricing'
    ? root + '/norms/pricing-first/lines' : null);
  const editable = lines.map(row => ({ materialId: row.materialId, quantity: Number(row.quantity), referencePrice: row.price ? Number(row.price) : null }));
  const signers = [signer, second, third].filter(Boolean);
  const normLines = detail.data?.lines ?? [];
  const matches = normLines.filter(row => row.materialCode.toLocaleLowerCase('vi').includes(search.trim().toLocaleLowerCase('vi')));
  const flow = pricingFlow || (pricingDraft.data?.revisionId || !canRead ? 'first' : 'approved');
  const pricingLines = flow === 'first' ? pricingDraft.data?.lines ?? [] : normLines;
  const pricingRevision = flow === 'first' ? pricingDraft.data?.revisionId : revision;
  const values = pricingLines.flatMap(row => prices[row.id] ? [{ lineId: row.id, unitPrice: Number(prices[row.id]) }] : []);
  const pricingSigners = flow === 'first' ? [signer, second].filter(Boolean) : signers;
  const canSeePrice = permits(project, 'price.read', true);
  return <Stack gap={2}>
    <Tabs value={tab} onChange={(_, value: string) => setTab(value)} aria-label="Nghiệp vụ định mức" variant="scrollable">
      {canRead && <Tab label="Vật tư" value="materials"/>}<Tab label="Lập và trình duyệt" value="approval"/>
      {canPrice && <Tab label="Áp giá" value="pricing"/>}
      {canRead && <Tab label="Lịch sử phiên bản" value="history"/>}
    </Tabs>
    {canRead && <Section title="Phiên bản định mức đang xem">
      <Pending loading={register.isPending} error={register.error}/>
      <Pick label="Phiên bản định mức" value={revision} set={value => { select(value); setPrices({}); }}
        choices={[...(register.data?.items ?? []).map(row => choice(row.id, 'Phiên bản ' + row.revision + ' · ' + date(row.recordedAt))),
          ...(revision && !register.data?.items.some(row => row.id === revision) ? [choice(revision, 'Phiên bản đang xem')] : [])]}/>
      {revision && permits(project, 'report.export', true) && <ExportButton path={root + '/norms/' + revision + '/export'} name="Dinh muc.xlsx"/>}
    </Section>}
    {tab === 'materials' && canRead && <Section title="Vật tư định mức">
      <TextField type="search" size="small" label="Tìm mã vật tư trong định mức" value={search} onChange={event => setSearch(event.target.value)}/>
      <Pending loading={Boolean(revision) && detail.isPending} error={detail.error}/>
      {detail.data && <Register sticky title="Dòng định mức" rows={matches} rowKey={row => row.id}
        headings={['Mã hàng', 'ĐVT', 'Định mức', ...(canSeePrice ? ['Đơn giá'] : [])]}
        render={row => [row.materialId ? row.materialCode : (row.materialCode || '—') + ' · Chưa liên kết danh mục',
          row.unitSnapshot, number(row.quantity), ...(canSeePrice ? [money(row.referencePrice)] : [])]}/>}
    </Section>}
    {tab === 'history' && register.data && <Section title="Lịch sử định mức">
      <Register sticky title="Lịch sử định mức" rows={register.data.items} rowKey={row => row.id}
        headings={['Phiên bản', 'Số hồ sơ', 'Ngày ghi']} render={row => [<Button size="small" onClick={() => {
          select(row.id); setPrices({}); setTab('materials');
        }}>Phiên bản {row.revision}</Button>, row.sourceNumber, date(row.recordedAt)]}/>
    </Section>}
    {tab === 'approval' && canWrite && <Section title={view === 'norm-request' ? 'Lập đề xuất định mức vật tư' : 'Lập định mức'}>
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
    {tab === 'approval' && canWrite && view !== 'norm-request' && <Section title="Nhập định mức từ Excel"><WorkbookForm id={project.id} kind="norm" done={result => { setLast(result.id); select(''); }}/></Section>}
    {tab === 'pricing' && canPrice && <Section title="Áp giá và trình ký">
      <Pick label="Luồng áp giá" value={flow} set={value => { setPricingFlow(value); setPrices({}); }}
        choices={[...(canRead ? [choice('approved', 'Áp giá sau duyệt định mức')] : []), choice('first', 'Bổ sung áp giá trước')]}/>
      <Pending loading={flow === 'first' ? pricingDraft.isPending : Boolean(revision) && detail.isPending}
        error={flow === 'first' ? pricingDraft.error : detail.error}/>
      {!pricingRevision && flow === 'first' && pricingDraft.isSuccess && <Alert severity="info">Bạn chưa có dòng áp giá trước được giao.</Alert>}
      {pricingRevision && <CommandForm label="Trình ký giá" disabled={!values.length || values.length > 500 || values.some(row => row.unitPrice <= 0)
        || new Set(pricingSigners).size !== pricingSigners.length
        || (flow === 'first' ? values.length !== pricingLines.length || !pricingSigners.length : pricingSigners.length !== 3)}
        request={() => ({ path: root + (flow === 'first' ? '/norms/pricing-first/submit' : '/norms/pricing'),
          body: { previousRevisionId: pricingRevision, signers: pricingSigners, values } })} onDone={() => setPrices({})}>
        {flow === 'first' && <Typography variant="body2">Điền giá cho tất cả dòng được giao trước khi trình ký.</Typography>}
        <Register title="Áp giá theo dòng" sticky rows={pricingLines} rowKey={row => row.id}
          headings={['Mã hàng', 'ĐVT', 'Khối lượng', 'Giá hiện có', 'Giá đề nghị']}
          render={row => [row.materialCode, row.unitSnapshot, row.quantity, money(row.referencePrice),
            <DecimalField size="small" label={'Giá đề nghị · ' + row.materialCode + ' · dòng ' + (pricingLines.indexOf(row) + 1)} value={prices[row.id] ?? ''}
              change={value => setPrices(current => ({ ...current, [row.id]: value }))} min={0}/>]}/>
        <Participant project={project.id} kind="norm-price" label="Người duyệt giá thứ nhất" value={signer} set={setSigner}/>
        <Participant project={project.id} kind="norm-price" label="Người duyệt giá thứ hai" value={second} set={setSecond}/>
        {flow !== 'first' && <Participant project={project.id} kind="norm-price" label="Người duyệt giá thứ ba" value={third} set={setThird}/>}
      </CommandForm>}
    </Section>}
  </Stack>;
}

export default function Projects() {
  const { workspace, projects, project } = useProcurementContext();
  const location = useLocation();
  const [params] = useSearchParams();
  const screen = procurementPage(location.pathname, params);
  const mode = screen?.view ?? 'detail';
  const [selection, select] = useState<{ mode: string; id: string }>();
  const [creating, showCreate] = useState(false);
  const active = !project && selection?.mode === mode ? projects.find(row => row.id === selection.id) : undefined;
  if (mode === 'access' && !project) return <Stack gap={2}><PageHeader title="Phân quyền dự án"/><AccessMatrix/></Stack>;
  if (mode === 'norm-request' && (!project || params.get('edit') !== '1'))
    return <Stack gap={2}><PageHeader title="Đề xuất định mức">{project?.name}</PageHeader><NormRegister/></Stack>;
  return <Stack gap={2}><PageHeader title={screen?.label ?? 'Dự án triển khai'}
    actions={!project && mode === 'detail' && workspace.creation.length > 0 &&
      <Button variant="contained" onClick={() => showCreate(true)}>Tạo dự án</Button>}>{project?.name}</PageHeader>
    {!project && <><Section title={mode === 'detail' ? 'Danh sách dự án' : 'Chọn dự án'}>
      <Register title="Dự án triển khai" headings={['Mã dự án', 'Tên dự án', 'Công ty', 'Đơn vị']}
        rows={mode === 'detail' ? projects : projects.filter(row => screen?.actions.some(action => permits(row, action)))}
        rowKey={row => row.id} render={row => [row.code,
          ['norm', 'norm-request', 'access', 'import', 'conventions', 'reasons'].includes(mode)
            ? procLink('/procurement/projects?' + new URLSearchParams([...params, ['project', row.id]]), row.name)
            : <DetailButton key="project" onClick={() => select({ mode, id: row.id })}>{row.name}</DetailButton>, row.company, row.unit]}/>
    </Section></>}
    {mode === 'detail' && creating && <ProjectCreate close={() => showCreate(false)}/>}
    <DetailDrawer open={Boolean(active)} close={() => select(undefined)} title={active?.name ?? 'Chi tiết dự án'} subtitle={active?.code} wide>
      {active && <ProjectScreen key={active.id + ':' + mode} mode={mode} project={active}/>}
    </DetailDrawer>
    {project && <ProjectScreen key={project.id + ':' + mode} mode={mode} project={project}/>}
  </Stack>;
}

function ProjectScreen({ mode, project }: { mode: string; project: Project }) {
  const config = mode === 'detail' && (permits(project, 'project.read') || permits(project, 'project.configure', true));
  const detail = useProcurement<ProjectDetail>(config ? '/projects/' + project.id : null);
  const current = procurementScreens.find(item => item.to === '/procurement/projects' && item.view === (mode === 'detail' ? undefined : mode));
  if (current && !current.actions.some(action => permits(project, action)))
    return <Alert severity="info">Bạn chưa được cấp quyền ở dự án này.</Alert>;
  switch (mode) {
    case 'detail': return <><Pending loading={config && detail.isPending} error={detail.error}/><ProjectConfiguration key={detail.data?.version} project={project} value={detail.data}/></>;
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

type WorkbookKind = 'norm' | 'proposal' | 'quote' | 'catalog';
type QueuedWorkbook = { id: string; file: File; kind?: WorkbookKind; done?: boolean };
function workbookKind(name: string): WorkbookKind | undefined {
  const task = name.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase().replaceAll('đ', 'd').replace(/\.xlsx$/i, '');
  if (/(?:^|[_\s-])pdg[-_\s]*dx[-_\s]*\d/.test(task)) return 'quote';
  if (/(?:^|[_\s-])th\.|phe duyet dinh muc/.test(task)) return 'norm';
  if (/(?:^|[_\s-])dx[-_\s]*\d|lenh[\s_-]+de[\s_-]+xuat[\s_-]+vat[\s_-]+tu/.test(task)) return 'proposal';
  return undefined;
}

function ImportFiles({ project }: { project: Project }) {
  const forms = [
    { id: 'norm', label: 'Định mức', allowed: permits(project, 'norm.write', true) },
    { id: 'proposal', label: 'Đề xuất vật tư', allowed: permits(project, 'proposal.write', true) },
    { id: 'quote', label: 'So sánh nhà cung cấp', allowed: permits(project, 'evaluation.write', true) },
    { id: 'catalog', label: 'Mã vật tư', allowed: permits(project, 'catalog.request', true) },
  ] as const;
  const choices = forms.filter(row => row.allowed);
  const [files, setFiles] = useState<QueuedWorkbook[]>([]);
  const [selection, select] = useState('');
  const [warning, warn] = useState('');
  const selected = files.find(row => row.id === selection);
  const update = (id: string, patch: Partial<QueuedWorkbook>) => setFiles(items => items.map(row => row.id === id ? { ...row, ...patch } : row));
  function enqueue(picked: FileList | null) {
    const sources = [...(picked ?? [])];
    if (!sources.length) return;
    const valid = sources.filter(file => /\.xlsx$/i.test(file.name) && file.size > 0);
    const newItems = valid.slice(0, 20 - files.length).map(file => ({ id: crypto.randomUUID(), file, kind: workbookKind(file.name) }));
    warn(valid.length !== sources.length ? 'Chỉ nhận tệp XLSX có nội dung.' : newItems.length !== valid.length ? 'Hàng đợi chứa tối đa 20 tệp.' : '');
    setFiles(items => [...items, ...newItems]);
    if (newItems.length > 0) select(newItems[0].id);
  }
  const kind = selected && choices.find(row => row.id === selected.kind)?.id;
  return <Section title="Hàng đợi nhập Excel">
    <Typography variant="body2" color="text.secondary">
      Tên tệp có thể dùng mẫu Mã dự án_Tên dự án_Nhiệm vụ. Nhận diện TH, ĐX và PDG-ĐX theo tên. Kiểm tra loại tệp và xem trước từng tệp để nhập.
    </Typography>
    <Button component="label" variant="outlined" onDragOver={event => event.preventDefault()}
      onDrop={event => { event.preventDefault(); enqueue(event.dataTransfer.files); }}
      sx={{ borderStyle: 'dashed', py: 3 }}>
      Kéo thả hoặc chọn tệp XLSX
      <input type="file" hidden multiple accept=".xlsx" aria-label="Chọn nhiều tệp XLSX"
        onChange={event => { enqueue(event.target.files); event.target.value = ''; }}/>
    </Button>
    {warning && <Alert severity="warning">{warning}</Alert>}
    {files.length > 0 && <Register title="Tệp trong hàng đợi" rows={files} rowKey={row => row.id} headings={['Tệp', 'Loại nhận diện', 'Trạng thái', '']}
      render={row => [<Button size="small" aria-pressed={selection === row.id} onClick={() => select(row.id)}>{row.file.name}</Button>,
        forms.find(form => form.id === row.kind)?.label ?? 'Cần chọn loại', row.done ? 'Đã nhập' : 'Chờ xử lý',
        <Button size="small" onClick={() => setFiles(items => items.filter(item => item.id !== row.id))}>Bỏ khỏi hàng đợi</Button>]}/>}
    {selected && !selected.done && <>
      <Pick label="Loại tệp đang xử lý" value={kind ?? ''} set={value => update(selected.id, { kind: value as WorkbookKind })}
        choices={choices.map(row => choice(row.id, row.label))}/>
      {kind === 'quote' ? <QueuedQuotation key={selected.id} project={project.id} file={selected.file} done={() => update(selected.id, { done: true })}/>
        : kind && <WorkbookForm key={selected.id + ':' + kind} id={project.id} kind={kind} source={selected.file} done={() => update(selected.id, { done: true })}/>}
    </>}
  </Section>;
}

function QueuedQuotation({ project, file, done }: { project: string; file: File; done: () => void }) {
  const [search, setSearch] = useState('');
  const [selected, select] = useState('');
  const proposals = useProcurement<Page<Proposal>>('/proposals' + query({ projectId: project, view: 'quotes', search, limit: 25 }));
  const proposal = proposals.data?.items.find(row => row.id === selected);
  return <>
    <TextField size="small" label="Tìm số đề xuất đã duyệt" value={search} onChange={event => { setSearch(event.target.value); select(''); }}/>
    <Pending loading={proposals.isPending} error={proposals.error}/>
    <Pick label="Đề xuất cho bảng giá" value={selected} set={select}
      choices={(proposals.data?.items ?? []).map(row => choice(row.id, row.businessNumber ?? row.id))}/>
    {proposal && <QuotationWorkbook key={proposal.revisionId} source={file}
      path={'/proposals/' + proposal.id + '/revisions/' + proposal.revisionId + '/workbooks/quotation'} done={done}/>}
  </>;
}
