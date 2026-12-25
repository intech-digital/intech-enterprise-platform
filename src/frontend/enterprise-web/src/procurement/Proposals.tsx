import { useState } from 'react';
import { Alert, Button, Checkbox, Chip, Divider, FormControlLabel, Stack, Tab, Tabs, TextField, Typography } from '@mui/material';
import { useLocation, useParams, useSearchParams } from 'react-router-dom';
import { permits, query, useProcurement, type Choice, type Outcome, type Page, type Project } from './api';
import { EvidenceField, MaterialLines, Participant, WorkbookForm, emptyLine, validLines, type EditLine } from './forms';
import { CommandForm, DetailButton, DetailDrawer, ExportButton, FormGrid, PageHeader, Pagination, Pending, Pick, Register, Section, Status, choice, date, number, procLink } from './shared';
import { useProcurementContext } from './Workspace';
import { Quotations, Tracking } from './Fulfillment';
import { Documents, SignatureEvidence } from './Documents';
import { stages, timelineStatuses, type TimelineItem } from './timelineLabels';

export interface Proposal { id: string; projectId: string; businessNumber: string | null; revisionId: string; revision: number; version: number; businessDate: string | null; revokedAt: string | null; legacyState: string | null }
export interface ProposalLine { id: string; materialId: string; code: string | null; description: string; requestedQuantity: number; unitSnapshot: string; normQuantity: number | null;
  priorQuantity: number | null; requiredOn: string | null; varianceReason: string | null; trackingVersion: number | null;
  orderedOn: string | null; promisedOn: string | null; committedOn: string | null; deliveredOn: string | null; received: boolean; cancelled: boolean;
  quoteStamped: boolean | null; invoiceReceived: boolean | null; handover: boolean | null }
export interface ProposalDetail {
  revision: { id: string; projectId: string; businessNumber: string | null; revision: number; version: number; businessDate: string | null; note: string | null; legacyState: string | null; urgent: boolean | null };
  lines: ProposalLine[]; state: string;
  rounds: { id: string; submittedAt: string; closedAt: string | null; version: number;
    steps: { position: number; roleSnapshot: string | null; outcome: string | null; reason: string | null; recordedAt: string | null }[] }[];
}

export default function Proposals() {
  const [params] = useSearchParams();
  const { projects } = useProcurementContext();
  const view = params.get('view') ?? (projects.some(row => permits(row, 'proposal.write')) ? 'mine' : 'control');
  return <ProposalRegister key={view} view={view}/>;
}

interface StockDraft { projectId: string; material: Choice; quantity: number }
function ProposalRegister({ view }: { view: string }) {
  const { project, projects, company, unit, projectType } = useProcurementContext();
  const [params, setParams] = useSearchParams();
  const stock = (useLocation().state as { stock?: StockDraft } | null)?.stock;
  const initial = view === 'mine' && stock && project?.id === stock.projectId && permits(project, 'proposal.write', true) ? stock : undefined;
  const [offset, setOffset] = useState(0);
  const [search, setSearch] = useState('');
  const [list, setList] = useState('open');
  const [mine, setMine] = useState(false);
  const [open, setOpen] = useState('');
  const [selected, selectProposal] = useState<{ id: string; projectId: string; title: string; revision?: string }>();
  const [revoked, showRevoked] = useState(false);
  const title = view === 'quotes' ? 'So sánh nhà cung cấp' : view === 'control' ? 'Kiểm soát đề xuất MH'
    : view === 'project' ? 'Đề xuất của dự án' : 'Lập đề xuất';
  const canSeeActive = view === 'mine' && (project ? [project] : projects).some(item => permits(item, 'report.read', true) && permits(item, 'proposal.read'));
  const activeList = canSeeActive && list === 'open';
  const scope = { projectId: project?.id, companyId: company, unitId: unit, projectType };
  const register = useProcurement<Page<Proposal>>(activeList ? null : '/proposals' + query({ ...scope,
    offset, search, view: revoked ? 'revoked' : view === 'project' ? undefined : view }));
  const processing = useProcurement<Page<TimelineItem> & { statusCounts: { status: keyof typeof timelineStatuses; count: number }[] }>(activeList ? '/reports/dashboard' + query({
    ...scope, timelineOnly: true, timelineView: mine ? 'open-mine' : 'open', offset, search,
  }) : null);
  const name = new Map(projects.map(item => [item.id, item.name]));
  const [stockDismissed, dismissStock] = useState(false);
  const canDraft = view === 'mine' && permits(project, 'proposal.write', true);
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

  const tab = view === 'quotes' ? 'quote' : 'overview';
  const active = selected && projects.some(item => item.id === selected.projectId) && (!project || project.id === selected.projectId) ? selected : undefined;
  if (project && draft) return <Stack gap={2}>
    <PageHeader title="Lập đề xuất vật tư" actions={<Button onClick={() => showDraft(false)}>Quay lại danh sách</Button>}>{project.name}</PageHeader>
    <Section title="Thông tin và vật tư đề xuất">
      <ProposalDraft key={project.id} project={project} stock={stockDismissed ? undefined : initial} done={toDetail}/>
    </Section>
  </Stack>;
  return <Stack gap={2}><PageHeader title={title} actions={canDraft && <>
    <Button variant="contained" onClick={() => showDraft(true)}>Lập đề xuất</Button>
    <Button variant="outlined" onClick={() => setOpen(open === 'xlsx' ? '' : 'xlsx')}>Nhập XLSX</Button>
  </>}>{project?.name ?? (view === 'mine' ? 'Chọn dự án để lập đề xuất.' : undefined)}</PageHeader>
    <DetailDrawer open={Boolean(project && open === 'xlsx')} close={() => setOpen('')} wide title="Nhập lệnh đề xuất" subtitle={project?.name}>
      {project && open === 'xlsx' && <WorkbookForm key={project.id} id={project.id} kind="proposal" done={toDetail}/>}
    </DetailDrawer>
    <Section title={view === 'mine' ? 'Đề xuất vật tư' : title}>
      {canSeeActive && <Tabs value={list} aria-label="Phạm vi đề xuất" variant="scrollable" onChange={(_, value: string) => { setList(value); setOffset(0); }}>
        <Tab value="open" label="Đang xử lý"/><Tab value="authored" label="Đề xuất tôi đã lập"/>
      </Tabs>}
      {view === 'control' && <Tabs value={revoked ? 'revoked' : 'control'} aria-label="Đề xuất mua hàng" onChange={(_, value: string) => {
        showRevoked(value === 'revoked'); setOffset(0);
      }}>
        <Tab value="control" label="Đề xuất đã duyệt"/>
        <Tab value="revoked" label="Lệnh đã thu hồi"/>
      </Tabs>}
      <Stack direction={{ xs: 'column', sm: 'row' }} gap={2} flexWrap="wrap">
        <TextField size="small" type="search" label={activeList ? 'Tìm công trình hoặc số đề xuất' : 'Tìm theo số đề xuất'}
          slotProps={{ htmlInput: { maxLength: 120 } }} value={search} onChange={e => { setSearch(e.target.value); setOffset(0); }}/>
        {activeList && <FormControlLabel label="Chỉ liên quan đến tôi"
          control={<Checkbox checked={mine} onChange={e => { setMine(e.target.checked); setOffset(0); }}/>}/>}
      </Stack>
      {activeList && <>
        <Pending loading={processing.isPending} error={processing.error} retry={() => void processing.refetch()}/>
        {processing.data && <>
          <Stack direction="row" gap={1} flexWrap="wrap">{processing.data.statusCounts?.map(row =>
            <Chip key={row.status} label={timelineStatuses[row.status][0] + ' · ' + row.count} color={timelineStatuses[row.status][1]} variant="outlined"/>)}</Stack>
          <Register sticky title="Đề xuất đang xử lý" rows={processing.data.items} rowKey={row => row.id}
          headings={['Đề xuất', 'Dự án', 'Người lập', 'Mua hàng', 'Ngày đề xuất', 'Trạng thái', 'Công đoạn', 'Tiến độ', 'Đã giao / số dòng', 'Ngày cần gần nhất']}
          render={row => {
            const [label, color] = timelineStatuses[row.status];
            return [<DetailButton key="proposal" onClick={() => selectProposal({
              id: row.id, projectId: row.projectId, title: row.number ?? 'Đề xuất vật tư', revision: row.revisionId,
            })}>{row.number ?? 'Đề xuất vật tư'}</DetailButton>, row.projectName, row.author, row.buyers?.join(', ') || '—', date(row.businessDate),
            <Status value={row.workflow}/>, stages[row.stage],
            <Chip key="state" label={label} size="small" color={color} variant="outlined"/>,
            `${number(row.deliveredCount)} / ${number(row.lineCount)}`, date(row.neededOn)];
          }}/>
          <Pagination count={processing.data.count} offset={offset} change={setOffset}/></>}
      </>}
      {!activeList && <Pending loading={register.isPending} error={register.error} retry={() => void register.refetch()}/>}
      {!activeList && register.data && <><Register sticky title="Sổ đề xuất" rows={register.data.items} headings={['Số đề xuất', 'Dự án', 'Ngày', 'Phiên bản', 'Trạng thái lịch sử']}
        rowKey={row => row.id} render={row => [view === 'control' || view === 'quotes'
          ? procLink('/procurement/proposals/' + row.id + query({ project: row.projectId, view, tab }), row.businessNumber ?? 'Đề xuất nháp', true)
          : <DetailButton key="proposal" onClick={() => selectProposal({
          id: row.id, projectId: row.projectId, title: row.businessNumber ?? 'Đề xuất nháp',
        })}>{row.businessNumber ?? 'Đề xuất nháp'}</DetailButton>,
          name.get(row.projectId), date(row.businessDate), row.revision, row.revokedAt || row.legacyState ? <Status key="state" value={row.revokedAt ? 'revoked' : row.legacyState!}/> : '']}/>
        <Pagination count={register.data.count} offset={offset} change={setOffset}/></>}
    </Section>
    <DetailDrawer open={Boolean(active)} close={() => selectProposal(undefined)} wide printable title={active?.title ?? 'Chi tiết đề xuất'}
      subtitle={active && name.get(active.projectId)}>
      {active && <ProposalDetailView key={active.id} id={active.id} initialTab={tab} initialRevision={active.revision} drawer/>}
    </DetailDrawer>
  </Stack>;
}

function ProposalDraft({ project, proposal, existing, stock, done }: { project: Project; proposal?: string; existing?: ProposalDetail; stock?: StockDraft; done: (result: Outcome) => void }) {
  const reasons = useProcurement<string[]>(permits(project, 'proposal.write', true) ? '/projects/' + project.id + '/proposal-reasons' : null);
  const catalog = useProcurement<Page<Choice>>('/projects/' + project.id + '/materials?limit=100');
  const [lines, setLines] = useState<EditLine[]>(existing?.lines.length
    ? existing.lines.map(row => ({ materialId: row.materialId, quantity: String(row.requestedQuantity), requiredOn: row.requiredOn ?? '', varianceReason: row.varianceReason ?? '', price: '' }))
    : [stock ? { ...emptyLine(), materialId: stock.material.id, quantity: String(stock.quantity) } : emptyLine()]);
  const [businessDate, setDate] = useState(existing?.revision.businessDate ?? '');
  const [note, setNote] = useState(existing?.revision.note ?? '');
  const [urgent, setUrgent] = useState(existing?.revision.urgent === true);
  function request() {
    const draft = { businessDate: businessDate || null, note, urgent, lines: lines.map(row => ({
      materialId: row.materialId, quantity: Number(row.quantity), requiredOn: row.requiredOn || null, varianceReason: row.varianceReason || null,
    })) };
    return existing && proposal ? { path: '/proposals/' + proposal + '/draft', method: 'PUT' as const,
      body: { revisionId: existing.revision.id, expectedVersion: existing.revision.version, draft } }
      : { path: '/projects/' + project.id + '/proposals', body: draft };
  }
  return <CommandForm label={existing ? 'Lưu phiên bản nháp' : 'Lưu đề xuất nháp'} request={request} disabled={!validLines(lines, true)} onDone={done}>
    <FormGrid>
      <TextField label="Ngày đề xuất" type="date" size="small" value={businessDate} onChange={e => setDate(e.target.value)} slotProps={{ inputLabel: { shrink: true } }}/>
      <FormControlLabel label="Đề xuất gấp" control={<Checkbox checked={urgent} onChange={e => setUrgent(e.target.checked)}/>}/>
    </FormGrid>
    <TextField label="Ghi chú đề xuất" size="small" multiline value={note} onChange={e => setNote(e.target.value)}/>
    <Pending error={reasons.error}/>
    <MaterialLines items={stock && !catalog.data?.items.some(row => row.id === stock.material.id)
      ? [stock.material, ...(catalog.data?.items ?? [])] : catalog.data?.items ?? []} lines={lines} change={setLines} variant="proposal" reasons={reasons.data}/>
    <Pending error={catalog.error}/>
  </CommandForm>;
}

function ProposalActions({ id, project, data, done }: { id: string; project: Project; data: ProposalDetail; done: (result: Outcome) => void }) {
  const [controller, setController] = useState('');
  const [lead, setLead] = useState('');
  const [director, setDirector] = useState('');
  const [signature, setSignature] = useState('');
  const [buyer, setBuyer] = useState('');
  const [over, setOver] = useState(false);
  const [reason, setReason] = useState('');
  const [showEdit, edit] = useState(false);
  const [action, setAction] = useState('revoke');
  const writable = permits(project, 'proposal.write');
  const lifecycle = permits(project, 'proposal.archive');
  const canDraft = writable && ['draft', 'rejected'].includes(data.state);
  const refs = { revisionId: data.revision.id, expectedVersion: data.revision.version };
  if (!canDraft && !lifecycle && !(data.state === 'approved' && permits(project, 'proposal.assign'))) return null;
  return <Section title="Xử lý đề xuất">
    {canDraft && <>
      <Button sx={{ alignSelf: 'flex-start' }} onClick={() => edit(true)}>Sửa đề xuất</Button>
      <DetailDrawer open={showEdit} close={() => edit(false)} title="Sửa đề xuất" subtitle={data.revision.businessNumber ?? project.name} wide>
        {showEdit && <ProposalDraft project={project} proposal={id} existing={data} done={outcome => { edit(false); done(outcome); }}/>}
      </DetailDrawer>
      <CommandForm label="Trình ký đề xuất" disabled={!signature || new Set([controller, lead, director].filter(Boolean)).size !== 3 || !data.lines.length}
          request={() => ({ path: '/proposals/' + id + '/submit', body: { ...refs, signers: [controller, lead, director], signatureId: signature, confirmOverNorm: over } })}
          onDone={done}>
          <FormGrid>
            <Participant project={project.id} kind="controller" proposalId={id} label="Kiểm soát viên" value={controller} set={setController}/>
            <Participant project={project.id} kind="site-lead" proposalId={id} label="Chỉ huy trưởng" value={lead} set={setLead}/>
            <Participant project={project.id} kind="director" proposalId={id} label="Giám đốc" value={director} set={setDirector}/>
          </FormGrid>
          <EvidenceField project={project.id} kind="signature" label="Chữ ký người trình" value={signature} set={setSignature}/>
          <FormControlLabel control={<Checkbox checked={over} onChange={e => setOver(e.target.checked)}/>} label="Xác nhận có dòng vượt định mức"/>
      </CommandForm>
    </>}
    {data.state === 'approved' && permits(project, 'proposal.assign') && <CommandForm label="Phân công mua hàng" disabled={!buyer} inline
      request={() => ({ path: '/proposals/' + id + '/buyers', method: 'PUT', body: { ...refs, buyers: [buyer] } })}>
      <Participant project={project.id} kind="buyer" proposalId={id} label="Người mua phụ trách" value={buyer} set={setBuyer}/>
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
    {result.data && <Register title="Tiến độ từng dòng vật tư" rows={result.data.lines} rowKey={row => row.id}
      headings={['Mã vật tư', 'Vật tư', 'Số lượng', 'Ngày cần', 'Ngày đặt', 'NCC hẹn', 'Ngày giao', 'Tình trạng']}
      render={row => [row.code, row.description, number(row.requestedQuantity) + ' ' + (row.unitSnapshot ?? ''),
        date(row.requiredOn), date(row.orderedOn), date(row.promisedOn), date(row.deliveredOn),
        row.cancelled ? 'Đã hủy' : row.received ? 'Đã xác nhận nhận hàng' : row.deliveredOn ? 'Chờ xác nhận' : row.orderedOn ? 'Đã đặt hàng' : 'Chưa đặt hàng']}/>}
  </Stack>;
}

function ProposalDetailView({ id, initialTab, initialRevision, drawer }: {
  id: string; initialTab?: string; initialRevision?: string; drawer?: boolean;
}) {
  const { workspace } = useProcurementContext();
  const [params, change] = useSearchParams();
  const [details, setDetails] = useState({ revision: initialRevision ?? '', tab: initialTab ?? 'overview' });
  const history = useProcurement<Page<{ id: string; revision: number; recordedAt: string }>>(id ? '/proposals/' + id + '/revisions' : null);
  const latest = history.data?.items[0]?.id;
  const revision = (drawer ? details.revision : params.get('revision')) || latest;
  const detail = useProcurement<ProposalDetail>(revision ? '/proposals/' + id + '/revisions/' + revision : null);
  const data = detail.data;
  const project = workspace.projects.find(row => row.id === data?.revision.projectId);
  const chosenTab = drawer ? details.tab : params.get('tab');
  const canQuote = ['evaluation.read', 'evaluation.write'].some(p => permits(project, p));
  const canTrack = ['proposal.read', 'tracking.write', 'delivery.confirm', 'receipt.confirm'].some(p => permits(project, p));
  const control = !drawer && params.get('view') === 'control';
  const canDocuments = !data?.revision.legacyState && (permits(project, 'attachment.read') || permits(project, 'attachment.write'));
  const tab = chosenTab === 'quote' && canQuote ? 'quote' : chosenTab === 'tracking' && canTrack ? 'tracking'
    : control && (chosenTab === 'approval' || chosenTab === 'norm' || chosenTab === 'documents' && canDocuments) ? chosenTab : 'overview';
  function select(key: 'revision' | 'tab', value: string) {
    if (drawer) { setDetails(previous => ({ ...previous, [key]: value })); return; }
    const next = new URLSearchParams(params); next.set(key, value); change(next, { replace: true });
  }
  function done(result: Outcome) {
    if (result.relatedId) select('revision', result.relatedId);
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
      {data.revision.legacyState && <Alert severity="info">Hồ sơ lịch sử từ Legacy. Xem nội dung và tiến độ đã lưu.</Alert>}
      <Stack direction={{ xs: 'column', sm: 'row' }} flexWrap="wrap" alignItems={{ sm: 'center' }} gap={2} className="no-print">
        <Pick label="Phiên bản đề xuất" value={revision ?? ''} set={value => select('revision', value)}
          choices={(history.data?.items ?? []).map(row => choice(row.id, 'Phiên bản ' + row.revision + ' · ' + date(row.recordedAt)))}/>
        <Status value={data.state}/>
        {drawer && procLink('/procurement/proposals/' + id + query({ project: project.id, revision, tab }), 'Mở trang đầy đủ để in hoặc xuất')}
      </Stack>
      <Tabs className="no-print" value={tab} onChange={(_, value: string) => select('tab', value)} aria-label="Nghiệp vụ đề xuất" variant="scrollable" scrollButtons="auto">
        <Tab value="overview" label="Đề xuất vật tư"/>
        {control && <Tab value="norm" label="Đối chiếu định mức"/>}
        {canQuote && <Tab value="quote" label="So sánh nhà cung cấp"/>}
        {canTrack && <Tab value="tracking" label="Theo dõi giao nhận"/>}
        {control && <Tab value="approval" label="Ký duyệt và lịch sử"/>}
        {control && canDocuments && <Tab value="documents" label="Chứng từ"/>}
      </Tabs>
      {(tab === 'overview' || tab === 'norm') && <>
        <Section title="Chi tiết vật tư">
          {data.revision.note && <Typography>{data.revision.note}</Typography>}
          <Register sticky title="Chi tiết vật tư" rows={data.lines} rowKey={row => row.id}
            headings={['Mã vật tư', 'Nội dung', 'ĐVT', 'Lượng', 'Định mức', 'Lũy kế trước', 'Vượt định mức', 'Ngày cần', 'Lý do']}
            render={row => [row.code, row.description, row.unitSnapshot, number(row.requestedQuantity), number(row.normQuantity), number(row.priorQuantity),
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
        {canDocuments && (tab === 'documents' || tab === 'overview' && !control) && <Stack className="no-print">
          <Section title="Chứng từ đề xuất"><Documents key={data.revision.id} project={project.id} targetId={data.revision.id} kind="proposal"/></Section>
        </Stack>}
        {tab === 'overview' && revision === latest && !data.revision.legacyState && <Stack className="no-print"><ProposalActions key={data.revision.id + ':' + data.revision.version} id={id} project={project} data={data} done={done}/></Stack>}
      {tab === 'quote' && <Quotations key={data.revision.id} id={id} data={data} project={project} current={revision === latest && !data.revision.legacyState}/>}
      {tab === 'tracking' && <Tracking key={data.revision.id} id={id} data={data} project={project} current={revision === latest && !data.revision.legacyState}/>}
    </>}
  </Stack>;
}
