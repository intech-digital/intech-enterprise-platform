import { useEffect, useId, useRef, useState } from 'react';
import { Accordion, AccordionDetails, AccordionSummary, Alert, Box, Button, Checkbox, Chip, Dialog, DialogActions, DialogContent, DialogTitle, Divider, FormControlLabel, Link, Stack, Tab, Tabs, TextField, Typography } from '@mui/material';
import { useIsMutating } from '@tanstack/react-query';
import { useBlocker, useLocation, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { canCreateProposal, permits, query, useProcurement, type Choice, type Outcome, type Page, type Project } from './api';
import { charges, EvidenceField, hasMaterialEdits, materialLineErrors, MaterialEntryFooter, MaterialLines, Participant, useEvidence, useParticipants, validMaterialLines, WorkbookForm, WorkbookTemplate, emptyLine, type EditLine } from './forms';
import { CommandForm, DetailButton, DetailDrawer, ExportButton, FormGrid, PageHeader, Pagination, Pending, Pick, RecordFacts, Register, Section, Status, choice, date, number, procLink } from './shared';
import { useProcurementContext } from './Workspace';
import { isFromDashboard, ToolbarGroup, useKept } from '../ui';
import { ProjectPickerDialog } from './scope';
import { allocated, mergeTaken, NormLinePicker, type NormOptions } from './NormAllocation';
import { Quotations, Tracking } from './Fulfillment';
import { quotationWorkspace } from './quotationWorkspace';
import ProposalControl from './ProposalControl';
import { Documents, SignatureEvidence } from './Documents';
import { opensOrders } from './orderModel';
import { ProposalOrders } from './SupplierOrders';
import { stages, timelineStatuses, type TimelineItem } from './timelineLabels';

export interface Proposal { id: string; projectId: string; businessNumber: string | null; revisionId: string; revision: number; version: number; businessDate: string | null; revokedAt: string | null; legacyState: string | null;
  engineerName?: string | null; engineerPhone?: string | null; deliveryAddress?: string | null; requestedByName?: string | null }
export interface ProposalLine { id: string; materialId: string; code: string | null; description: string; requestedQuantity: number; unitSnapshot: string; normQuantity: number | null;
  priorQuantity: number | null; requiredOn: string | null; varianceReason: string | null; trackingVersion: number | null;
  requestedOn?: string | null; orderedOn: string | null; promisedOn: string | null; committedOn: string | null; deliveredOn: string | null; received: boolean; receivedQuantity?: number | null; cancelled: boolean;
  allocations?: { lineKey: string; quantity: number; number: string | null; groupNumber: string | null; groupName: string | null }[] | null;
  quoteStamped: boolean | null; invoiceReceived: boolean | null; handover: boolean | null }
export interface ProposalDetail {
  /** Line ids by what the checklists of the supplier orders say about them. */
  orderPapers?: { quotation: string[]; invoice: string[]; handover: string[]; others: string[]; ordered: string[];
    skipped: { quotation: string[]; invoice: string[]; delivery_note: string[] } } | null;
  revision: { id: string; projectId: string; businessNumber: string | null; orderNumber?: string | null; revision: number; version: number; businessDate: string | null; note: string | null; legacyState: string | null; urgent: boolean | null;
    engineerName: string | null; engineerPhone: string | null; deliveryAddress: string | null };
  lines: ProposalLine[]; state: string; requester?: string | null; buyers?: string[]; mayRevise?: boolean; mayAssign?: boolean;
  buyerAssignments?: Choice[]; mayEvaluate?: boolean; mayDraftEvaluation?: boolean; mayReadEvaluation?: boolean; mayReadPrice?: boolean;
  mayTrack?: boolean; mayDeliver?: boolean; mayHandover?: boolean; mayReceive?: boolean;
  mayUpdateDocuments?: boolean; mayReadDocuments?: boolean; mayLifecycle?: boolean; mayWithdraw?: boolean; businessDate?: string; hasNorm?: boolean;
  control?: { id: string; mayQuote: boolean; quoteBlock?: string | null; mayTrack: boolean; hasSelection: boolean; evaluationRevisionId: string | null;
    supplier: string | null; normPrice: number | null; unitPrice: number | null; quantity: number | null; remainingToApprove?: number | null;
    comparisons?: { id: string; revisionId: string; name: string | null; state: string; mayOpen: boolean }[] }[];
  rounds: { id: string; submittedAt: string; closedAt: string | null; version: number;
    steps: { position: number; roleSnapshot: string | null; outcome: string | null; reason: string | null; recordedAt: string | null }[] }[];
}

export function isValidPhone(value: string) {
  const trimmed = value.trim();
  if (!trimmed || trimmed.length > 40 || !/^\+?[0-9\s\-.()]+$/.test(trimmed)) return false;
  const digits = (trimmed.match(/[0-9]/g) ?? []).length;
  return digits >= 8 && digits <= 15;
}

export function ProposalContactFacts({ engineerName, engineerPhone, deliveryAddress, missingAlert }: {
  engineerName?: string | null; engineerPhone?: string | null; deliveryAddress?: string | null; missingAlert?: boolean;
}) {
  const complete = Boolean(engineerName?.trim() && engineerPhone?.trim() && deliveryAddress?.trim());
  const telHref = engineerPhone?.trim() ? 'tel:' + engineerPhone.replace(/[^+0-9]/g, '') : undefined;
  return <Stack gap={1}>
    {missingAlert && !complete && <Alert severity="warning">Đề xuất còn thiếu tên/SĐT kỹ sư hoặc địa chỉ giao hàng. Vui lòng bấm Sửa đề xuất để bổ sung đầy đủ trước khi trình ký.</Alert>}
    <RecordFacts fields={[
      ['Kỹ sư liên hệ', engineerName?.trim() || 'Chưa cập nhật'],
      ['Số ĐT kỹ sư', engineerPhone?.trim() && telHref
        ? <Link href={telHref} underline="hover">{engineerPhone.trim()}</Link> : 'Chưa cập nhật'],
      ['Địa chỉ giao hàng', deliveryAddress?.trim() || 'Chưa cập nhật'],
    ]}/>
  </Stack>;
}

export default function Proposals() {
  const [params] = useSearchParams();
  const { availableProjects } = useProcurementContext();
  const view = params.get('view') ?? (availableProjects.some(canCreateProposal) ? 'mine' : 'control');
  return <ProposalRegister key={view} view={view}/>;
}

interface StockDraft { projectId: string; material: Choice; quantity: number }
const worklistStates: Record<string, string> = {
  late: 'Trễ hạn giao', rejected: 'Bị trả lại, cần sửa', pending: 'Đang trình ký', risk: 'Nguy cơ chậm', active: 'Đang mua hoặc chờ phân công',
};

function ProposalRegister({ view }: { view: string }) {
  const { project, projects, availableProjects, recentProjects, chooseProject, company, unit, projectType } = useProcurementContext();
  const [params, setParams] = useSearchParams();
  const stock = (useLocation().state as { stock?: StockDraft } | null)?.stock;
  const initial = view === 'mine' && stock && project?.id === stock.projectId && permits(project, 'proposal.write', true) ? stock : undefined;
  const linked = isFromDashboard(params);
  const [offset, setOffset] = useState(0);
  const [search, setSearch] = useKept('proposals.search.' + view, '', linked ? '' : undefined);
  const [list, setList] = useKept('proposals.list.' + view, 'open', linked ? 'open' : undefined);
  const [mine, setMine] = useKept('proposals.mine.' + view, false, linked ? false : undefined);
  const [worklistState, setWorklistState] = useKept('proposals.state.' + view, '', linked ? params.get('state') ?? '' : undefined);
  const [open, setOpen] = useState('');
  const [projectPicker, showProjectPicker] = useState(false);
  const [selected, selectProposal] = useState<{ id: string; projectId: string; title: string; revision?: string }>();
  const [revoked, showRevoked] = useKept('proposals.revoked.' + view, false);
  const [importProject, setImportProject] = useState('');
  const [exportId, setExportId] = useState('');
  const title = view === 'quotes' ? 'So sánh nhà cung cấp' : view === 'control' ? 'Kiểm soát đề xuất MH'
    : view === 'project' ? 'Đề xuất của dự án' : 'Lập đề xuất';
  const canSeeActive = view === 'mine' && (project ? [project] : projects).some(item => permits(item, 'proposal.read'));
  const activeList = canSeeActive && list === 'open';
  const scope = { projectId: project?.id, companyId: company, unitId: unit, projectType };
  const filters = { ...scope, search, view: revoked ? 'revoked' : view === 'project' ? undefined : view };
  const register = useProcurement<Page<Proposal>>(activeList ? null : '/proposals' + query({ ...filters, offset }));
  const scopedProjects = project ? [project] : projects;
  const imports = scopedProjects.filter(item => permits(item, 'proposal.write', true));
  const target = imports.find(item => item.id === importProject) ?? (imports.length === 1 ? imports[0] : undefined);
  const exportable = register.data?.items.filter(row => permits(projects.find(item => item.id === row.projectId), 'report.export')) ?? [];
  const selectedId = exportable.find(row => row.id === exportId)?.id;
  const processing = useProcurement<Page<TimelineItem> & { worklistCounts: { state: string; count: number }[] }>(activeList ? '/proposals/worklist' + query({
    ...scope, state: worklistState, related: mine, offset, search,
  }) : null);
  const name = new Map(projects.map(item => [item.id, item.name]));
  const [stockDismissed, dismissStock] = useState(false);
  const canDraft = view === 'mine' && canCreateProposal(project);
  const draftProjects = availableProjects.filter(canCreateProposal);
  const canImport = view === 'mine' && permits(project, 'proposal.write', true);
  const draft = canDraft && (params.get('draft') === '1' || Boolean(initial && !stockDismissed));
  function showDraft(show: boolean) {
    const next = new URLSearchParams(params);
    if (show) next.set('draft', '1'); else next.delete('draft');
    if (!show) dismissStock(true);
    setParams(next, { replace: true });
  }
  function toDetail(result: Outcome) {
    if (!project) return;
    setOpen('');
    if (draft) showDraft(false);
    selectProposal({ id: result.id, projectId: project.id, title: 'Đề xuất mới', revision: result.relatedId ?? undefined });
  }
  function startDraft() {
    if (canDraft) showDraft(true);
    else if (draftProjects.length === 1) chooseProject(draftProjects[0].id, { draft: '1' });
    else showProjectPicker(true);
  }
  const picker = projectPicker && <ProjectPickerDialog title="Chọn dự án lập đề xuất" projects={draftProjects} selected={project?.id}
    recent={recentProjects} close={() => showProjectPicker(false)} choose={id => {
      showProjectPicker(false);
      if (id !== project?.id) chooseProject(id, { draft: '1' });
      else showDraft(true);
    }}/>;

  const tab = view === 'quotes' ? 'quote' : 'overview';
  const active = selected && projects.some(item => item.id === selected.projectId) && (!project || project.id === selected.projectId) ? selected : undefined;
  if (project && draft) return <Stack gap={2}>
    <PageHeader title="Lập đề xuất vật tư" actions={draftProjects.length > 1 &&
      <Button variant="outlined" onClick={() => showProjectPicker(true)}>Đổi dự án lập đề xuất</Button>}>{project.name}</PageHeader>
    <ProposalDraft key={project.id} project={project} stock={stockDismissed ? undefined : initial} done={toDetail} cancel={() => showDraft(false)}/>
    {picker}
  </Stack>;
  return <Stack gap={2}><PageHeader title={title} actions={view === 'mine' && draftProjects.length > 0 && <>
    <Button variant="contained" startIcon={<span aria-hidden="true">+</span>} onClick={startDraft}>Lập đề xuất</Button>
    {canImport && <Button variant="outlined" onClick={() => setOpen(open === 'xlsx' ? '' : 'xlsx')}>Nhập XLSX</Button>}
  </>}>{project?.name}</PageHeader>
    {picker}
    <DetailDrawer open={Boolean(project && open === 'xlsx' && canImport)} close={() => setOpen('')} wide title="Nhập lệnh đề xuất" subtitle={project?.name}>
      {project && open === 'xlsx' && canImport && <WorkbookForm key={project.id} id={project.id} kind="proposal" done={toDetail}/>}
    </DetailDrawer>
    <Section title={view === 'mine' ? 'Đề xuất vật tư' : title} repeated>
      {canSeeActive && <Tabs value={list} aria-label="Phạm vi đề xuất" variant="scrollable" onChange={(_, value: string) => { setList(value); setOffset(0); }}>
        <Tab value="open" label="Đang xử lý"/><Tab value="authored" label="Đề xuất tôi đã lập"/>
      </Tabs>}
      {view === 'control' && <Tabs value={revoked ? 'revoked' : 'control'} aria-label="Đề xuất mua hàng" onChange={(_, value: string) => {
        showRevoked(value === 'revoked'); setOffset(0);
      }}>
        <Tab value="control" label="Đề xuất đã duyệt"/>
        <Tab value="revoked" label="Lệnh đã thu hồi"/>
      </Tabs>}
      <Stack direction={{ xs: 'column', sm: 'row' }} gap={1.25} flexWrap="wrap" alignItems={{ sm: 'center' }}>
        <TextField size="small" type="search" sx={{ minWidth: { sm: activeList ? 340 : 220 } }} label={activeList ? 'Tìm số đề xuất, người đề xuất hoặc người mua' : 'Tìm theo số đề xuất'}
          slotProps={{ htmlInput: { maxLength: 120 } }} value={search} onChange={e => { setSearch(e.target.value); setOffset(0); }}/>
        {activeList && <FormControlLabel label="Chỉ liên quan đến tôi"
          control={<Checkbox checked={mine} onChange={e => { setMine(e.target.checked); setOffset(0); }}/>}/>}
        {view === 'control' && scopedProjects.some(item => permits(item, 'proposal.write', true) || permits(item, 'report.export')) && <ToolbarGroup label="Excel">
          {!revoked && imports.length > 0 && <>
            {imports.length > 1 && <Pick label="Dự án nhập Excel" choices={imports.map(item => choice(item.id, item.name))}
              value={target?.id ?? ''} set={setImportProject}/>}
            <WorkbookTemplate project={target?.id ?? imports[0].id} kind="proposal" label="Tải file mẫu"/>
            <Button variant="outlined" disabled={!target} onClick={() => setOpen('control-xlsx')}>Nhập Excel</Button>
          </>}
          {scopedProjects.some(item => permits(item, 'report.export')) && <>
            <Pick label="Phạm vi xuất" value={selectedId ?? ''} set={setExportId} all="Theo bộ lọc"
              choices={exportable.map(row => choice(row.id, (row.businessNumber ?? '—') + ' · ' + name.get(row.projectId)))}/>
            <ExportButton path={'/proposals' + query({ ...filters, export: true, selectedId })} name="Kiem soat de xuat.xlsx"
              disabled={!register.data?.count}>Xuất Excel</ExportButton>
          </>}
        </ToolbarGroup>}
      </Stack>
      {target && open === 'control-xlsx' && <DetailDrawer open wide title="Nhập Excel · Tạo đề xuất nháp" subtitle={target.name} close={() => setOpen('')}>
        <Alert severity="info">Nhập mã vật tư, ĐVT, số lượng và ngày cần. Kiểm tra từng dòng trước khi tạo bản nháp mới.</Alert>
        <WorkbookForm control key={target.id} id={target.id} kind="proposal" done={result => {
          setOpen('');
          selectProposal({ id: result.id, projectId: target.id, title: 'Đề xuất mới', revision: result.relatedId ?? undefined });
        }}/>
      </DetailDrawer>}
      {activeList && <>
        <Pending loading={processing.isPending} error={processing.error} retry={() => void processing.refetch()}/>
        {processing.data && <>
          <Stack direction="row" gap={1} flexWrap="wrap"><Chip label={`Tất cả · ${processing.data.worklistCounts.reduce((sum, row) => sum + row.count, 0)}`}
            color={worklistState === '' ? 'primary' : 'default'} onClick={() => { setWorklistState(''); setOffset(0); }}/>
            {processing.data.worklistCounts.map(row => <Chip key={row.state} label={`${worklistStates[row.state] ?? row.state} · ${row.count}`}
              color={worklistState === row.state ? 'primary' : 'default'} onClick={() => { setWorklistState(row.state); setOffset(0); }}/>)}</Stack>
          <Register sticky title="Đề xuất đang xử lý" rows={processing.data.items} rowKey={row => row.id}
          headings={['Đề xuất', 'Dự án', 'Người lập', 'Kỹ sư / SĐT', 'Địa chỉ giao hàng', 'Mua hàng', 'Ngày đề xuất', 'Trạng thái', 'Công đoạn', 'Tiến độ', 'Đã giao / số dòng', 'Ngày cần gần nhất']}
          render={row => {
            const [label, color] = timelineStatuses[row.status];
            return [<DetailButton key="proposal" onClick={() => selectProposal({
              id: row.id, projectId: row.projectId, title: row.number ?? 'Đề xuất vật tư', revision: row.revisionId,
            })}><Box component="span" sx={{ whiteSpace: 'nowrap' }}>{row.number ?? 'Đề xuất vật tư'}</Box></DetailButton>,
            [row.projectCode, row.projectName].filter(Boolean).join(' · '), row.author,
            [row.engineerName, row.engineerPhone].filter(Boolean).join(' · ') || '—',
            row.deliveryAddress || '—',
            row.buyers?.join(', ') || '—', date(row.businessDate),
            <Status value={row.workflow}/>, stages[row.stage],
            <Stack key="state" gap={.5}><Chip label={label} size="small" color={color} variant="outlined"/>
              {Boolean(row.overdueCount) && <Typography variant="caption" color="error.main">{row.overdueCount} dòng quá hạn</Typography>}</Stack>,
            `${number(row.deliveredCount)} / ${number(row.lineCount)}`, date(row.neededOn)];
          }}/>
          <Pagination count={processing.data.count} offset={offset} change={setOffset}/></>}
      </>}
      {!activeList && <Pending loading={register.isPending} error={register.error} retry={() => void register.refetch()}/>}
      {!activeList && register.data && <><Register sticky title="Sổ đề xuất" rows={register.data.items}
        headings={['Số đề xuất', 'Dự án', 'Người đề xuất', 'Kỹ sư / SĐT', 'Địa chỉ giao hàng', 'Ngày', 'Phiên bản', 'Trạng thái lịch sử']}
        rowKey={row => row.id} render={row => [view === 'control' || view === 'quotes'
          ? procLink('/procurement/proposals/' + row.id + query({ project: row.projectId, view, tab }), row.businessNumber ?? 'Đề xuất nháp', true)
          : <DetailButton key="proposal" onClick={() => selectProposal({
          id: row.id, projectId: row.projectId, title: row.businessNumber ?? 'Đề xuất nháp',
        })}>{row.businessNumber ?? 'Đề xuất nháp'}</DetailButton>,
          name.get(row.projectId), row.requestedByName,
          [row.engineerName, row.engineerPhone].filter(Boolean).join(' · ') || '—',
          row.deliveryAddress || '—',
          date(row.businessDate), row.revision, row.revokedAt || row.legacyState ? <Status key="state" value={row.revokedAt ? 'revoked' : row.legacyState!}/> : '']}/>
        <Pagination count={register.data.count} offset={offset} change={setOffset}/></>}
    </Section>
    <DetailDrawer open={Boolean(active)} close={() => selectProposal(undefined)} wide printable title={active?.title ?? 'Chi tiết đề xuất'}
      subtitle={active && name.get(active.projectId)}>
      {active && <ProposalDetailView key={active.id} id={active.id} initialTab={tab} initialRevision={active.revision} drawer/>}
    </DetailDrawer>
  </Stack>;
}

function ProposalDraft({ project, proposal, existing, stock, done, cancel }: {
  project: Project; proposal?: string; existing?: ProposalDetail; stock?: StockDraft;
  done: (result: Outcome) => void; cancel: () => void;
}) {
  const formId = useId();
  const discardTitle = useId();
  const saving = useIsMutating({ mutationKey: ['procurement', 'command'] }) > 0;
  const allowExit = useRef(false);
  const [askDiscard, setAskDiscard] = useState(false);
  const [importOpen, setImportOpen] = useState(false);
  const reasons = useProcurement<string[]>(permits(project, 'proposal.write', true) ? '/projects/' + project.id + '/proposal-reasons' : null);
  const [choosing, showNorm] = useState(false);
  const norm = useProcurement<NormOptions>('/projects/' + project.id + '/norm-lines');
  const [lines, setLines] = useState<EditLine[]>(() => existing?.lines.length
    ? existing.lines.map(row => ({ ...emptyLine(), materialId: row.materialId ?? '', quantity: String(row.requestedQuantity),
      requiredOn: row.requiredOn ?? '', varianceReason: row.varianceReason ?? '',
      allocations: (row.allocations ?? []).map(item => ({ lineKey: item.lineKey, quantity: String(item.quantity) })),
      material: row.materialId ? { id: row.materialId, code: row.code ?? undefined, name: row.description, unit: row.unitSnapshot } : undefined }))
    : [stock ? { ...emptyLine(), materialId: stock.material.id, material: stock.material, quantity: String(stock.quantity) } : emptyLine()]);
  const [businessDate, setDate] = useState(existing?.revision.businessDate ?? '');
  const [orderNumber, setOrderNumber] = useState(existing?.revision.orderNumber ?? '');
  const [engineerName, setEngineerName] = useState(existing?.revision.engineerName ?? '');
  const [engineerPhone, setEngineerPhone] = useState(existing?.revision.engineerPhone ?? '');
  const [deliveryAddress, setDeliveryAddress] = useState(existing?.revision.deliveryAddress ?? project.address ?? '');
  const [note, setNote] = useState(existing?.revision.note ?? '');
  const [urgent, setUrgent] = useState(existing?.revision.urgent === true);
  const phoneInvalid = Boolean(engineerPhone.trim()) && !isValidPhone(engineerPhone);
  const contactValid = Boolean(engineerName.trim() && engineerName.trim().length <= 160 && isValidPhone(engineerPhone)
    && deliveryAddress.trim() && deliveryAddress.trim().length <= 400);
  const lineErrors = materialLineErrors(lines, { allowRepeated: true, norm: norm.data });
  const valid = contactValid && note.length <= 1200 && validMaterialLines(lines, lineErrors, 500);
  const draft = { businessDate: businessDate || null, note, urgent, orderNumber: orderNumber.trim(),
    engineerName: engineerName.trim(), engineerPhone: engineerPhone.trim(), deliveryAddress: deliveryAddress.trim(),
    lines: lines.map(row => ({
      materialId: row.materialId, quantity: Number(row.quantity), requiredOn: row.requiredOn || null, varianceReason: row.varianceReason || null,
      ...(row.allocations.length > 0 && { allocations: row.allocations.map(item => ({ lineKey: item.lineKey, quantity: Number(item.quantity) })) }),
    })) };
  const snapshot = JSON.stringify([businessDate, orderNumber, note, urgent, engineerName, engineerPhone, deliveryAddress,
    lines.map(row => [row.materialId, row.quantity, row.requiredOn, row.varianceReason, row.allocations])]);
  const [initialDraft] = useState(snapshot);
  const dirty = Boolean(stock) || snapshot !== initialDraft;
  const blocker = useBlocker(({ currentLocation, nextLocation }) => !allowExit.current && dirty && (
    currentLocation.pathname !== nextLocation.pathname || currentLocation.search !== nextLocation.search));
  useEffect(() => {
    if (!dirty) return;
    function warn(event: BeforeUnloadEvent) {
      if (!allowExit.current) event.preventDefault();
    }
    window.addEventListener('beforeunload', warn);
    return () => window.removeEventListener('beforeunload', warn);
  }, [dirty]);

  function close() {
    if (dirty) { setAskDiscard(true); return; }
    cancel();
  }
  function keepEditing() {
    setAskDiscard(false);
    blocker.reset?.();
  }
  function discard() {
    allowExit.current = true;
    if (blocker.state === 'blocked') blocker.proceed();
    else cancel();
  }
  function request() {
    return existing && proposal ? { path: '/proposals/' + proposal + '/draft', method: 'PUT' as const,
      body: { revisionId: existing.revision.id, expectedVersion: existing.revision.version, draft } }
      : { path: '/projects/' + project.id + '/proposals', body: draft };
  }
  const label = existing ? 'Lưu phiên bản nháp' : 'Lưu đề xuất nháp';
  return <>
    <CommandForm formId={formId} label={label} request={request} disabled={!valid} onDone={result => { allowExit.current = true; done(result); }}>
      <Section title="Thông tin đề xuất">
        <Box sx={{ display: 'grid', gap: 1.5, alignItems: 'start', gridTemplateColumns: {
          xs: 'minmax(0, 1fr)', sm: 'repeat(2, minmax(0, 1fr))', xl: 'repeat(4, minmax(0, 1fr))',
        }, '& > *': { minWidth: 0 } }}>
          <TextField label="Ngày đề xuất" type="date" value={businessDate} onChange={e => setDate(e.target.value)} disabled={saving}/>
          <TextField label="Số lệnh" value={orderNumber} onChange={e => setOrderNumber(e.target.value)} disabled={saving}
            helperText="Không bắt buộc. Mua hàng có thể bổ sung sau." slotProps={{ htmlInput: { maxLength: 40 } }}/>
          <FormControlLabel label="Đề xuất gấp" sx={{ m: 0, minHeight: 40 }}
            control={<Checkbox checked={urgent} disabled={saving} onChange={e => setUrgent(e.target.checked)}/>}/>
          <TextField label="Tên kỹ sư" required value={engineerName} onChange={e => setEngineerName(e.target.value)} disabled={saving}
            slotProps={{ htmlInput: { maxLength: 160 } }}/>
          <TextField label="Số ĐT kỹ sư" required type="tel" value={engineerPhone} onChange={e => setEngineerPhone(e.target.value)}
            disabled={saving} error={phoneInvalid} slotProps={{ htmlInput: { maxLength: 40 } }}
            helperText={phoneInvalid ? 'Nhập số điện thoại hợp lệ (8–15 chữ số).' : undefined}/>
          <TextField label="Địa chỉ giao hàng" required multiline minRows={2} value={deliveryAddress} onChange={e => setDeliveryAddress(e.target.value)}
            disabled={saving} sx={{ gridColumn: { xl: 'span 2' } }} slotProps={{ htmlInput: { maxLength: 400 } }}/>
          <TextField label="Ghi chú đề xuất" multiline minRows={2} value={note} onChange={e => setNote(e.target.value)}
            disabled={saving} sx={{ gridColumn: { xl: 'span 2' } }} slotProps={{ htmlInput: { maxLength: 1200 } }}/>
        </Box>
      </Section>
      <Section title="Danh sách vật tư">
        <Pending error={reasons.error} retry={() => void reasons.refetch()}/>
        <MaterialLines project={project.id} lines={lines} change={setLines} variant="proposal" reasons={reasons.data}
          limit={500} disabled={saving} errors={lineErrors} norm={norm.data} tools={<>
            {norm.data?.revisionId && <Button variant="outlined" onClick={() => showNorm(true)} disabled={saving}>Thêm từ định mức</Button>}
            {permits(project, 'proposal.write', true) && <>
              <WorkbookTemplate project={project.id} kind="proposal"/>
              <Button variant="outlined" onClick={() => setImportOpen(true)} disabled={saving}>Nhập Excel</Button>
            </>}
          </>}/>
        <Pending error={norm.error} retry={() => void norm.refetch()}/>
        <Typography variant="body2" color="text.secondary">
          Với dự án có định mức, ERP kiểm tra số lượng khi trình ký. Hãy ghi lý do nếu đề xuất vật tư ngoài hoặc vượt định mức.
        </Typography>
      </Section>
    </CommandForm>
    <MaterialEntryFooter status={saving ? 'Đang lưu…' : !contactValid ? 'Điền tên kỹ sư, số điện thoại hợp lệ và địa chỉ giao hàng để lưu.'
      : !valid ? 'Kiểm tra vật tư và số lượng trước khi lưu.' : dirty ? 'Có thay đổi chưa lưu' : 'Thông tin đề xuất đã đầy đủ.'}>
      <Button type="button" onClick={close} disabled={saving}>{existing ? 'Hủy' : 'Quay lại danh sách'}</Button>
      <Button variant="contained" type="submit" form={formId} disabled={!valid || saving}>{label}</Button>
    </MaterialEntryFooter>
    <DetailDrawer open={importOpen} close={() => setImportOpen(false)} title="Nhập danh sách vật tư từ Excel" wide>
      {importOpen && <WorkbookForm id={project.id} kind="proposal" stage={{ limit: 500, replaces: hasMaterialEdits(lines),
        apply: rows => { setLines(rows); setImportOpen(false); } }}/>}
    </DetailDrawer>
    {choosing && norm.data && <NormLinePicker options={norm.data.items} others={charges(lines)} close={() => showNorm(false)} apply={(rows, merge) => {
      const added = mergeTaken(rows, merge).map(group => {
        const { option } = group[0];
        const allocations = group.map(row => ({ lineKey: row.option.key, quantity: row.quantity }));
        return { ...emptyLine(), materialId: option.materialId, allocations, quantity: String(allocated(allocations)),
          material: { id: option.materialId, code: option.code, name: option.name ?? option.code, unit: option.unit ?? undefined } };
      });
      setLines(current => [...current.filter(row => row.materialId || row.quantity), ...added]);
      showNorm(false);
    }}/>}
    <Dialog open={askDiscard || blocker.state === 'blocked'} onClose={keepEditing} aria-labelledby={discardTitle}>
      <DialogTitle id={discardTitle}>Đề xuất chưa lưu</DialogTitle>
      <DialogContent>Rời màn hình sẽ bỏ các thay đổi chưa lưu.</DialogContent>
      <DialogActions><Button onClick={keepEditing}>Tiếp tục nhập</Button><Button color="error" onClick={discard}>Rời màn hình</Button></DialogActions>
    </Dialog>
  </>;
}

function ProposalActions({ id, project, data, done }: { id: string; project: Project; data: ProposalDetail; done: (result: Outcome) => void }) {
  const [controller, setController] = useState('');
  const [lead, setLead] = useState('');
  const [director, setDirector] = useState('');
  const [signature, setSignature] = useState('');
  const [buyer, setBuyer] = useState('');
  const [buyers, setBuyers] = useState(data.buyerAssignments?.map(row => row.id) ?? []);
  const [over, setOver] = useState(false);
  const [reason, setReason] = useState('');
  const [showEdit, edit] = useState(false);
  const [action, setAction] = useState('revoke');
  const writable = data.mayRevise === true;
  const lifecycle = data.mayLifecycle === true;
  const canDraft = writable && ['draft', 'rejected', 'closed'].includes(data.state);
  const controllers = useParticipants(project.id, 'controller', id, canDraft);
  const leads = useParticipants(project.id, 'site-lead', id, canDraft);
  const directors = useParticipants(project.id, 'director', id, canDraft);
  const signatures = useEvidence(project.id, 'signature', canDraft);
  const canSubmit = signatures.data?.some(asset => asset.id === signature)
    && controllers.data?.some(person => person.id === controller) && leads.data?.some(person => person.id === lead)
    && directors.data?.some(person => person.id === director) && new Set([controller, lead, director]).size === 3;
  const emptySignerHint = 'Chưa có người duyệt khác đủ quyền trong dự án.';
  const withdrawal = data.mayWithdraw ? data.rounds.find(round => !round.closedAt) : undefined;
  const refs = { revisionId: data.revision.id, expectedVersion: data.revision.version };
  if (!canDraft && !lifecycle && !data.mayAssign && !withdrawal) return null;
  return <Section title="Xử lý đề xuất">
    {canDraft && <>
      <Button sx={{ alignSelf: 'flex-start' }} onClick={() => edit(true)}>Sửa đề xuất</Button>
      <DetailDrawer open={showEdit} close={() => edit(false)} title="Sửa đề xuất" subtitle={data.revision.businessNumber ?? project.name} wide>
        {showEdit && <ProposalDraft project={project} proposal={id} existing={data} cancel={() => edit(false)} done={outcome => { edit(false); done(outcome); }}/>}
      </DetailDrawer>
      <CommandForm label="Trình ký đề xuất" disabled={!canSubmit || !data.lines.length
          || !data.revision.engineerName?.trim() || !isValidPhone(data.revision.engineerPhone ?? '') || !data.revision.deliveryAddress?.trim()}
          request={() => ({ path: '/proposals/' + id + '/submit', body: { ...refs, signers: [controller, lead, director], signatureId: signature, confirmOverNorm: over } })}
          onDone={done}>
          <FormGrid>
            <Participant project={project.id} kind="controller" proposalId={id} label="Kiểm soát viên" value={controller} set={setController}
              exclude={[lead, director]} emptyHint={emptySignerHint}/>
            <Participant project={project.id} kind="site-lead" proposalId={id} label="Chỉ huy trưởng" value={lead} set={setLead}
              exclude={[controller, director]} emptyHint={emptySignerHint}/>
            <Participant project={project.id} kind="director" proposalId={id} label="Giám đốc" value={director} set={setDirector}
              exclude={[controller, lead]} emptyHint={emptySignerHint}/>
          </FormGrid>
          <EvidenceField project={project.id} kind="signature" label="Chữ ký người trình" value={signature} set={setSignature}/>
          <FormControlLabel control={<Checkbox checked={over} onChange={e => setOver(e.target.checked)}/>} label="Xác nhận có dòng vượt định mức"/>
      </CommandForm>
    </>}
    {withdrawal && <CommandForm label="Thu hồi lượt trình ký" disabled={!reason.trim()} inline
      request={() => ({ path: '/proposals/' + id + '/withdraw', body: {
        ...refs, roundId: withdrawal.id, expectedVersion: withdrawal.version, reason,
      } })}>
      <TextField label="Lý do thu hồi lượt trình" size="small" value={reason} onChange={e => setReason(e.target.value)}/>
    </CommandForm>}
    {data.mayAssign && <CommandForm label="Phân công mua hàng" inline
      disabled={(!buyer || buyers.includes(buyer)) && buyers.length === (data.buyerAssignments?.length ?? 0)}
      request={() => ({ path: '/proposals/' + id + '/buyers', method: 'PUT', body: {
        ...refs, buyers: buyer && !buyers.includes(buyer) ? [...buyers, buyer] : buyers,
      } })}>
      {data.buyerAssignments?.filter(row => buyers.includes(row.id)).map(row =>
        <Chip key={row.id} label={row.name} onDelete={() => setBuyers(previous => previous.filter(item => item !== row.id))}/>)}
      <Participant project={project.id} kind="buyer" proposalId={id} label="Thêm người mua phụ trách" value={buyer} set={setBuyer}/>
    </CommandForm>}
    {lifecycle && data.state !== 'archived' && <CommandForm inline label={data.state === 'revoked' ? 'Khôi phục đề xuất' : action === 'archive' ? 'Lưu trữ đề xuất' : 'Thu hồi đề xuất'}
      disabled={data.state !== 'revoked' && !reason.trim()} confirm="Xác nhận thay đổi trạng thái hồ sơ."
      request={() => ({ path: '/proposals/' + id + '/' + (data.state === 'revoked' ? 'restore' : action), body: { ...refs, confirm: true, reason } })}>
      {data.state !== 'revoked' && <Pick label="Thay đổi trạng thái" value={action} set={setAction} choices={[choice('revoke', 'Thu hồi'), choice('archive', 'Lưu trữ')]}/>}
      <TextField label="Lý do thay đổi" size="small" value={reason} onChange={e => setReason(e.target.value)}/>
    </CommandForm>}
  </Section>;
}

export function ProposalPage() {
  const { id = '' } = useParams();
  return <ProposalDetailView key={id} id={id}/>;
}

export function ProposalReference({ id, label, revision, tab, rowAction }: { id: string; label: string; revision?: string; tab?: string; rowAction?: boolean }) {
  const [open, show] = useState(false);
  return <>
    <DetailButton rowAction={rowAction} onClick={() => show(true)}>{label}</DetailButton>
    <DetailDrawer open={open} close={() => show(false)} wide printable title={label}>
      {open && <ProposalDetailView id={id} initialRevision={revision} initialTab={tab} drawer/>}
    </DetailDrawer>
  </>;
}

export function ProposalDeliveryLines({ id, revision }: { id: string; revision: string }) {
  const result = useProcurement<ProposalDetail>('/proposals/' + id + '/revisions/' + revision);
  return <Stack gap={1}>
    <Pending loading={result.isPending} error={result.error} retry={() => void result.refetch()}/>
    {result.data && <>
      <RecordFacts fields={[["Người đề xuất", result.data.requester], ["Người mua hàng", result.data.buyers?.join(', ') || null]]}/>
      <ProposalContactFacts engineerName={result.data.revision.engineerName} engineerPhone={result.data.revision.engineerPhone}
        deliveryAddress={result.data.revision.deliveryAddress}/>
      <Register title="Tiến độ từng dòng vật tư" rows={result.data.lines} rowKey={row => row.id}
      headings={['Mã vật tư', 'Vật tư', 'Số lượng', 'Ngày cần', 'Ngày đặt', 'NCC hẹn', 'Ngày giao', 'Tình trạng']}
      render={row => [row.code, row.description, number(row.requestedQuantity) + ' ' + (row.unitSnapshot ?? ''),
        date(row.requiredOn), date(row.orderedOn), date(row.promisedOn), date(row.deliveredOn),
        row.cancelled ? 'Đã hủy' : row.received ? 'Đã xác nhận nhận hàng' : row.receivedQuantity ? 'Đã nhận một phần' : row.deliveredOn ? 'Chờ xác nhận' : row.orderedOn ? 'Đã đặt hàng' : 'Chưa đặt hàng']}/>
    </>}
  </Stack>;
}

function ProposalDetailView({ id, initialTab, initialRevision, drawer }: {
  id: string; initialTab?: string; initialRevision?: string; drawer?: boolean;
}) {
  const { workspace, chooseProject, projectId } = useProcurementContext();
  const [params, change] = useSearchParams();
  const [details, setDetails] = useState({ revision: initialRevision ?? '', tab: initialTab ?? 'overview' });
  const navigate = useNavigate();
  const location = useLocation();
  const quoteMode = drawer ? undefined : quotationWorkspace(location.pathname, params);
  const quoteDraft = location.state as { revision?: string; lines?: string[] } | null;
  const history = useProcurement<Page<{ id: string; revision: number; recordedAt: string }>>(id ? '/proposals/' + id + '/revisions' : null);
  const latest = history.data?.items[0]?.id;
  const revision = (drawer ? details.revision : params.get('revision')) || latest;
  const detail = useProcurement<ProposalDetail>(revision ? '/proposals/' + id + '/revisions/' + revision : null);
  const data = detail.data;
  const project = workspace.projects.find(row => row.id === data?.revision.projectId);
  const canonicalProjectId = project?.id;
  useEffect(() => {
    if (!drawer && canonicalProjectId && canonicalProjectId !== projectId) chooseProject(canonicalProjectId, {}, true);
  }, [drawer, canonicalProjectId, chooseProject, projectId]);
  const chosenTab = drawer ? details.tab : params.get('tab');
  const canTrack = ['proposal.read', 'tracking.write', 'handover.write', 'delivery.confirm', 'receipt.confirm'].some(p => permits(project, p));
  const view = params.get('view');
  const control = !drawer && (view === 'control' || view === 'quotes');
  const canDocuments = !data?.revision.legacyState && (permits(project, 'attachment.read') || permits(project, 'attachment.write'));
  const tab = chosenTab === 'quote' ? 'quote' : chosenTab === 'tracking' && canTrack ? 'tracking'
    : control && (chosenTab === 'approval' || chosenTab === 'norm' || chosenTab === 'documents' && canDocuments) ? chosenTab : 'overview';
  function select(key: 'revision' | 'tab', value: string) {
    if (drawer) { setDetails(previous => ({ ...previous, [key]: value })); return; }
    const next = new URLSearchParams(params);
    next.set(key, value);
    if (key === 'revision') next.delete('evaluationRevision');
    change(next, { replace: true });
  }
  function done(result: Outcome) {
    if (result.relatedId) select('revision', result.relatedId);
  }
  if (quoteMode && data && project) {
    return <Quotations key={data.revision.id} id={id} data={data} project={project} current={revision === latest} workspaceMode={quoteMode}
      draftLines={quoteDraft?.revision === data.revision.id ? quoteDraft.lines : undefined}/>;
  }
  return <Stack gap={2} sx={{ '@media print': { '& .no-print': { display: 'none' } } }}>
    {!drawer && <PageHeader title={data?.revision.businessNumber ? 'Đề xuất ' + data.revision.businessNumber : 'Chi tiết đề xuất'}
      actions={data && <Stack className="no-print" direction="row" flexWrap="wrap" gap={1}>
        <Button variant="outlined" onClick={() => window.print()}>In đề xuất</Button>
        {permits(project, 'report.export') && <ExportButton path={'/proposals/' + id + '/revisions/' + data.revision.id + '/export'}
          name="Chi tiet de xuat.xlsx">Xuất đề xuất</ExportButton>}
      </Stack>}>
      {project && project.code + ' · ' + project.name}
    </PageHeader>}
    <Pending loading={history.isPending || Boolean(revision) && detail.isPending} error={history.error ?? detail.error}
      retry={() => { void history.refetch(); if (revision) void detail.refetch(); }}/>
    {data && project && <>
      <Stack direction={{ xs: 'column', sm: 'row' }} flexWrap="wrap" alignItems={{ sm: 'center' }} gap={2} className="no-print">
        {(history.data?.items.length ?? 0) > 1
          ? <Pick label="Phiên bản đề xuất" value={revision ?? ''} set={value => select('revision', value)}
            choices={(history.data?.items ?? []).map(row => choice(row.id, 'Phiên bản ' + row.revision + ' · ' + date(row.recordedAt)))}/>
          : <Typography variant="body2" color="text.secondary">Phiên bản {data.revision.revision} · {date(data.revision.businessDate)}</Typography>}
        <Status value={data.state}/>
        {data.revision.legacyState && <Chip size="small" variant="outlined" label="Nhập từ Legacy"/>}
        {drawer && procLink('/procurement/proposals/' + id + query({ project: project.id, revision, tab }), 'Mở trang đầy đủ để in hoặc xuất')}
      </Stack>
      <Tabs className="no-print" value={tab} onChange={(_, value: string) => select('tab', value)} aria-label="Nghiệp vụ đề xuất" variant="scrollable" scrollButtons="auto">
        <Tab value="overview" label="Đề xuất vật tư"/>
        {control && <Tab value="norm" label="Đối chiếu định mức"/>}
        <Tab value="quote" label="So sánh nhà cung cấp"/>
        {canTrack && <Tab value="tracking" label="Theo dõi giao nhận"/>}
        {control && <Tab value="approval" label="Ký duyệt và lịch sử"/>}
        {control && canDocuments && <Tab value="documents" label="Chứng từ"/>}
      </Tabs>
      {control && tab === 'overview' && <>
        <ProposalControl key={data.revision.id} id={id} data={data} project={project} current={revision === latest}
          createQuote={lines => {
            const next = new URLSearchParams(params);
            next.set('project', project.id);
            next.set('revision', data.revision.id);
            next.set('tab', 'quote');
            next.set('quoteEditor', 'new');
            next.delete('evaluation');
            next.delete('evaluationRevision');
            void navigate({ pathname: '/procurement/proposals/' + id, search: next.toString() }, { state: { revision: data.revision.id, lines } });
          }}/>
        <Accordion variant="outlined" disableGutters sx={{ borderRadius: 2, '&::before': { display: 'none' } }}>
          <AccordionSummary expandIcon={<Box component="span" aria-hidden="true">⌄</Box>}>
            <Typography fontWeight={650}>Thông tin giao nhận và người phụ trách</Typography>
          </AccordionSummary>
          <AccordionDetails><Stack gap={1.5}>
            <ProposalContactFacts engineerName={data.revision.engineerName} engineerPhone={data.revision.engineerPhone}
              deliveryAddress={data.revision.deliveryAddress}/>
            <RecordFacts fields={[[ 'Số lệnh', data.revision.orderNumber ?? 'Chưa có' ], [ 'Người đề xuất', data.requester ], [ 'Mua hàng phụ trách', data.buyers?.join(', ') || 'Chưa phân công' ]]}/>
            {data.revision.note && <Typography>{data.revision.note}</Typography>}
          </Stack></AccordionDetails>
        </Accordion>
      </>}
      {(!control && tab === 'overview' || tab === 'norm') && <>
        {!control && <Section title="Thông tin giao nhận và liên hệ">
          <ProposalContactFacts engineerName={data.revision.engineerName} engineerPhone={data.revision.engineerPhone}
            deliveryAddress={data.revision.deliveryAddress}
            missingAlert={!data.revision.legacyState && permits(project, 'proposal.write') && ['draft', 'rejected'].includes(data.state)}/>
          {data.revision.note && <Typography>{data.revision.note}</Typography>}
        </Section>}
        <Section title="Chi tiết vật tư">
          <Register sticky sortable title="Chi tiết vật tư" rows={data.lines} rowKey={row => row.id}
            headings={['Mã vật tư', 'Nội dung', 'ĐVT', 'Lượng', 'Dòng định mức', 'Định mức', 'Lũy kế trước', 'Vượt định mức', 'Ngày cần', 'Lý do']}
            render={row => [row.code, row.description, row.unitSnapshot, number(row.requestedQuantity),
              row.allocations?.map(item => [item.groupNumber, item.groupName ?? 'Chưa phân loại'].filter(Boolean).join('. ') + (item.number ? ' · dòng ' + item.number : '') + ': ' + number(item.quantity)).join('; ') || '—',
              number(row.normQuantity), number(row.priorQuantity),
              row.normQuantity == null || row.priorQuantity == null ? '—' : row.normQuantity === 0 ? 'Ngoài định mức' :
                number(Math.max(0, row.requestedQuantity + row.priorQuantity - row.normQuantity)
                  - Math.max(0, row.priorQuantity - row.normQuantity)), date(row.requiredOn), row.varianceReason]}/>
        </Section>
      </>}
      {(tab === 'approval' || tab === 'overview' && !control) && <>
        <Section title="Lịch sử ký duyệt">
          {!data.rounds.length && <Alert severity="info">Đề xuất chưa có vòng ký.</Alert>}
          {data.rounds.map(round => <Stack key={round.id} gap={.75}>
            <Typography variant="subtitle2">Trình ngày {date(round.submittedAt)}{round.closedAt && ' · Kết thúc ' + date(round.closedAt)}</Typography>
            <Register title="Các bước ký" rows={round.steps} rowKey={row => String(row.position)}
              headings={['Bước ký', 'Kết quả', 'Ngày', 'Ý kiến']}
              render={row => [row.roleSnapshot, <Status key="state" value={row.outcome ?? 'pending'}/>, date(row.recordedAt), row.reason]}/>
            {!data.revision.legacyState && <SignatureEvidence project={project.id} round={round.id}/>}
            <Divider/>
          </Stack>)}
        </Section>
      </>}
        {canDocuments && (tab === 'documents' || tab === 'overview' && !control) && <Stack className="no-print" gap={2}>
          {tab === 'documents' && opensOrders(project) && <ProposalOrders id={id}/>}
          <Section title="Chứng từ đề xuất"><Documents key={data.revision.id} project={project.id} targetId={data.revision.id} kind="proposal"/></Section>
        </Stack>}
        {tab === 'overview' && revision === latest && !data.revision.legacyState && <Stack className="no-print"><ProposalActions key={data.revision.id + ':' + data.revision.version} id={id} project={project} data={data} done={done}/></Stack>}
      {tab === 'quote' && <Quotations key={data.revision.id} id={id} data={data} project={project} current={revision === latest}/>}
      {tab === 'tracking' && <Tracking key={data.revision.id} id={id} data={data} project={project} current={revision === latest}/>}
    </>}
  </Stack>;
}
