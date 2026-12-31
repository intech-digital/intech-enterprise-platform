import { useEffect, useId, useMemo, useState, type ReactNode } from 'react';
import { Alert, Box, Button, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel, Stack, Switch, Tab, Tabs, TextField, Typography } from '@mui/material';
import { useIsMutating, useQueries, useQuery } from '@tanstack/react-query';
import { Link as RouterLink, useBlocker, useLocation, useNavigate, useSearchParams } from 'react-router-dom';
import { permits, previewCode, ProcurementError, query, readProcurement, useProcurement, type Choice, type Creation, type Outcome, type Page, type Project } from './api';
import { emptyLine, hasMaterialEdits, materialLineErrors, MaterialEntryFooter, MaterialLines, Participant, QuotationWorkbook, validMaterialLines, WorkbookForm, WorkbookTemplate, workbookSizeLimit, type EditLine } from './forms';
import { EmptyState, StatusIndicator, useKept } from '../ui';
import { DecimalField, CommandForm, DetailButton, DetailDrawer, ExportButton, FormGrid, PageHeader, Pagination, Pending, Pick, RecordFacts, Register, Section, Status, choice, date, money, number, procLink, statusLabel } from './shared';
import { useProcurementContext } from './Workspace';
import { useSession } from '../session';
import { ProjectPickerDialog, RequiredProject } from './scope';
import { projectTypes } from './scope';
import Administration, { AccessMatrix } from './Administration';
import { procurementPage, procurementScreens } from './navigation';
import type { Proposal } from './Proposals';
import { at as dateTime, NormDetail, normPageLink, NormView, NormWithdraw, useNormHistory, versionName, type NormRecord } from './NormView';
import { NormDraftEditor } from './NormDraft';
import { detailContent, type NormDetailData, type NormUsage } from './normModel';

interface ProjectDetail extends Choice {
  hasNorm: boolean | null; version: number; projectType: string | null; contractAfterVat: number | null;
  taxCode: string | null; address: string | null; shortName?: string | null;
}
interface Material extends Choice { unitId: string; unit: string }
interface NormPricingLine { id: string; materialCode: string; unitSnapshot: string | null; quantity: number | null; referencePrice?: number | null }
interface CodeRequest {
  id: string; proposedCode: string; description: string; unit: string; recordedAt: string; requester: string;
  state: string; roundId: string; projectId: string; signers: { name: string; outcome: string | null }[];
}

const taxCodePattern = /^[0-9]{10}(?:-[0-9]{3})?$/;
const taxCodeHelp = '10 chữ số, hoặc 10 chữ số và hậu tố chi nhánh -XXX.';
const shortNameHelp = 'Dùng trong mã đơn hàng, ví dụ 540ISV_DUANMAU_NCCMAU.';
const creationKey = (row: Creation) => row.companyId + '/' + (row.businessUnitId ?? '');

function projectPrefixes(scope: Creation | undefined, projects: Project[]) {
  if (!scope) return [];
  const companyCode = scope.companyCode?.toUpperCase() ?? '';
  const defaults = companyCode === 'INSTI' ? ['IST.ISV.'] : companyCode === 'ISV' ? ['ISV.ISV.'] :
    /^[A-Z0-9]+$/.test(companyCode) ? [companyCode + '.ISV.', companyCode + '.'] : [];
  return [...new Set([...defaults, ...projects.filter(project => project.companyId === scope.companyId)
    .flatMap(project => project.code?.toUpperCase().match(/^[A-Z0-9]+\.[A-Z0-9]+\./) ?? [])])];
}

function ProjectCreate({ close, created }: { close: () => void; created: (outcome: Outcome, scope: Creation, projectType: string) => void }) {
  const { workspace } = useProcurementContext();
  const formId = useId();
  const saving = useIsMutating({ mutationKey: ['procurement', 'command'] }) > 0;
  const [scope, setScope] = useState('');
  const [prefix, setPrefix] = useState('');
  const [code, setCode] = useState('');
  const [name, setName] = useState('');
  const [shortName, setShortName] = useState('');
  const [projectType, setType] = useState('');
  const [contract, setContract] = useState('');
  const [taxCode, setTaxCode] = useState('');
  const [address, setAddress] = useState('');
  const [normOverride, setNorm] = useState<boolean>();
  const item = workspace.creation.find(row => creationKey(row) === scope);
  const hasNorm = normOverride ?? (item?.companyCode?.toUpperCase() !== 'INSTI');
  const prefixes = projectPrefixes(item, workspace.projects);
  const projectCode = code.trim();
  const invalidCode = projectCode.endsWith('.') || projectCode.includes('_');
  const invalidName = name.includes('_');
  const invalidTax = Boolean(taxCode.trim()) && !taxCodePattern.test(taxCode.trim());
  const invalidContract = Boolean(contract) && !/^0*[1-9][0-9]{0,19}$/.test(contract);
  const formAvailable = workspace.creation.every(row => row.companyCode !== undefined);
  const disabled = !formAvailable || !item || !projectCode || invalidCode || !name.trim() || invalidName || !projectType ||
    !contract || invalidContract || !taxCode.trim() || invalidTax;

  function applyPrefix(next: string) {
    setCode(current => {
      const suffix = prefix && current.toUpperCase().startsWith(prefix) ? current.slice(prefix.length).trimStart() : current.trim();
      return next && !suffix.toUpperCase().startsWith(next) ? next + suffix : suffix;
    });
    setPrefix(next);
  }

  function chooseScope(value: string) {
    setScope(value);
    const next = workspace.creation.find(row => creationKey(row) === value);
    if (next?.companyId !== item?.companyId)
      applyPrefix(projectPrefixes(next, workspace.projects)[0] ?? '');
  }

  return <DetailDrawer open close={() => { if (!saving) close(); }} title="Tạo dự án" footer={<>
    <Button onClick={close} disabled={saving}>Hủy</Button>
    <Button type="submit" form={formId} variant="contained" disabled={disabled || saving}>{saving ? 'Đang tạo…' : 'Tạo dự án'}</Button>
  </>}>
    {!formAvailable && <Alert severity="warning">API mua hàng cần được cập nhật để lưu đầy đủ thông tin dự án.</Alert>}
    <CommandForm formId={formId} label="Tạo dự án" disabled={disabled} onDone={outcome => created(outcome, item!, projectType)}
      request={() => ({ path: '/projects', body: { companyId: item!.companyId, businessUnitId: item!.businessUnitId,
        code: projectCode, name: name.trim(), hasNorm, projectType, contractAfterVat: contract, taxCode: taxCode.trim(), address: address.trim(), shortName: shortName.trim() } })}>
      <Pick label="Công ty và đơn vị" required disabled={saving} value={scope} set={chooseScope}
        choices={workspace.creation.map(row => choice(creationKey(row), row.company + ' · ' + (row.unit ?? 'Cấp công ty')))}/>
      <FormGrid>
        <Pick label="Đầu mã (khách hàng)" value={prefix} set={applyPrefix} disabled={!item || saving} all="Tự nhập mã"
          choices={prefixes.map(value => choice(value, value + '…'))}/>
        <TextField label="Mã dự án" size="small" value={code} onChange={event => setCode(event.target.value)} required disabled={!item || saving}
          error={invalidCode} helperText={invalidCode ? 'Điền đủ mã và bỏ dấu gạch dưới.' : undefined}
          slotProps={{ htmlInput: { maxLength: 120 } }}/>
      </FormGrid>
      <TextField label="Tên dự án" size="small" value={name} onChange={event => setName(event.target.value)} required disabled={saving}
        error={invalidName} helperText={invalidName ? 'Tên dự án không được chứa dấu gạch dưới.' : undefined}
        slotProps={{ htmlInput: { maxLength: 400 } }}/>
      <TextField label="Tên viết tắt dự án" size="small" value={shortName} onChange={event => setShortName(event.target.value)} disabled={saving}
        helperText={shortNameHelp} slotProps={{ htmlInput: { maxLength: 40 } }}/>
      <FormGrid>
        <Pick label="Loại dự án" required disabled={saving} value={projectType} set={setType} choices={projectTypes}/>
        <DecimalField label="Hợp đồng sau VAT (VND)" size="small" required whole min={1} value={contract} change={setContract} disabled={saving}
          error={invalidContract} helperText={invalidContract ? 'Nhập giá trị nguyên VND lớn hơn 0, tối đa 20 chữ số.' : undefined}/>
      </FormGrid>
      <FormGrid>
        <TextField label="Mã số thuế" size="small" value={taxCode} onChange={event => setTaxCode(event.target.value)} required disabled={saving}
          error={invalidTax} helperText={taxCodeHelp} slotProps={{ htmlInput: { maxLength: 14 } }}/>
        <TextField label="Địa chỉ dự án" size="small" value={address} onChange={event => setAddress(event.target.value)} disabled={saving}
          slotProps={{ htmlInput: { maxLength: 400 } }}/>
      </FormGrid>
      <NormSwitch value={hasNorm} change={setNorm} disabled={saving}/>
      <Typography variant="body2" color="text.secondary">Khi nhập Excel, đặt tên tệp theo mẫu Mã dự án_Tên dự án_Nhiệm vụ.</Typography>
    </CommandForm>
  </DetailDrawer>;
}

function NormSwitch({ value, change, disabled }: { value: boolean; change: (checked: boolean) => void; disabled?: boolean }) {
  return <Box>
    <FormControlLabel control={<Switch checked={value} disabled={disabled} onChange={event => change(event.target.checked)}/>} label="Áp định mức"/>
    <Typography variant="body2" color="text.secondary">
      {value ? 'Đề xuất vật tư được đối chiếu với định mức của dự án.' : 'Dự án có thể lập đề xuất theo luồng dành cho dự án không áp định mức.'}
    </Typography>
  </Box>;
}

const canOpenNorms = (project: Project) =>
  ['norm.read', 'norm.write', 'norm.price'].some(action => permits(project, action, true));

const projectPage = (project: Project, view?: string) => '/procurement/projects' + query({ project: project.id, view });

function ProjectDependencies({ project, counts }: { project: Project; counts: Record<string, number> }) {
  const allows = (action: string) => permits(project, action, true);
  const projectId = project.id;
  const inventory = '/procurement/inventory' + query({ project: projectId });
  const link = (allowed: boolean, to: string, label: string) => allowed ? procLink(to, label) : null;
  const dependencies: Record<string, { label: string; links: ReactNode[] }> = {
    norms: { label: 'Định mức', links: [link(canOpenNorms(project), projectPage(project, 'norm'), 'Định mức dự án')] },
    proposals: { label: 'Đề xuất', links: [link(permits(project, 'proposal.read'), '/procurement/proposals' + query({ project: projectId, view: 'project' }), 'Đề xuất của dự án')] },
    moves: { label: 'Bút toán kho', links: [link(allows('inventory.read'), '/procurement/inventory' + query({ project: projectId, open: 'ledger' }), 'Sổ vật tư')] },
    warehouses: { label: 'Kho', links: [link(allows('inventory.read'), projectPage(project) + '#project-warehouses', 'Kho công trình')] },
    materials: { label: 'Vật tư', links: [link(allows('catalog.read') || allows('catalog.maintain'), projectPage(project, 'catalog'), 'Thư viện mã hạng mục')] },
    suppliers: { label: 'Nhà cung cấp', links: [link(allows('supplier.read'), '/procurement/suppliers' + query({ project: projectId }), 'Thông tin NCC')] },
    requests: { label: 'Yêu cầu mã', links: [link(allows('catalog.read'), projectPage(project, 'code-request') + '#project-code-requests', 'Phiếu tạo mã mới')] },
    inspections: { label: 'Biên bản kiểm tra', links: [link(allows('inspection.write') || allows('inspection.approve'), inventory + '#project-inspections', 'Biên bản kiểm tra')] },
    stocktakes: { label: 'Kiểm kê kho', links: [link(allows('inventory.read') || allows('inspection.write') || allows('inspection.approve'),
      '/procurement/inventory' + query({ project: projectId, view: 'stocktake' }), 'Kiểm kê kho')] },
    documents: { label: 'Chứng từ', links: [link(permits(project, 'attachment.read'), '/procurement/documents' + query({ project: projectId }) + '#project-order-documents', 'Chứng từ mua hàng')] },
    policies: { label: 'Cấu hình nghiệp vụ', links: [
      link(allows('catalog.read') || allows('business_config.write'), projectPage(project, 'conventions'), 'Quy ước đặt mã'),
      link(allows('business_config.write'), projectPage(project, 'reasons'), 'Lý do phát sinh'),
      link(allows('report.read') && allows('price.read'), '/procurement/reports' + query({ project: projectId }) + '#project-order-bonus', 'Thưởng đơn hàng'),
    ] },
  };
  return <Register title="Hồ sơ phụ thuộc" headings={['Nhóm hồ sơ', 'Số lượng', 'Xem hồ sơ']} rows={Object.entries(counts)}
    rowKey={entry => entry[0]} render={([key, total]) => {
      const group = dependencies[key];
      const links = group?.links.filter(Boolean);
      return [group?.label ?? key, number(total), links?.length ? <Stack direction="row" gap={2} flexWrap="wrap">
        {links.map((item, index) => <Box key={index}>{item}</Box>)}
      </Stack> : '—'];
    }}/>;
}

function ProjectConfiguration({ project, value }: { project: Project; value?: ProjectDetail }) {
  const [name, setName] = useState(value?.name ?? project.name);
  const [shortName, setShortName] = useState(value?.shortName ?? '');
  const [hasNorm, norm] = useState(value?.hasNorm === true);
  const [projectType, setType] = useState(value?.projectType ?? '');
  const [contract, setContract] = useState(value?.contractAfterVat?.toString() ?? '');
  const [taxCode, setTaxCode] = useState(value?.taxCode ?? '');
  const [address, setAddress] = useState(value?.address ?? '');
  const invalidTax = Boolean(taxCode.trim()) && !taxCodePattern.test(taxCode.trim());
  const [code, setCode] = useState('');
  const [warehouse, setWarehouse] = useState('');
  const [dependencies, show] = useState(false);
  const [editing, edit] = useState(false);
  const canConfigure = permits(project, 'project.configure', true);
  const canReadContract = permits(project, 'contract.read', true);
  const canReadWarehouses = permits(project, 'inventory.read', true);
  const savedType = value ? value.projectType : project.projectType;
  const warehouses = useProcurement<Page<Choice>>(canReadWarehouses ? '/projects/' + project.id + '/warehouses' : null);
  const info = useProcurement<Record<string, number>>(dependencies ? '/projects/' + project.id + '/archive-dependencies' : null);
  const facts: [string, string | null | undefined][] = [
    ['Tên dự án', value?.name ?? project.name],
    ['Mã dự án', project.code],
    ['Công ty', project.company],
    ['Đơn vị kinh doanh', project.businessUnitId ? project.unit : 'Cấp công ty'],
    ['Loại dự án', projectTypes.find(type => type.id === savedType)?.name ?? savedType],
  ];
  if (value) {
    facts.push(['Tên viết tắt', value.shortName], ['Mã số thuế', value.taxCode], ['Địa chỉ dự án', value.address]);
    facts.push(['Áp định mức', value.hasNorm == null ? 'Chưa cấu hình' : value.hasNorm ? 'Có' : 'Không']);
    if (canReadContract || project.createdByMe)
      facts.push(['Hợp đồng sau VAT', canReadContract ? money(value.contractAfterVat) : 'Cần quyền xem giá trị hợp đồng']);
  }
  return <Stack gap={2}>
    <Section title="Thông tin dự án">
      <RecordFacts fields={facts}/>
      {canOpenNorms(project) && <Button component={RouterLink} to={projectPage(project, 'norm')} sx={{ alignSelf: 'flex-start' }}>Xem định mức dự án</Button>}
      {canConfigure && value && !editing && <Button sx={{ alignSelf: 'flex-start' }} variant="outlined" onClick={() => edit(true)}>Chỉnh sửa thông tin dự án</Button>}
      {canConfigure && value && editing && <CommandForm label="Lưu cấu hình" onDone={() => edit(false)} disabled={!name.trim() || invalidTax || (!!contract && (!Number.isFinite(Number(contract)) || Number(contract) < 0))} request={() => ({
        path: '/projects/' + project.id + '/configuration', method: 'PUT', body: { expectedVersion: value.version, name, hasNorm, projectType,
          taxCode: taxCode.trim(), address: address.trim(), shortName: shortName.trim(),
          ...(canReadContract && contract !== (value.contractAfterVat?.toString() ?? '') ? { contractAfterVat: contract ? Number(contract) : null, clearContract: contract === '' } : {}) },
      })}><TextField label="Tên dự án" size="small" value={name} onChange={e => setName(e.target.value)} required/>
        <TextField label="Tên viết tắt dự án" size="small" value={shortName} onChange={event => setShortName(event.target.value)}
          helperText={shortNameHelp} slotProps={{ htmlInput: { maxLength: 40 } }}/>
        <FormGrid>
          <Pick label="Loại dự án" value={projectType} set={setType} choices={projectTypes} all="Chưa chọn"/>
          {canReadContract && <DecimalField label="Hợp đồng sau VAT (VND)" size="small" value={contract} change={setContract}/>}
        </FormGrid>
        <FormGrid>
          <TextField label="Mã số thuế" size="small" value={taxCode} onChange={event => setTaxCode(event.target.value)}
            error={invalidTax} helperText={taxCodeHelp} slotProps={{ htmlInput: { maxLength: 14 } }}/>
          <TextField label="Địa chỉ dự án" size="small" value={address} onChange={event => setAddress(event.target.value)}
            slotProps={{ htmlInput: { maxLength: 400 } }}/>
        </FormGrid>
        <NormSwitch value={hasNorm} change={norm}/>
        <Button sx={{ alignSelf: 'flex-start' }} onClick={() => {
          setName(value.name); setShortName(value.shortName ?? ''); norm(value.hasNorm === true); setType(value.projectType ?? ''); setContract(value.contractAfterVat?.toString() ?? '');
          setTaxCode(value.taxCode ?? ''); setAddress(value.address ?? ''); edit(false);
        }}>Hủy chỉnh sửa</Button>
      </CommandForm>}
      {canConfigure && value && <Button sx={{ alignSelf: 'flex-start' }} aria-expanded={dependencies}
        onClick={() => show(!dependencies)}>Kiểm tra phụ thuộc dự án</Button>}
      {dependencies && <><Pending loading={info.isPending} error={info.error} retry={() => void info.refetch()}/>
        {info.data && <ProjectDependencies project={project} counts={info.data}/>}
        {info.data && value && (Object.values(info.data).every(count => count === 0) ?
          <CommandForm label="Lưu trữ dự án" confirm="Dự án trống sẽ được đưa ra khỏi danh sách làm việc."
            request={() => ({path: '/projects/' + project.id + '/archive', method: 'PUT', body: { expectedVersion: value.version, confirm: true }})}/> :
          <Typography variant="body2" color="text.secondary">Dự án còn hồ sơ hoặc cấu hình cần bảo toàn.</Typography>)}
      </>}
    </Section>
    {(canConfigure || canReadWarehouses) && <Section title="Kho công trình" anchor="project-warehouses">
      <Pending error={warehouses.error}/>
      {warehouses.data && <Register title="Kho công trình" rows={warehouses.data.items} rowKey={row => row.id} headings={['Mã kho', 'Tên kho']} render={row => [row.code, row.name]}/>}
      {canConfigure && <CommandForm label="Thêm kho" disabled={!code || !warehouse} inline
        request={() => ({ path: '/projects/' + project.id + '/warehouses', body: { code, name: warehouse } })}>
        <TextField label="Mã kho" size="small" value={code} onChange={e => setCode(e.target.value)} required/>
        <TextField label="Tên kho" size="small" value={warehouse} onChange={e => setWarehouse(e.target.value)} required/>
      </CommandForm>}
    </Section>}
  </Stack>;
}

function LegacyCatalog({ project }: { project?: Project }) {
  const [params] = useSearchParams();
  const [search, find] = useState(params.get('code') ?? '');
  const [offset, page] = useState(0);
  const catalog = useProcurement<Page<{ ordinal: number; code: string; name: string | null; unit: string | null }> &
    { allCodes: number }>('/legacy-material-catalog' + query({ projectId: project?.id, search, offset }));
  const { company, unit, projectType } = useProcurementContext();
  const [approvedOffset, approvedPage] = useState(0);
  const approved = useProcurement<Page<CodeRequest>>('/code-requests' + query({ id: project?.id, approved: true, search,
    companyId: company, unitId: unit, projectType, offset: approvedOffset }));
  return <Section title="Thư viện mã hạng mục">
    <TextField size="small" type="search" label="Tìm mã hoặc tên vật tư Legacy" value={search}
      slotProps={{ htmlInput: { maxLength: 200 } }} onChange={event => { find(event.target.value); page(0); approvedPage(0); }}/>
    <Pending loading={catalog.isPending || approved.isPending} error={catalog.error ?? approved.error} retry={() => void catalog.refetch()}/>
    {approved.data && approved.data.count > 0 && <>
      <Register title="Mã đã duyệt trên ERP" rows={approved.data.items}
        rowKey={row => row.id} headings={['Mã vật tư', 'Nội dung', 'ĐVT']} render={row => [row.proposedCode, row.description, row.unit]}/>
      <Pagination offset={approvedOffset} count={approved.data.count} change={approvedPage}/>
    </>}
    {catalog.data && <>
      <Typography variant="body2" color="text.secondary">{number(catalog.data.allCodes)} mã trong thư viện nguồn</Typography>
      <Register sticky title="Mã vật tư nguồn" rows={catalog.data.items} rowKey={row => row.ordinal.toString()}
        headings={['Mã vật tư', 'Nội dung', 'Đơn vị tính']}
        render={row => [row.code, row.name || 'Chưa có tên', row.unit || 'Chưa có đơn vị']}/>
      <Pagination count={catalog.data.count} offset={offset} change={page}/>
    </>}
  </Section>;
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
  return <Stack gap={2}>{permits(project, 'catalog.read', true) && <LegacyCatalog project={project}/>}
    <Section title="Thư viện mã hạng mục">
    {canRead && <><Stack direction={{ xs: 'column', md: 'row' }} gap={2} flexWrap="wrap">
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
  </Section></Stack>;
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
function CodeWorkspace() {
  const user = useSession().data?.user.id;
  const { project, projects, company, unit, projectType } = useProcurementContext();
  const scoped = project ? [project] : projects;
  const allowed = scoped.filter(row => permits(row, 'catalog.request', true));
  const readable = scoped.some(row => permits(row, 'catalog.read', true));
  const [offset, page] = useState(0);
  const requests = useProcurement<Page<CodeRequest>>(readable ? (project ? '/projects/' + project.id : '') + '/code-requests' +
    query({ offset, companyId: company, unitId: unit, projectType }) : null);
  const [signer, setSigner] = useState('');
  const [second, setSecond] = useState('');
  const people = useQueries({ queries: allowed.map(item => ({
    queryKey: ['procurement', user, 'catalog-participants', item.id],
    queryFn: ({ signal }: { signal: AbortSignal }) => readProcurement<{ id: string; displayName: string }[]>(
      '/projects/' + item.id + '/participants?kind=catalog', signal),
    retry: false,
  })) });
  const candidates = people.flatMap((result, index) => (result.data ?? []).map(person => ({ ...person, project: allowed[index] })));
  const first = candidates.filter(person => !signer || person.id === signer);
  const compatible = first.filter(person => !second || candidates.some(other => other.id === second && person.project.id === other.project.id));
  const anchor = compatible[0]?.project ?? allowed[0];
  const choices = (items: typeof candidates) => [...new Map(items.map(person => [person.id, choice(person.id, person.displayName)])).values()];
  return <Stack gap={2}>
    {anchor && <NewMaterialCode project={anchor} signer={signer} second={second}>
      <Pending loading={people.some(item => item.isPending)} error={people.find(item => item.error)?.error}/>
      <FormGrid>
        <Pick label="Người ký 1" value={signer} choices={choices(candidates)} set={value => { setSigner(value); setSecond(''); }}/>
        <Pick label="Người ký 2" value={second} all="Không bắt buộc" disabled={!signer} set={setSecond}
          choices={choices(candidates.filter(person => person.id !== signer && first.some(item => item.project.id === person.project.id)))}/>
      </FormGrid>
      {!project && signer && <Typography variant="body2" color="text.secondary">Phạm vi ký duyệt · {anchor.name}</Typography>}
    </NewMaterialCode>}
    {readable && <Section title="Phiếu tạo mã mới" anchor="project-code-requests">
      <Pending loading={requests.isPending} error={requests.error}/>
      {requests.data && <>
        <Register title="Yêu cầu cấp mã" rows={requests.data.items} rowKey={row => row.id}
          headings={['Ngày', 'Mã đề nghị', 'Nội dung', 'ĐVT', 'Người lập', 'Người ký', 'Tình trạng']}
          render={row => [date(row.recordedAt), row.proposedCode, row.description, row.unit, row.requester,
            row.signers.map(step => step.name + (step.outcome === 'approved' ? ' ✓' : '')).join(' · '),
            row.roundId ? procLink('/procurement/approvals' + query({ round: row.roundId }), statusLabel(row.state), true) : <Status value={row.state}/>]}/>
        <Pagination offset={offset} count={requests.data.count} change={page}/>
      </>}
    </Section>}
  </Stack>;
}

function NewMaterialCode({ project, signer, second, children }: { project: Project; signer: string; second: string; children: ReactNode }) {
  const root = '/projects/' + project.id;
  const canRequest = permits(project, 'catalog.request', true);
  const [draft, setDraft] = useState({ category: '', type: '', specification: '', brand: '', origin: '', unit: '', name: '' });
  const [active, select] = useState(0);
  const [image, setImage] = useState('');
  const [busy, setBusy] = useState(false);
  useEffect(() => () => { if (image) URL.revokeObjectURL(image); }, [image]);
  const [pasted, paste] = useState('');
  const [batch, setBatch] = useState<typeof draft[]>([]);
  const form = batch[active] ?? draft;
  function setForm(value: typeof draft) {
    if (batch.length) setBatch(batch.map((row, index) => index === active ? value : row));
    else setDraft(value);
  }
  const [pasteError, setPasteError] = useState('');
  const rules = useProcurement<ConventionPolicy>(canRequest ? root + '/configuration/code-conventions' : null);
  const units = useProcurement<Choice[]>(canRequest ? root + '/material-units' : null);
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
  async function parseBatch() {
    const rows = pasted.split(/\r?\n/).filter(line => line.trim()).map(line => line.split('\t').map(value => value.trim()));
    if (!rows.length || rows.length > 50 || rows.some(row => row.length !== 1 && row.length !== 7)) {
      setPasteError('Nhập 1–50 dòng, mỗi dòng một tên vật tư hoặc đủ 7 cột.');
      return;
    }
    setPasteError('');
    select(0);
    if (rows.every(row => row.length === 7)) {
      setBatch(rows.map(([category, type, specification, brand, origin, unit, name]) => ({ category, type, specification, brand, origin, unit, name })));
      return;
    }
    setBusy(true);
    try {
      const suggestions = await previewCode<typeof draft[]>(root + '/code-requests/suggest', rows.map(row => row[0]), AbortSignal.timeout(20000));
      setBatch(suggestions.map((row, index) => {
        const [category, type, specification, brand, origin, unit, name] = rows[index];
        if (name !== undefined) return { category, type, specification, brand, origin, unit, name };
        const matched = units.data?.find(item => [item.code, item.name].some(value => value?.toLowerCase() === row.unit.toLowerCase()));
        return { ...row, unit: matched?.code ?? '', origin: settings?.origins.includes(row.origin) ? row.origin : '' };
      }));
    } catch {
      setPasteError('Không lấy được gợi ý. Kiểm tra độ dài mô tả và thử lại.');
    } finally {
      setBusy(false);
    }
  }
  async function readImage(file: File) {
    if (!file.type.startsWith('image/') || file.size > 10 * 1024 * 1024) {
      setPasteError('Chọn ảnh tối đa 10 MB.');
      return;
    }
    setImage(URL.createObjectURL(file));
    const Detector = (window as Window & { TextDetector?: new () => { detect: (bitmap: ImageBitmap) => Promise<{ rawValue: string }[]> } }).TextDetector;
    setPasteError('Đọc ảnh bên dưới và nhập mỗi tên vật tư trên một dòng.');
    if (!Detector) return;
    setBusy(true);
    try {
      const bitmap = await createImageBitmap(file);
      try {
        const detected = await new Detector().detect(bitmap);
        if (detected.length) {
          paste(detected.map(item => item.rawValue).join('\n'));
          setBatch([]);
          setPasteError('Kiểm tra nội dung nhận dạng trước khi tạo mã.');
        }
      } finally { bitmap.close(); }
    } catch {
      setPasteError('Không đọc được chữ tự động. Nhập nội dung theo ảnh bên dưới.');
    } finally { setBusy(false); }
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
        onDone={() => { setBatch([]); paste(''); setImage(''); setDraft({ category: '', type: '', specification: '', brand: '', origin: '', unit: '', name: '' }); }}>
          <Stack gap={1}>
            <TextField size="small" multiline minRows={2} maxRows={6} label="Mô tả vật tư · mỗi dòng một tên" value={pasted} disabled={busy}
              placeholder="Dán từ Excel, Word hoặc dán ảnh"
              onPaste={event => {
                const file = event.clipboardData.files[0];
                if (file) { event.preventDefault(); void readImage(file); }
              }}
              onChange={event => { paste(event.target.value); setBatch([]); setPasteError(''); }} slotProps={{ htmlInput: { maxLength: 40000 } }}/>
            <Stack direction="row" gap={1.5} flexWrap="wrap">
              <Button variant="outlined" type="button" disabled={busy || !pasted.trim()} onClick={() => void parseBatch()}>Gợi ý mã</Button>
              <Button component="label" disabled={busy}>Chọn ảnh<input hidden type="file" accept="image/*" onChange={event => {
                const file = event.target.files?.[0];
                if (file) void readImage(file);
                event.target.value = '';
              }}/></Button>
              <Button type="button" disabled={busy} onClick={() => { setBatch([]); paste(''); setImage(''); setPasteError(''); }}>Xóa dữ liệu đã dán</Button>
            </Stack>
            {image && <Box component="img" alt="Ảnh vật tư" src={image} sx={{ maxHeight: 300, maxWidth: '100%', objectFit: 'contain' }}/>}
            {batch.length > 1 && <Pick label="Dòng đang sửa" value={String(active)} set={value => select(Number(value))}
              choices={batch.map((row, index) => choice(String(index), (index + 1) + ' · ' + row.name))}/>}
            {pasteError && <Alert severity="warning">{pasteError}</Alert>}
          </Stack>
        {(!pasted.trim() || batch.length > 0) && <>
          <FormGrid>
            <Pick label="Hạng mục" value={form.category} set={category => setForm({ ...form, category, type: '' })}
              choices={choices(settings.pairs.map(row => row.category))}/>
            <Pick label="Loại vật tư" value={form.type} set={type => setForm({ ...form, type })}
              choices={choices(settings.pairs.filter(row => row.category === form.category).map(row => row.type))}/>
            <TextField label="Thông số" size="small" value={form.specification} onChange={event => setForm({ ...form, specification: event.target.value })}/>
            <Pick label="Hãng sản xuất" value={form.brand} set={brand => setForm({ ...form, brand })} choices={choices(settings.brands)} all="Không chọn hãng"/>
            <Pick label="Xuất xứ" value={form.origin} set={origin => setForm({ ...form, origin })} choices={choices(settings.origins)}/>
            <Pick label="Đơn vị tính" value={form.unit} set={unit => setForm({ ...form, unit })}
              choices={(units.data ?? []).flatMap(item => item.code ? [choice(item.code, item.name)] : [])}/>
          </FormGrid>
          <TextField label="Tên vật tư" size="small" sx={{ width: '100%', maxWidth: '48rem' }}
            value={form.name} onChange={event => setForm({ ...form, name: event.target.value })}/>
        </>}
        {ready && <Pending loading={preview.isFetching} error={preview.error}/>}
        {ready && candidates && <Register title="Mã dự kiến" rows={candidates.map((row, index) => ({ ...row, index }))} rowKey={row => String(row.index)}
          headings={['Mã dự kiến', 'Tên vật tư', 'ĐVT', 'Kiểm tra']}
          render={row => [row.code, lines[row.index].name, lines[row.index].unit, row.error === 'duplicate_material_structure' ? 'Trùng cấu trúc mã'
            : row.error ? 'Kiểm tra thành phần mã và đơn vị tính' : 'Hợp lệ']}/>}
        {similar.data && similar.data.items.length > 0 && <Register title="Mã cùng hạng mục và loại" rows={similar.data.items}
          rowKey={row => row.id} headings={['Mã cùng loại', 'Tên vật tư', 'ĐVT']} render={row => [row.code, row.name, row.unit]}/>}
        {children}
      </CommandForm>}
    </Section>}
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
    <Stack direction={{ xs: 'column', sm: 'row' }} gap={2} flexWrap="wrap">
      <TextField size="small" fullWidth label="Thêm lý do mới" value={newReason} onChange={event => setNewReason(event.target.value)}
        slotProps={{ htmlInput: { maxLength: 120 } }}/>
      <Button type="button" variant="outlined" disabled={!newReason.trim() || rows.length >= 100} onClick={() => {
        setRows(current => [...current, { id: nextId, value: newReason.trim(), loss: undefined }]); setNextId(nextId + 1); setNewReason('');
      }}>Thêm lý do</Button>
    </Stack>
  </CommandForm>;
}

function Convention({ project, shared = false }: { project: Project; shared?: boolean }) {
  const root = '/projects/' + project.id;
  const path = shared ? '/catalog/code-conventions' : root + '/configuration/code-conventions';
  const write = !shared && permits(project, 'business_config.write', true);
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
  const writable = write && Boolean(current.data?.revision) && ['catmap', 'brands', 'countries'].includes(tab) && !current.isPending;
  return <Section title="Thư viện quy ước đặt mã">
    <Alert severity="info" icon={false}>
      <Typography variant="subtitle2" fontWeight={750}>Cấu trúc mã vật tư</Typography>
      <Typography variant="body2">Hạng mục _ Loại _ Thông số _ Hãng _ Xuất xứ</Typography>
      <Typography variant="body2">Dùng dấu gạch ngang giữa các thông số. Viết 0,58 thành 0c58.</Typography>
    </Alert>
    {current.data?.revision === 0 && <Typography variant="body2">Quy ước chung từ thư viện mã Legacy.</Typography>}
    {write && !current.data?.revision && !current.isPending && <ConventionInitialize path={path}/>}
    <Tabs value={tab} onChange={(_, value: string) => { setTab(value); setSearch(''); page(0); }} variant="scrollable" scrollButtons="auto" aria-label="Thư viện quy ước">
      {definitions.map(([id, label]) => <Tab key={id} value={id} label={label + ' (' + rowsByTab[id].length + ')'}/>)}
    </Tabs>
    <Stack direction="row" gap={2} flexWrap="wrap">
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

function NormRegister() {
  const navigate = useNavigate();
  const { project, projects, availableProjects, recentProjects, chooseProject, company, unit, projectType } = useProcurementContext();
  const [params] = useSearchParams();
  const [search, setSearch] = useKept('norms.search', '');
  const [state, setState] = useKept('norms.state', '');
  const [offset, page] = useState(0);
  const [detail, select] = useState<NormRecord>();
  const [choosing, showProjects] = useState(false);
  const readable = (project ? [project] : projects).some(row => permits(row, 'norm.read', true));
  const register = useProcurement<Page<NormRecord> & { summary: { state: string; count: number }[] }>(readable
    ? '/norm-register' + query({ projectId: project?.id, companyId: company, unitId: unit, projectType, search, state, offset }) : null);
  const opened = detail && projects.find(row => row.id === detail.projectId);
  const link = (id: string, revision?: string) => {
    const next = new URLSearchParams(params);
    next.set('project', id);
    next.set('view', 'norm-request');
    next.set('edit', '1');
    if (revision) next.set('revision', revision);
    return '/procurement/projects?' + next;
  };
  const writers = availableProjects.filter(row => permits(row, 'norm.write', true));
  const pricers = (project ? [project] : projects).filter(row => permits(row, 'norm.price', true));
  const start = () => {
    if (project && permits(project, 'norm.write', true)) chooseProject(project.id, { view: 'norm-request', edit: '1' });
    else if (writers.length === 1) chooseProject(writers[0].id, { view: 'norm-request', edit: '1' });
    else showProjects(true);
  };
  const pricing = pricers.length === 1 ? <Button variant="outlined" onClick={() => navigate(link(pricers[0].id) + '&pricing=1')} sx={{ ml: { sm: 'auto' }, alignSelf: 'flex-start' }}>Áp giá định mức</Button>
    : pricers.length > 0 && <Box sx={{ ml: { sm: 'auto' }, width: { xs: '100%', sm: 300 }, '& > *': { width: '100%' } }}><Pick label="Mở trang áp giá của dự án" value="" set={id => { if (id) navigate(link(id) + '&pricing=1'); }}
      choices={pricers.map(row => choice(row.id, row.code + ' · ' + row.name))}/></Box>;
  return <Stack gap={2}><PageHeader title="Đề xuất định mức" actions={writers.length > 0 &&
    <Button variant="contained" onClick={start}>Lập đề xuất định mức</Button>}>{project?.name}</PageHeader>
    {choosing && <ProjectPickerDialog title="Chọn dự án lập đề xuất định mức" projects={writers} recent={recentProjects}
      close={() => showProjects(false)} choose={id => { showProjects(false); chooseProject(id, { view: 'norm-request', edit: '1' }); }}/>}
    <Section title="Sổ hồ sơ định mức">
    {!readable && pricing}
    {readable && <>
      <Stack direction={{ xs: 'column', sm: 'row' }} flexWrap="wrap" gap={2}>
        <TextField size="small" label="Tìm dự án hoặc số hồ sơ" value={search} onChange={event => { setSearch(event.target.value); page(0); }}/>
        <Pick label="Trạng thái hồ sơ" value={state} set={value => { setState(value); page(0); }}
          choices={(register.data?.summary ?? []).map(row => choice(row.state, statusLabel(row.state) + ' (' + row.count + ')'))} all="Tất cả"/>
        {pricing}
      </Stack>
      <Pending loading={register.isPending} error={register.error} retry={() => void register.refetch()}/>
      {register.data && <>
        <Register sticky title="Hồ sơ định mức" rows={register.data.items} rowKey={row => row.id}
          headings={['Hồ sơ', 'Dự án', 'Người lập', 'Ngày ghi', 'Số dòng', 'Tổng vật tư', 'Trạng thái', 'Hiệu lực']}
          render={row => [<DetailButton onClick={() => select(row)}>{row.sourceNumber ?? 'Phiên bản ' + row.revision}</DetailButton>,
            row.code + ' · ' + row.name, row.author, date(row.recordedAt), row.lines, money(row.amount), <Status value={row.state}/>,
            row.effective ? 'Đang áp dụng' : '—']}/>
        <Pagination offset={offset} count={register.data.count} change={page}/>
      </>}
    </>}
    <DetailDrawer workspace open={Boolean(opened)} title={detail?.sourceNumber ?? 'Định mức phiên bản ' + (detail?.revision ?? '')} subtitle={detail && detail.code + ' · ' + detail.name} close={() => select(undefined)}
      footer={detail && normPageLink(detail.projectId, detail.id)}>
      {opened && detail && <NormDetail key={detail.id} project={opened} revision={detail.id}/>}
    </DetailDrawer>
  </Section></Stack>;
}

function Norms({ project, view }: { project: Project; view: 'norm' | 'norm-request' }) {
  const root = '/projects/' + project.id;
  const canWrite = permits(project, 'norm.write', true);
  const canRead = permits(project, 'norm.read', true);
  const canPrice = permits(project, 'norm.price', true);
  const [params] = useSearchParams();
  const [selected, select] = useState(params.get('revision') ?? '');
  const [tab, setTab] = useState(canPrice && (params.get('pricing') === '1' || !canWrite && (view === 'norm-request' || !canRead)) ? 'pricing'
    : canWrite && view === 'norm-request' || !canRead ? 'approval' : 'materials');
  const [mode, changeMode] = useState('new');
  const [opened, open] = useState('');
  const history = useNormHistory(canRead ? project.id : null);
  const versions = history.data?.items ?? [];
  const effective = versions.find(row => row.effective);
  const latest = versions[0];
  const revision = selected || effective?.id || latest?.id || '';
  const showing = tab === 'materials' && Boolean(revision);
  const detail = useProcurement<NormDetailData>(canRead && revision ? root + '/norms/' + revision : null);
  const usage = useProcurement<NormUsage>(canRead && showing ? root + '/norms/' + revision + '/usage' : null);
  const content = useMemo(() => detail.data && detailContent(detail.data), [detail.data]);
  const canSeePrice = permits(project, 'price.read', true);
  const head = detail.data?.revision;
  const viewRevision = (id: string) => { select(id); setTab('materials'); };
  const version = canRead && <>
      <Pending loading={history.isPending} error={history.error} retry={() => void history.refetch()}/>
      {history.data?.count === 0 && !revision ? <EmptyState title="Chưa có định mức cho dự án này."
        action={canWrite && <Button variant="contained" onClick={() => setTab('approval')}>Lập định mức</Button>}>Lập từng hạng mục hoặc nhập từ Excel, rồi trình duyệt để áp dụng.</EmptyState> : revision && <Stack direction="row" alignItems="center" flexWrap="wrap" gap={1.25}><Pick label="Phiên bản định mức" value={revision} set={select}
        choices={[...versions.map(row => choice(row.id, versionName(row) + (row.effective ? ' · đang áp dụng' : ''))),
          ...(versions.some(row => row.id === revision) ? [] : [choice(revision, 'Phiên bản đang xem')])]}/>
        {head && <>{head.effective ? <StatusIndicator tone="success">Đang áp dụng</StatusIndicator> : <Status value={head.state}/>}
          <Typography variant="body2" color="text.secondary">{[head.sourceNumber && 'Số hồ sơ ' + head.sourceNumber, head.author && 'Người lập ' + head.author].filter(Boolean).join(' · ')}</Typography></>}
        <Stack direction="row" gap={1} flexWrap="wrap" sx={{ ml: { md: 'auto' } }}>
          {canWrite && <Button variant="outlined" onClick={() => setTab('approval')}>Chỉnh sửa</Button>}
          <Button variant="outlined" onClick={() => open(revision)}>So sánh và lịch sử ký</Button>
          {permits(project, 'report.export', true) && <ExportButton path={root + '/norms/' + revision + '/workbook'} name={'Dinh muc ' + project.code + '.xlsx'}>Xuất Excel</ExportButton>}
        </Stack>
      </Stack>}
      {latest && effective && latest.id !== effective.id && <Alert severity="info" action={latest.id !== revision && <Button color="inherit" size="small" onClick={() => viewRevision(latest.id)}>Xem phiên bản {latest.revision}</Button>}>
        Phiên bản {latest.revision} {({ pending: 'đang chờ duyệt', pricing: 'đang chờ áp giá', rejected: 'đã được trả về', closed: 'đã thu hồi' } as Record<string, string>)[latest.state] ?? 'chưa được duyệt'}. Mua hàng vẫn tính theo phiên bản {effective.revision}.</Alert>}
      {detail.data?.revision.withdraw && <NormWithdraw project={project.id} detail={detail.data} done={() => setTab('approval')}/>}</>;
  const versionBar = <Stack component="section" aria-label="Phiên bản định mức đang xem" gap={1} sx={{ px: 1.25, py: 1.25, borderBottom: 1, borderColor: 'divider', flex: 'none' }}>{version}<Pending error={usage.error} retry={() => void usage.refetch()}/></Stack>;
  return <Stack gap={1.25}>
    <Stack direction="row" alignItems="center" flexWrap="wrap" columnGap={2} rowGap={1} sx={{ mt: -1 }}><Tabs value={tab} onChange={(_, value: string) => setTab(value)} aria-label="Nghiệp vụ định mức" variant="scrollable" sx={{ flex: '1 1 auto', minWidth: 0, minHeight: 38, '& .MuiTab-root': { minHeight: 38, py: .5 } }}>
      {canRead && <Tab label="Vật tư" value="materials"/>}{canWrite && <Tab label="Lập và trình duyệt" value="approval"/>}
      {canPrice && <Tab label="Áp giá" value="pricing"/>}
      {canRead && <Tab label="Lịch sử phiên bản" value="history"/>}
    </Tabs>
      {tab === 'approval' && canWrite && view === 'norm-request' && <Box sx={{ width: { xs: '100%', sm: 270 }, mt: .5, '& > *': { width: '100%' } }}>
        <Pick label="Nghiệp vụ định mức" value={mode} set={value => { if (value) changeMode(value); }} choices={[choice('new', 'Lập hoặc điều chỉnh định mức'),
          choice('supplements', 'Bổ sung nhanh định mức'), choice('pricing-first', 'Bổ sung áp giá trước')]}/>
      </Box>}</Stack>
    {canRead && (tab === 'pricing' || tab === 'materials' && !content) && <Section title="Phiên bản định mức đang xem" repeated={tab === 'materials'}>{version}
      {tab === 'materials' && revision && <Pending loading={detail.isPending} error={detail.error} retry={() => void detail.refetch()}/>}</Section>}
    {tab === 'materials' && canRead && content && <NormView key={revision} project={project.id} content={content} usage={usage.data} price={canSeePrice} head={versionBar}/>}
    {tab === 'history' && <Section title="Lịch sử định mức">
      <Pending loading={history.isPending} error={history.error} retry={() => void history.refetch()}/>
      {history.data && <Register sticky title="Lịch sử định mức" rows={versions} rowKey={row => row.id}
        headings={['Phiên bản', 'Số hồ sơ', 'Người lập', 'Thời gian lập', 'Số dòng', ...(canSeePrice ? ['Giá trị'] : []), 'Trạng thái', 'Hiệu lực']}
        render={row => [<DetailButton key="open" onClick={() => open(row.id)}>Phiên bản {row.revision}</DetailButton>, row.sourceNumber, row.author, dateTime(row.recordedAt), row.lines,
          ...(canSeePrice ? [money(row.amount)] : []), <Status key="state" value={row.state}/>, row.effective ? 'Đang áp dụng' : '—']}/>}
      {history.data && history.data.count > versions.length && <Typography variant="body2">Hiện {versions.length} phiên bản gần nhất. {procLink('/procurement/projects' + query({ project: project.id, view: 'norm-request' }), 'Mở sổ hồ sơ định mức')}</Typography>}
    </Section>}
    {tab === 'approval' && canWrite && <>
      {mode === 'new' ? <NormDraftEditor project={project} submitted={id => { select(''); if (canRead && id) open(id); }}/>
        : canRead && history.isPending ? <Pending loading/> : <NormSupplement key={mode} project={project} mode={mode} previous={latest?.id ?? null} done={id => select(id)}/>}
    </>}
    {tab === 'pricing' && canPrice && <NormPricing key={latest?.id} project={project} canRead={canRead} revision={selected || latest?.id || ''}/>}
    <DetailDrawer workspace open={Boolean(opened)} title={'Định mức ' + project.code} subtitle={project.name} close={() => open('')}
      footer={opened && tab !== 'materials' && <Button variant="outlined" onClick={() => { viewRevision(opened); open(''); }}>Xem trên trang</Button>}>
      {opened && <NormDetail key={opened} project={project} revision={opened}/>}
    </DetailDrawer>
  </Stack>;
}

/** Adds quantity through the three-step supplement approval, or asks for prices first. Both keep the revision in force unchanged until approval. */
function NormSupplement({ project, mode, previous, done }: { project: Project; mode: string; previous: string | null; done: (revision: string) => void }) {
  const [lines, setLines] = useState<EditLine[]>(() => [emptyLine()]);
  const [importOpen, setImportOpen] = useState(false);
  const [signer, setSigner] = useState('');
  const [second, setSecond] = useState('');
  const [third, setThird] = useState('');
  const [pricer, choosePricer] = useState('');
  const form = useId();
  const saving = useIsMutating({ mutationKey: ['procurement', 'command'] }) > 0;
  const supplement = mode === 'supplements';
  const signers = [signer, second, third].filter(Boolean);
  const errors = materialLineErrors(lines, {});
  const dirty = hasMaterialEdits(lines);
  const blocker = useBlocker(({ currentLocation, nextLocation }) => dirty && (
    currentLocation.pathname !== nextLocation.pathname || currentLocation.search !== nextLocation.search));
  useEffect(() => {
    if (!dirty) return;
    function warn(event: BeforeUnloadEvent) { event.preventDefault(); }
    window.addEventListener('beforeunload', warn);
    return () => window.removeEventListener('beforeunload', warn);
  }, [dirty]);
  const label = supplement ? 'Trình duyệt bổ sung' : 'Lưu định mức';
  const locked = !validMaterialLines(lines, errors, 500) || !pricer || supplement && (!previous || new Set(signers).size !== 3);
  return <>
    <CommandForm label={label} formId={form} disabled={locked}
      request={() => ({ path: '/projects/' + project.id + '/norms/' + mode, body: { previousRevisionId: previous,
        lines: lines.map(row => ({ materialId: row.materialId, quantity: Number(row.quantity) })), pricerId: pricer, ...(supplement ? { signers } : {}) } })}
      onDone={result => { done(supplement ? result.relatedId ?? result.id : result.id); setLines([emptyLine()]); }}>
      <Section title="Lập đề xuất định mức vật tư">
        {supplement && !previous && <Alert severity="info">Dự án chưa có định mức. Chọn Lập hoặc điều chỉnh định mức để lập bản đầu tiên.</Alert>}
        <Typography variant="body2" color="text.secondary">Vật tư bổ sung được ghi vào nhóm Chưa phân loại. Để ghi đúng hạng mục, dùng Lập hoặc điều chỉnh định mức.</Typography>
        <MaterialLines project={project.id} lines={lines} change={setLines} variant="norm" limit={500}
          errors={errors} disabled={saving} tools={<>
            <WorkbookTemplate project={project.id} kind="norm"/>
            <Button variant="outlined" onClick={() => setImportOpen(true)} disabled={saving}>Nhập Excel</Button>
          </>}/>
      </Section>
      <Section title="Luồng xử lý và phê duyệt">
        <Box sx={{ display: 'grid', gridTemplateColumns: { xs: 'minmax(0, 1fr)', sm: 'repeat(2, minmax(0, 1fr))', xl: 'repeat(4, minmax(0, 1fr))' },
          gap: 1.5, '& > *': { minWidth: 0 } }}>
          <Participant project={project.id} kind="pricer" label="Nhân sự áp giá" value={pricer} set={choosePricer}/>
          {supplement && <>
            <Participant project={project.id} kind="norm" label="Kiểm soát viên định mức" value={signer} set={setSigner}/>
            <Participant project={project.id} kind="norm" label="Trưởng phòng dự án" value={second} set={setSecond}/>
            <Participant project={project.id} kind="norm" label="Giám đốc định mức" value={third} set={setThird}/>
          </>}
        </Box>
      </Section>
    </CommandForm>
    <MaterialEntryFooter status={saving ? 'Đang xử lý…' : dirty ? 'Có thay đổi chưa lưu' : 'Nhập vật tư hoặc nạp danh sách từ Excel.'}>
      <Button variant="contained" type="submit" form={form} disabled={saving || locked}>{label}</Button>
    </MaterialEntryFooter>
    <DetailDrawer open={importOpen} close={() => setImportOpen(false)} title="Nhập định mức từ Excel" wide>
      {importOpen && <WorkbookForm id={project.id} kind="norm"
        stage={{ limit: 500, replaces: dirty, apply: rows => { setLines(rows); setImportOpen(false); } }}/>}
    </DetailDrawer>
    <Dialog open={blocker.state === 'blocked'} onClose={() => blocker.reset?.()} aria-labelledby="norm-unsaved-title">
      <DialogTitle id="norm-unsaved-title">Định mức chưa lưu</DialogTitle>
      <DialogContent>Rời màn hình sẽ bỏ các thay đổi chưa lưu trong bảng vật tư.</DialogContent>
      <DialogActions><Button onClick={() => blocker.reset?.()}>Tiếp tục nhập</Button>
        <Button color="error" onClick={() => blocker.proceed?.()}>Rời màn hình</Button></DialogActions>
    </Dialog>
  </>;
}

function NormPricing({ project, canRead, revision }: { project: Project; canRead: boolean; revision: string }) {
  const root = '/projects/' + project.id;
  const [signer, setSigner] = useState('');
  const [second, setSecond] = useState('');
  const [third, setThird] = useState('');
  const [prices, setPrices] = useState<Record<string, string>>({});
  const [chosen, setChosen] = useState('');
  const detail = useProcurement<NormDetailData>(canRead && revision ? root + '/norms/' + revision : null);
  const first = useProcurement<{ revisionId: string | null; lines: NormPricingLine[] }>(root + '/norms/pricing-first/lines');
  const flow = chosen || (first.data?.revisionId || !canRead ? 'first' : 'approved');
  const lines: NormPricingLine[] = flow === 'first' ? first.data?.lines ?? [] : detail.data?.lines ?? [];
  const target = flow === 'first' ? first.data?.revisionId : revision;
  const values = lines.flatMap(row => prices[row.id] ? [{ lineId: row.id, unitPrice: Number(prices[row.id]) }] : []);
  const signers = [signer, second, ...(flow === 'first' ? [] : [third])].filter(Boolean);
  return <Section title="Áp giá và trình ký">
    <Pick label="Luồng áp giá" value={flow} set={value => { setChosen(value); setPrices({}); }}
      choices={[...(canRead ? [choice('approved', 'Áp giá sau duyệt định mức')] : []), choice('first', 'Bổ sung áp giá trước')]}/>
    <Pending loading={flow === 'first' ? first.isPending : Boolean(revision) && detail.isPending}
      error={flow === 'first' ? first.error : detail.error}/>
    {!target && flow === 'first' && first.isSuccess && <Alert severity="info">Bạn chưa có dòng áp giá trước được giao.</Alert>}
    {target && <CommandForm label="Trình ký giá" disabled={!values.length || values.length > 500 || values.some(row => row.unitPrice <= 0)
      || new Set(signers).size !== signers.length
      || (flow === 'first' ? values.length !== lines.length || !signers.length : signers.length !== 3)}
      request={() => ({ path: root + (flow === 'first' ? '/norms/pricing-first/submit' : '/norms/pricing'),
        body: { previousRevisionId: target, signers, values } })} onDone={() => setPrices({})}>
      {flow === 'first' && <Typography variant="body2">Điền giá cho tất cả dòng được giao trước khi trình ký.</Typography>}
      <Register title="Áp giá theo dòng" sticky rows={lines} rowKey={row => row.id}
        headings={['Mã hàng', 'ĐVT', 'Khối lượng', 'Giá hiện có', 'Giá đề nghị']}
        render={row => [row.materialCode, row.unitSnapshot, row.quantity, money(row.referencePrice),
          <Box sx={{ '& label': { opacity: 0, pointerEvents: 'none' }, '& legend': { display: 'none' }, '& fieldset': { top: 0 } }}><DecimalField size="small" label={'Giá đề nghị · ' + row.materialCode + ' · dòng ' + (lines.indexOf(row) + 1)} value={prices[row.id] ?? ''}
            change={value => setPrices(current => ({ ...current, [row.id]: value }))} min={0}/></Box>]}/>
      <FormGrid>
        <Participant project={project.id} kind="norm-price" label="Người duyệt giá thứ nhất" value={signer} set={setSigner}/>
        <Participant project={project.id} kind="norm-price" label="Người duyệt giá thứ hai" value={second} set={setSecond}/>
        {flow !== 'first' && <Participant project={project.id} kind="norm-price" label="Người duyệt giá thứ ba" value={third} set={setThird}/>}
      </FormGrid>
    </CommandForm>}
  </Section>;
}

export default function Projects() {
  const { workspace, projects, project, recentProjects, chooseProject } = useProcurementContext();
  const location = useLocation();
  const [params, setParams] = useSearchParams();
  const screen = procurementPage(location.pathname, params);
  const mode = screen?.view ?? 'detail';
  const [selection, select] = useState<{ mode: string; id: string }>();
  const [creating, showCreate] = useState(false);
  const active = !project && selection?.mode === mode ? projects.find(row => row.id === selection.id) : undefined;
  const createdId = (location.state as { createdProjectId?: string } | null)?.createdProjectId;
  const createdProject = mode === 'detail' && !project ? projects.find(row => row.id === createdId && row.createdByMe) : undefined;
  function showCreated(outcome: Outcome, scope: Creation, projectType: string) {
    showCreate(false);
    const next = new URLSearchParams(params);
    if (next.has('company') && next.get('company') !== scope.companyId) next.delete('company');
    if (next.has('unit') && next.get('unit') !== scope.businessUnitId) next.delete('unit');
    if (next.has('projectType') && next.get('projectType') !== projectType) next.delete('projectType');
    setParams(next, { replace: true, state: { createdProjectId: outcome.id } });
  }
  if (mode === 'access' && !project) return <Stack gap={2}><PageHeader title="Phân quyền dự án"/><AccessMatrix/></Stack>;
  if (mode === 'norm-request' && (!project || params.get('edit') !== '1'))
    return <NormRegister/>;
  return <Stack gap={2}><PageHeader title={screen?.label ?? 'Dự án triển khai'}
    actions={!project && mode === 'detail' && workspace.creation.length > 0 &&
      <Button variant="contained" onClick={() => showCreate(true)}>Tạo dự án</Button>}>{mode.startsWith('norm') ? undefined : project?.name}</PageHeader>
    {createdProject && <Alert severity="success" role="status"
      action={<Button color="inherit" onClick={() => select({ mode, id: createdProject.id })}>Xem dự án</Button>}>
      Đã tạo dự án {createdProject.code}.
    </Alert>}
    {!project && mode === 'code-request' && <CodeWorkspace/>}
    {!project && mode === 'conventions' && projects.filter(row => permits(row, 'catalog.read', true) || permits(row, 'catalog.request', true))
      .slice(0, 1).map(row => <Convention key={row.id} project={row} shared/>)}
    {!project && !['detail', 'code-request', 'conventions'].includes(mode) && <RequiredProject projects={projects.filter(row => screen?.actions.some(action => permits(row, action)))}
      recent={recentProjects} choose={chooseProject} description={mode === 'catalog'
        ? 'Chọn dự án để mở danh mục đang sử dụng cho nghiệp vụ của dự án.'
        : 'Chọn dự án để tải dữ liệu và các thao tác phù hợp với quyền của bạn.'}/>}
    {!project && mode === 'catalog' && projects.some(row => permits(row, 'catalog.read', true)) && <LegacyCatalog/>}
    {!project && !['code-request', 'conventions'].includes(mode) && <><Section title={mode === 'detail' ? 'Danh sách dự án' : 'Dự án trong phạm vi'}>
      <Register sortable title="Dự án triển khai" headings={['Mã dự án', 'Tên dự án', 'Công ty', 'Đơn vị', ...(mode === 'detail' ? ['Định mức'] : [])]}
        rows={mode === 'detail' ? projects : projects.filter(row => screen?.actions.some(action => permits(row, action)))}
        rowKey={row => row.id} render={row => [row.code,
          ['norm', 'norm-request', 'access', 'import', 'conventions', 'reasons'].includes(mode)
            ? procLink('/procurement/projects?' + new URLSearchParams([...params, ['project', row.id]]), row.name, true)
            : <DetailButton key="project" onClick={() => select({ mode, id: row.id })}>{row.name}</DetailButton>, row.company, row.unit,
          ...(mode === 'detail' ? [canOpenNorms(row) ? procLink(projectPage(row, 'norm'), 'Xem định mức') : '—'] : [])]}/>
    </Section></>}
    {mode === 'detail' && creating && <ProjectCreate close={() => showCreate(false)} created={showCreated}/>}
    <DetailDrawer open={Boolean(active)} close={() => select(undefined)} title={active?.name ?? 'Chi tiết dự án'} subtitle={active?.code} wide>
      {active && <ProjectScreen key={active.id + ':' + mode} mode={mode} project={active}/>}
    </DetailDrawer>
    {project && <ProjectScreen key={project.id + ':' + mode} mode={mode} project={project}/>}
  </Stack>;
}

function ProjectScreen({ mode, project }: { mode: string; project: Project }) {
  const creatorView = mode === 'detail' && project.createdByMe;
  const config = mode === 'detail' && (creatorView || permits(project, 'project.read') || permits(project, 'project.configure', true));
  const detail = useProcurement<ProjectDetail>(config ? '/projects/' + project.id : null);
  const current = procurementScreens.find(item => item.to === '/procurement/projects' && item.view === (mode === 'detail' ? undefined : mode));
  if (current && !creatorView && !current.actions.some(action => permits(project, action)))
    return <Alert severity="info">Bạn chưa được cấp quyền ở dự án này.</Alert>;
  switch (mode) {
    case 'detail': return <><Pending loading={config && detail.isPending} error={detail.error}/><ProjectConfiguration key={detail.data?.version} project={project} value={detail.data}/></>;
    case 'catalog': return <Catalog project={project}/>;
    case 'code-request': return <CodeWorkspace/>;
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
  if (task === 'mau dinh muc') return 'norm';
  if (task === 'mau de xuat') return 'proposal';
  if (task === 'mau bang bao gia') return 'quote';
  if (task === 'mau thu vien ma') return 'catalog';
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
    const valid = sources.filter(file => /\.xlsx$/i.test(file.name) && file.size > 0 && file.size <= workbookSizeLimit);
    const newItems = valid.slice(0, 20 - files.length).map(file => ({ id: crypto.randomUUID(), file, kind: workbookKind(file.name) }));
    warn(valid.length !== sources.length ? 'Chỉ nhận tệp XLSX có nội dung và dung lượng tối đa 4 MB.' : newItems.length !== valid.length ? 'Hàng đợi chứa tối đa 20 tệp.' : '');
    setFiles(items => [...items, ...newItems]);
    if (newItems.length > 0) select(newItems[0].id);
  }
  const kind = selected && choices.find(row => row.id === selected.kind)?.id;
  return <Section title="Hàng đợi nhập Excel">
    <Stack direction="row" flexWrap="wrap" gap={1}>
      {choices.map(form => form.id !== 'quote' &&
        <WorkbookTemplate key={form.id} project={project.id} kind={form.id} label={'Tải mẫu ' + form.label.toLocaleLowerCase('vi')}/>)}
    </Stack>
    {choices.some(form => form.id === 'quote') && <Box component="details">
      <Typography component="summary" variant="body2" sx={{ cursor: 'pointer', color: 'primary.main' }}>Tải mẫu so sánh nhà cung cấp</Typography>
      <Stack gap={1} mt={1}><QueuedQuotation project={project.id}/></Stack>
    </Box>}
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
      render={row => [<Button data-record-detail size="small" aria-pressed={selection === row.id} onClick={() => select(row.id)}>{row.file.name}</Button>,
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

function QueuedQuotation({ project, file, done }: { project: string; file?: File; done?: () => void }) {
  const [search, setSearch] = useState('');
  const [selected, select] = useState('');
  const proposals = useProcurement<Page<Proposal>>('/proposals' + query({ projectId: project, view: 'quotes', search, limit: 25 }));
  const proposal = proposals.data?.items.find(row => row.id === selected);
  return <>
    <TextField size="small" label="Tìm số đề xuất đã duyệt" value={search} onChange={event => { setSearch(event.target.value); select(''); }}/>
    <Pending loading={proposals.isPending} error={proposals.error}/>
    <Pick label="Đề xuất cho bảng giá" value={selected} set={select}
      choices={(proposals.data?.items ?? []).map(row => choice(row.id, row.businessNumber ?? row.id))}/>
    {proposal && (file && done ? <QuotationWorkbook key={proposal.revisionId} source={file}
      path={'/proposals/' + proposal.id + '/revisions/' + proposal.revisionId + '/workbooks/quotation'} done={done}/>
      : <WorkbookTemplate kind="quotation" path={'/proposals/' + proposal.id + '/revisions/' + proposal.revisionId + '/workbooks/quotation'}/>)}
  </>;
}
