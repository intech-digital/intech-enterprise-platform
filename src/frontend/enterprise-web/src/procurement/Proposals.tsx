import { useState } from 'react';
import { Alert, Button, Checkbox, Divider, FormControlLabel, Stack, Tab, Tabs, TextField, Typography } from '@mui/material';
import { useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { permits, query, useProcurement, type Choice, type Outcome, type Page, type Project } from './api';
import { EvidenceField, MaterialLines, Participant, WorkbookForm, emptyLine, validLines, type EditLine } from './forms';
import { CommandForm, ExportButton, PageHeader, Pagination, Pending, Pick, Register, Section, Status, choice, date, number, procLink } from './shared';
import { useProcurementContext } from './Workspace';
import { Quotations, Tracking } from './Fulfillment';
import { Documents, SignatureEvidence } from './Documents';

export interface Proposal { id: string; projectId: string; businessNumber: string | null; revisionId: string; revision: number; version: number; businessDate: string | null; revokedAt: string | null; legacyState: string | null }
export interface ProposalLine { id: string; materialId: string; description: string; requestedQuantity: number; unitSnapshot: string; normQuantity: number | null;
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

function ProposalRegister({ view }: { view: string }) {
  const { project, projects, company, unit, projectType } = useProcurementContext();
  const navigate = useNavigate();
  const [offset, setOffset] = useState(0);
  const [search, setSearch] = useState('');
  const [open, setOpen] = useState('');
  const [revoked, showRevoked] = useState(false);
  const title = view === 'quotes' ? 'So sánh nhà cung cấp' : view === 'control' ? 'Kiểm soát đề xuất MH' : 'Lập đề xuất';
  const register = useProcurement<Page<Proposal>>('/proposals' + query({ projectId: project?.id, companyId: company, unitId: unit,
    projectType, offset, search, view: revoked ? 'revoked' : view }));
  const name = new Map(projects.map(item => [item.id, item.name]));
  function toDetail(result: Outcome) {
    navigate('/procurement/proposals/' + result.id + query({ project: project?.id, revision: result.relatedId }));
  }

  return <Stack gap={2}><PageHeader title={title} actions={view === 'mine' && permits(project, 'proposal.write', true) && <>
    <Button variant="contained" onClick={() => setOpen(open === 'draft' ? '' : 'draft')}>Lập đề xuất</Button>
    <Button variant="outlined" onClick={() => setOpen(open === 'xlsx' ? '' : 'xlsx')}>Nhập XLSX</Button>
  </>}>{project?.name ?? (view === 'mine' ? 'Chọn dự án để lập đề xuất.' : undefined)}</PageHeader>
    {project && open === 'draft' && <Section title="Đề xuất mới"><ProposalDraft key={project.id} project={project} done={toDetail}/></Section>}
    {project && open === 'xlsx' && <Section title="Nhập lệnh đề xuất"><WorkbookForm key={project.id} id={project.id} kind="proposal" done={toDetail}/></Section>}
    <Section title={view === 'mine' ? 'Đề xuất vật tư tôi đã lập' : title}>
      {view === 'control' && <Tabs value={revoked ? 'revoked' : 'control'} aria-label="Đề xuất mua hàng" onChange={(_, value: string) => {
        showRevoked(value === 'revoked'); setOffset(0);
      }}>
        <Tab value="control" label="Đề xuất đã duyệt"/>
        <Tab value="revoked" label="Lệnh đã thu hồi"/>
      </Tabs>}
      <TextField size="small" label="Tìm theo số đề xuất" value={search} onChange={e => { setSearch(e.target.value); setOffset(0); }}/>
      <Pending loading={register.isPending} error={register.error} retry={() => void register.refetch()}/>
      {register.data && <><Register title="Sổ đề xuất" rows={register.data.items} headings={['Số đề xuất', 'Công trình', 'Ngày', 'Phiên bản', 'Trạng thái lịch sử']}
        rowKey={row => row.id} render={row => [procLink('/procurement/proposals/' + row.id + query({ project: row.projectId,
          tab: view === 'quotes' ? 'quote' : undefined, view: view === 'control' ? 'control' : undefined }), row.businessNumber ?? 'Đề xuất nháp'),
          name.get(row.projectId), date(row.businessDate), row.revision, row.revokedAt || row.legacyState ? <Status key="state" value={row.revokedAt ? 'revoked' : row.legacyState!}/> : '']}/>
        <Pagination count={register.data.count} offset={offset} change={setOffset}/></>}
    </Section>
  </Stack>;
}

function ProposalDraft({ project, proposal, existing, done }: { project: Project; proposal?: string; existing?: ProposalDetail; done: (result: Outcome) => void }) {
  const catalog = useProcurement<Page<Choice>>('/projects/' + project.id + '/materials?limit=100');
  const [lines, setLines] = useState<EditLine[]>(existing?.lines.length
    ? existing.lines.map(row => ({ materialId: row.materialId, quantity: String(row.requestedQuantity), requiredOn: row.requiredOn ?? '', varianceReason: row.varianceReason ?? '', price: '' }))
    : [emptyLine()]);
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
    <TextField label="Ngày đề xuất" type="date" size="small" value={businessDate} onChange={e => setDate(e.target.value)} slotProps={{ inputLabel: { shrink: true } }}/>
    <TextField label="Ghi chú đề xuất" size="small" multiline value={note} onChange={e => setNote(e.target.value)}/>
    <FormControlLabel label="Đề xuất gấp" control={<Checkbox checked={urgent} onChange={e => setUrgent(e.target.checked)}/>}/>
    <MaterialLines items={catalog.data?.items ?? []} lines={lines} change={setLines} variant="proposal"/>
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
      <Button sx={{ alignSelf: 'flex-start' }} onClick={() => edit(!showEdit)}>{showEdit ? 'Đóng biểu mẫu sửa' : 'Sửa đề xuất'}</Button>
      {showEdit ? <ProposalDraft project={project} proposal={id} existing={data} done={outcome => { edit(false); done(outcome); }}/>
        : <CommandForm label="Trình ký đề xuất" disabled={!signature || new Set([controller, lead, director].filter(Boolean)).size !== 3 || !data.lines.length}
          request={() => ({ path: '/proposals/' + id + '/submit', body: { ...refs, signers: [controller, lead, director], signatureId: signature, confirmOverNorm: over } })}
          onDone={done}>
          <Participant project={project.id} kind="controller" proposalId={id} label="Kiểm soát viên" value={controller} set={setController}/>
          <Participant project={project.id} kind="site-lead" proposalId={id} label="Chỉ huy trưởng" value={lead} set={setLead}/>
          <Participant project={project.id} kind="director" proposalId={id} label="Giám đốc" value={director} set={setDirector}/>
          <EvidenceField project={project.id} kind="signature" label="Chữ ký người trình" value={signature} set={setSignature}/>
          <FormControlLabel control={<Checkbox checked={over} onChange={e => setOver(e.target.checked)}/>} label="Xác nhận có dòng vượt định mức"/>
        </CommandForm>}
    </>}
    {data.state === 'approved' && permits(project, 'proposal.assign') && <CommandForm label="Phân công mua hàng" disabled={!buyer}
      request={() => ({ path: '/proposals/' + id + '/buyers', method: 'PUT', body: { ...refs, buyers: [buyer] } })}>
      <Participant project={project.id} kind="buyer" proposalId={id} label="Người mua phụ trách" value={buyer} set={setBuyer}/>
    </CommandForm>}
    {lifecycle && data.state !== 'archived' && <CommandForm label={data.state === 'revoked' ? 'Khôi phục đề xuất' : action === 'archive' ? 'Lưu trữ đề xuất' : 'Thu hồi đề xuất'}
      disabled={data.state !== 'revoked' && !reason.trim()} confirm="Xác nhận thay đổi trạng thái hồ sơ."
      request={() => ({ path: '/proposals/' + id + '/' + (data.state === 'revoked' ? 'restore' : action), body: { ...refs, confirm: true, reason } })}>
      {data.state !== 'revoked' && <Pick label="Thay đổi trạng thái" value={action} set={setAction} choices={[choice('revoke', 'Thu hồi'), choice('archive', 'Lưu trữ')]}/>}
      <TextField label="Lý do thay đổi" size="small" value={reason} onChange={e => setReason(e.target.value)}/>
    </CommandForm>}
  </Section>;
}

export function ProposalPage() {
  const { id = '' } = useParams();
  const { workspace } = useProcurementContext();
  const [params, change] = useSearchParams();
  const history = useProcurement<Page<{ id: string; revision: number; recordedAt: string }>>(id ? '/proposals/' + id + '/revisions' : null);
  const latest = history.data?.items[0]?.id;
  const revision = params.get('revision') || latest;
  const detail = useProcurement<ProposalDetail>(revision ? '/proposals/' + id + '/revisions/' + revision : null);
  const data = detail.data;
  const project = workspace.projects.find(row => row.id === data?.revision.projectId);
  const tab = params.get('tab') ?? 'overview';
  function select(key: string, value: string) {
    const next = new URLSearchParams(params); next.set(key, value); change(next, { replace: true });
  }
  function done(result: Outcome) {
    if (result.relatedId) select('revision', result.relatedId);
  }
  return <Stack gap={2} sx={{ '@media print': { '& .no-print': { display: 'none' } } }}>
    <PageHeader title={data?.revision.businessNumber ? 'Đề xuất ' + data.revision.businessNumber : 'Chi tiết đề xuất'}
      actions={data && <Stack className="no-print" direction="row" flexWrap="wrap" gap={1}>
        <Button variant="outlined" onClick={() => window.print()}>In đề xuất</Button>
        {permits(project, 'report.export') && <ExportButton path={'/proposals/' + id + '/revisions/' + data.revision.id + '/export'}
          name="Chi tiet de xuat.xlsx">Xuất đề xuất</ExportButton>}
      </Stack>}>
      {project && project.code + ' · ' + project.name}
    </PageHeader>
    <Pending loading={history.isPending || Boolean(revision) && detail.isPending} error={history.error ?? detail.error}
      retry={() => { void history.refetch(); if (revision) void detail.refetch(); }}/>
    {data && project && <>
      {data.revision.legacyState && <Alert severity="info">Hồ sơ lịch sử từ Legacy. Xem nội dung và tiến độ đã lưu.</Alert>}
      <Stack direction="row" flexWrap="wrap" alignItems="center" gap={1.25} className="no-print">
        <Pick label="Phiên bản đề xuất" value={revision ?? ''} set={value => select('revision', value)}
          choices={(history.data?.items ?? []).map(row => choice(row.id, 'Phiên bản ' + row.revision + ' · ' + date(row.recordedAt)))}/>
        <Status value={data.state}/>
      </Stack>
      <Tabs className="no-print" value={tab} onChange={(_, value: string) => select('tab', value)} aria-label="Nghiệp vụ đề xuất" variant="scrollable" scrollButtons="auto">
        <Tab value="overview" label="Đề xuất vật tư"/>
        {['evaluation.read', 'evaluation.write'].some(p => permits(project, p)) && <Tab value="quote" label="So sánh nhà cung cấp"/>}
        {['proposal.read', 'tracking.write', 'delivery.confirm', 'receipt.confirm'].some(p => permits(project, p)) && <Tab value="tracking" label="Theo dõi giao nhận"/>}
      </Tabs>
      {tab === 'overview' && <>
        <Section title="Chi tiết vật tư">
          {data.revision.note && <Typography>{data.revision.note}</Typography>}
          <Register title="Chi tiết vật tư" rows={data.lines} rowKey={row => row.id}
            headings={['Nội dung', 'ĐVT', 'Lượng', 'Định mức', 'Lũy kế', 'Ngày cần', 'Lý do']}
            render={row => [row.description, row.unitSnapshot, number(row.requestedQuantity), number(row.normQuantity), number(row.priorQuantity), date(row.requiredOn), row.varianceReason]}/>
        </Section>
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
        {!data.revision.legacyState && (permits(project, 'attachment.read') || permits(project, 'attachment.write')) && <Stack className="no-print">
          <Section title="Chứng từ đề xuất"><Documents key={data.revision.id} project={project.id} targetId={data.revision.id} kind="proposal"/></Section>
        </Stack>}
        {revision === latest && !data.revision.legacyState && <Stack className="no-print"><ProposalActions key={data.revision.id + ':' + data.revision.version} id={id} project={project} data={data} done={done}/></Stack>}
      </>}
      {tab === 'quote' && <Quotations key={data.revision.id} id={id} data={data} project={project} current={revision === latest && !data.revision.legacyState}/>}
      {tab === 'tracking' && <Tracking key={data.revision.id} id={id} data={data} project={project} current={revision === latest && !data.revision.legacyState}/>}
    </>}
  </Stack>;
}
