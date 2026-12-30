import { useEffect, useState } from 'react';
import { Box, Button, Stack, TextField, Typography } from '@mui/material';
import { useSearchParams } from 'react-router-dom';
import { ApprovalHistory, ApprovalTimeline, SheetButton, SourceLink } from './ApprovalDetail';
import { approvalDate, names, projectLabel, waitLabel, workflowLabel, type ApprovalRecord, type ApprovalStep } from './approvalInbox';
import { query, useProcurement, type Page, type Project } from './api';
import { choice, DetailButton, DetailDrawer, Pagination, Pending, Pick, procLink, RecordFacts, Register, Section, Status } from './shared';
import { useKept } from '../ui';
import { useProcurementContext } from './Workspace';

type RoundRecord = Omit<ApprovalRecord, 'roundId' | 'workflow' | 'submittedAt' | 'waitingSince'>;
interface SigningRound {
  id: string; workflow: string; submittedAt: string; closedAt: string | null; author: string | null; mine: boolean;
  signatureProjectId: string | null; status: string; waitingSince: string | null; steps: ApprovalStep[]; record: RoundRecord | null;
}
interface LegacySigningRow {
  evaluationRevisionId: string; proposalId: string; projectId: string; projectName: string; businessNumber: string | null;
  state: string; submittedByName: string | null; submittedAt: string | null; handler: string | null; role: string | null; position: number | null;
  supplierSummary?: string | null;
}
const views = [
  choice('open', 'Đang trình ký'), choice('mine', 'Đến lượt tôi'), choice('done', 'Đã xong 7 ngày'),
  choice('closed', 'Đã hoàn tất'), choice('rejected', 'Đã từ chối'), choice('all', 'Tất cả trạng thái'),
];
const emptyFilters = { search: '', handler: '', fromDate: '', toDate: '' };
const reportPath = '/reports/signing-timeline';

function CompactSteps({ steps }: { steps: ApprovalStep[] }) {
  const completed = steps.filter(step => step.outcome === 'approved').length;
  return <Stack direction="row" gap={.5} flexWrap="wrap" alignItems="center" aria-label={completed + ' trên ' + steps.length + ' bước đã duyệt'}>
    {steps.map(step => <Box key={step.position} component="span" aria-hidden="true" title={step.role ?? 'Bước ' + (step.position + 1)}
      sx={{ display: 'grid', placeItems: 'center', width: 19, height: 19, borderRadius: '50%', fontSize: 11, fontWeight: 700,
        bgcolor: step.outcome === 'approved' ? 'success.light' : step.outcome === 'rejected' ? 'error.light' : step.current ? 'primary.main' : 'action.hover',
        color: step.outcome === 'approved' ? 'success.main' : step.outcome === 'rejected' ? 'error.main' : step.current ? 'primary.contrastText' : 'text.secondary' }}>
      {step.outcome === 'approved' ? '✓' : step.outcome === 'rejected' ? '×' : step.position + 1}
    </Box>)}
    <Typography variant="caption" color="text.secondary">{completed}/{steps.length}</Typography>
  </Stack>;
}

function asRecord(round: SigningRound): ApprovalRecord {
  return { revisionId: '', projectIds: [], proposalId: null, evaluationId: null, ...round.record,
    roundId: round.id, workflow: round.workflow, submittedAt: round.submittedAt, submittedByName: round.author, waitingSince: round.waitingSince };
}

function RoundDrawer({ selected, listEntry, scope, projects, close }: {
  selected: string; listEntry?: SigningRound; scope: Record<string, string | undefined>; projects: Map<string, Project>; close: () => void;
}) {
  const detail = useProcurement<Page<SigningRound>>(reportPath + query({ ...scope, tracking: true, view: 'all', roundId: selected }), true,
    { retryTransient: true });
  const round = detail.data?.items[0];
  const writableStep = useProcurement<{ roundId: string }>('/approvals/' + selected + '/my-step', Boolean(round?.mine && !round.closedAt));
  const task = round && asRecord(round);
  const project = task?.projectIds.find(id => projects.has(id));
  return <DetailDrawer open title={round?.record?.title ?? listEntry?.record?.title ?? 'Chi tiết vòng ký'}
    subtitle={round && workflowLabel(round.workflow)} close={close} wide footer={writableStep.isSuccess &&
      procLink('/procurement/approvals' + query({ round: selected, project: scope.projectId }), 'Đi đến ký duyệt')}>
    <Pending loading={detail.isPending} error={detail.error} retry={() => void detail.refetch()}/>
    {detail.isSuccess && !round && <Typography color="text.secondary">Vòng ký không còn trong phạm vi đang xem.</Typography>}
    {round && task && <>
      <RecordFacts fields={[
        ['Dự án', task.projectIds.flatMap(id => { const item = projects.get(id); return item ? [projectLabel(item)] : []; }).join(' · ') || '—'],
        ...(task.supplierSummary ? [['NCC được chọn', task.supplierSummary] as [string, string]] : []),
        ['Người trình', task.submittedByName], ['Ngày trình', approvalDate(task.submittedAt)],
        ['Trạng thái', <Status value={round.closedAt ? round.status : 'pending'}/>],
      ]}/>
      <Stack direction="row" alignItems="center" gap={1.5}><SourceLink task={task} project={project}/>
        <SheetButton task={{ ...task, status: round.closedAt ? round.status : 'pending' }} steps={round.steps} signatureProject={round.signatureProjectId}
          projects={task.projectIds.flatMap(id => projects.get(id) ?? [])}/></Stack>
      <Section title="Quy trình ký duyệt"><ApprovalTimeline steps={round.steps} closed={Boolean(round.closedAt)}/></Section>
      <Section title="Lịch sử xử lý"><ApprovalHistory task={task} steps={round.steps} signatureProject={round.signatureProjectId ?? undefined}/></Section>
    </>}
  </DetailDrawer>;
}

export default function SigningTimeline() {
  const { project, company, unit, projectType, workspace } = useProcurementContext();
  const [params, setParams] = useSearchParams();
  const [view, setView] = useKept('signing.view', 'open');
  const [workflow, setWorkflow] = useKept('signing.workflow', '');
  const [filters, apply] = useKept('signing.filters', emptyFilters);
  const [draft, setDraft] = useState(filters);
  const [offset, page] = useState(0);
  const [legacyOffset, legacyPage] = useState(0);
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 60_000);
    return () => window.clearInterval(timer);
  }, []);
  const scope = { projectId: project?.id, companyId: company, unitId: unit, projectType };
  const rounds = useProcurement<Page<SigningRound>>(reportPath + query({ ...scope, ...filters, tracking: true, view, workflow, offset }), true,
    { retryTransient: true });
  const showLegacy = view !== 'mine' && (!workflow || workflow === 'evaluation');
  const legacy = useProcurement<Page<LegacySigningRow>>(showLegacy ? reportPath + '/legacy-quotations' + query({ ...scope, ...filters, view, offset: legacyOffset }) : null);
  const projects = new Map(workspace.projects.filter(row => row.grants.length > 0).map(row => [row.id, row]));
  const selected = params.get('round') ?? '';
  const validRound = /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(selected);
  const invalidDates = Boolean(draft.fromDate && draft.toDate && draft.fromDate > draft.toDate);
  function select(round: string) {
    const next = new URLSearchParams(params);
    if (round) next.set('round', round); else next.delete('round');
    setParams(next, { replace: true, preventScrollReset: true });
  }
  return <Section title="Timeline trình ký">
    <Stack component="form" direction={{ xs: 'column', sm: 'row' }} flexWrap="wrap" gap={1} onSubmit={event => {
      event.preventDefault();
      if (!invalidDates) { apply({ ...draft, search: draft.search.trim(), handler: draft.handler.trim() }); page(0); legacyPage(0); }
    }}>
      <TextField label="Tìm mã hồ sơ" type="search" value={draft.search} onChange={e => setDraft({ ...draft, search: e.target.value })}
        slotProps={{ htmlInput: { maxLength: 120 } }}/>
      <Pick label="Loại nghiệp vụ" value={workflow} set={value => { setWorkflow(value); page(0); legacyPage(0); }}
        choices={Object.entries(names).map(([id, name]) => choice(id, name))} all="Tất cả loại nghiệp vụ"/>
      <Pick label="Trạng thái ký" value={view} set={value => { setView(value || 'all'); page(0); legacyPage(0); }} choices={views}/>
      <TextField label="Người hoặc vai trò đang xử lý" value={draft.handler} onChange={e => setDraft({ ...draft, handler: e.target.value })}
        slotProps={{ htmlInput: { maxLength: 120 } }}/>
      <TextField label="Trình từ ngày" type="date" value={draft.fromDate} error={invalidDates}
        onChange={e => setDraft({ ...draft, fromDate: e.target.value })}/>
      <TextField label="Trình đến ngày" type="date" value={draft.toDate} error={invalidDates}
        onChange={e => setDraft({ ...draft, toDate: e.target.value })}/>
      <Button type="submit" variant="outlined" disabled={invalidDates}>Lọc hồ sơ</Button>
      {Object.values(filters).some(Boolean) && <Button onClick={() => { setDraft(emptyFilters); apply(emptyFilters); page(0); legacyPage(0); }}>Xóa bộ lọc</Button>}
    </Stack>
    <Pending loading={rounds.isPending} error={rounds.error} retry={() => void rounds.refetch()}/>
    {rounds.data && <>
      <Register title="Hồ sơ trình ký" sticky compact rows={rounds.data.items} rowKey={row => row.id}
        headings={['Mã hồ sơ', 'NCC được chọn', 'Nghiệp vụ', 'Dự án', 'Người trình', 'Ngày trình', 'Tiến độ', 'Đang xử lý', 'Trạng thái', 'Chờ', '']}
        render={row => {
          const step = row.steps.find(item => item.current);
          return [row.record?.title ?? '—', row.record?.supplierSummary, workflowLabel(row.workflow),
            row.record?.projectIds.flatMap(id => { const item = projects.get(id); return item ? [item.code ?? item.name] : []; }).join(' · ') || '—',
            row.author, approvalDate(row.submittedAt), <CompactSteps steps={row.steps}/>,
            step && [step.name, step.role].filter(Boolean).join(' · '), <Status value={row.closedAt ? row.status : 'pending'}/>,
            waitLabel(asRecord(row), now), <DetailButton onClick={() => select(row.id)}>Xem chi tiết</DetailButton>];
        }}/>
      <Pagination count={rounds.data.count} offset={offset} change={page}/>
    </>}
    {showLegacy && <Pending loading={legacy.isPending} error={legacy.error} retry={() => void legacy.refetch()}/>}
    {Boolean(legacy.data?.count) && legacy.data && <>
      <Register title="Duyệt giá từ Legacy" sticky rows={legacy.data.items} rowKey={row => row.evaluationRevisionId}
        headings={['Mã bảng giá', 'NCC được chọn', 'Dự án', 'Người trình', 'Ngày trình', 'Bước hiện tại', 'Đang xử lý', 'Trạng thái']}
        render={row => [procLink('/procurement/proposals/' + row.proposalId + query({ project: row.projectId, tab: 'quote', view: 'quotes', evaluationRevision: row.evaluationRevisionId }), row.businessNumber ?? 'Xem bảng giá', true),
          row.supplierSummary, row.projectName, row.submittedByName, approvalDate(row.submittedAt), row.position == null ? null : row.position + 1,
          [row.handler, row.role].filter(Boolean).join(' · '), row.state === 'pending' ? 'Chờ đối soát bước ký' : <Status key="status" value={row.state}/>]}/>
      <Pagination count={legacy.data.count} offset={legacyOffset} change={legacyPage}/>
    </>}
    {validRound && <RoundDrawer key={selected} selected={selected} listEntry={rounds.data?.items.find(row => row.id === selected)}
      scope={scope} projects={projects} close={() => select('')}/>}
  </Section>;
}
