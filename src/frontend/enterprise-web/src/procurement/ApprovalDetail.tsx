import { Alert, Box, Button, Chip, Dialog, DialogContent, DialogTitle, Stack, TextField, Typography } from '@mui/material';
import { useIsMutating, useMutation } from '@tanstack/react-query';
import { useId, useState, type ReactNode } from 'react';
import { Documents, SignatureEvidence } from './Documents';
import QuoteSnapshot from './QuoteSnapshot';
import { downloadSheet, hasSheet, type EvaluationDetail } from './approvalPdf';
import { EvidenceField, useEvidence } from './forms';
import { ProposalContactFacts, type ProposalDetail } from './Proposals';
import { ActivityTimeline, Stepper } from '../ui';
import { CommandForm, Pending, ProcurementIcon, RecordFacts, Register, Status, date, money, number, procLink, statusLabel } from './shared';
import { approvalTitle, canonicalWorkflow, legacyQuotationPath, normPaths, projectLabel, supplierLabel, waitLabel, workflowLabel, type ApprovalRecord, type ApprovalStep, type InboxTab, type Task } from './approvalInbox';
import { permits, query, useProcurement, type Page, type Project } from './api';
import { useProcurementContext } from './Workspace';
import { NormDetail } from './NormView';

interface PaymentDetail {
  id: string; requestId: string; revision: number; requestedOn: string | null; businessNumber: string | null; kind: string | null; state: string;
  lines: { id: string; projectId: string; evaluationRevisionId: string; amount: number | null; totalSnapshot: number | null; outstandingSnapshot: number | null }[];
}

interface CodeRequestDetail {
  anchorId: string;
  items: { id: string; proposedCode: string; description: string; unitName: string | null }[];
}


function ApprovalContent({ task }: { task: ApprovalRecord }) {
  const projectId = task.projectIds[0];
  const shown = task.status ?? 'pending';
  if ((task.workflow === 'proposal' || task.workflow === 'legacy_proposal') && task.proposalId)
    return <ProposalApprovalContent shown={shown} proposalId={task.proposalId} revisionId={task.revisionId}/>;
  if (canonicalWorkflow(task.workflow) === 'evaluation')
    return <EvaluationApprovalContent shown={shown} revisionId={task.revisionId} proposalId={task.proposalId}/>;
  if (task.workflow === 'payment')
    return <PaymentApprovalContent shown={shown} revisionId={task.revisionId}/>;
  if (task.workflow === 'catalog' && projectId)
    return <CatalogApprovalContent projectId={projectId} revisionId={task.revisionId}/>;
  if (normPaths[task.workflow] && projectId)
    return <NormApprovalContent projectId={projectId} revisionId={task.revisionId}/>;
  return <Alert severity="info" variant="outlined">Nội dung chi tiết của loại hồ sơ này chưa có trong trung tâm ký duyệt.</Alert>;
}

/** The version's own state, only when it says something the record's heading does not. */
const versionState = (state: string, shown: string): [string, ReactNode][] => state === shown || state === 'pending' ? []
  : [['Trạng thái phiên bản', <Status key="state" value={state}/>]];

function ProposalApprovalContent({ proposalId, revisionId, shown }: { proposalId: string; revisionId: string; shown: string }) {
  const detail = useProcurement<ProposalDetail>('/proposals/' + proposalId + '/revisions/' + revisionId);
  const data = detail.data;
  return <Stack gap={1.5}>
    <Pending loading={detail.isPending} error={detail.error} retry={() => void detail.refetch()}/>
    {data && <>
      <RecordFacts fields={[
        ['Phiên bản', data.revision.revision],
        ...versionState(data.state, shown),
        ...(data.revision.urgent ? [['Mức độ', <Chip key="urgent" size="small" color="error" label="Gấp"/>] as [string, ReactNode]] : []),
        ['Ngày đề xuất', date(data.revision.businessDate)],
        ['Số dòng vật tư', number(data.lines.length)],
        ...(data.revision.note ? [['Ghi chú', data.revision.note] as [string, string]] : []),
      ]}/>
      <ProposalContactFacts engineerName={data.revision.engineerName} engineerPhone={data.revision.engineerPhone}
        deliveryAddress={data.revision.deliveryAddress}/>
      <Register compact sticky sortable title="Nội dung vật tư đề xuất" rows={data.lines} rowKey={row => row.id}
        headings={['Mã VT', 'Nội dung', 'ĐVT', 'Số lượng', 'Định mức', 'Lũy kế trước', 'Vượt ĐM', 'Ngày cần', 'Lý do']}
        render={row => [row.code, row.description, row.unitSnapshot, number(row.requestedQuantity), number(row.normQuantity), number(row.priorQuantity),
          row.normQuantity == null || row.priorQuantity == null ? '—' : row.normQuantity === 0 ? 'Ngoài ĐM' :
            number(Math.max(0, row.requestedQuantity + row.priorQuantity - row.normQuantity)
              - Math.max(0, row.priorQuantity - row.normQuantity)),
          date(row.requiredOn), row.varianceReason]}/>
    </>}
  </Stack>;
}

function EvaluationApprovalContent({ revisionId, proposalId, shown }: { revisionId: string; proposalId?: string | null; shown: string }) {
  const detail = useProcurement<EvaluationDetail>('/evaluation-revisions/' + revisionId + '/comparison');
  const data = detail.data;
  const proposal = useProcurement<ProposalDetail>(proposalId && data?.revision.proposalRevisionId
    ? '/proposals/' + proposalId + '/revisions/' + data.revision.proposalRevisionId : null);
  return <Stack gap={1.5}>
    <Pending loading={detail.isPending} error={detail.error} retry={() => void detail.refetch()}/>
    {data && <>
      <RecordFacts fields={[
        ...(data.revision.title ? [['Tên bảng giá', data.revision.title] as [string, ReactNode]] : []),
        ['Đề xuất', data.proposal?.businessNumber ?? '—'],
        ['Phiên bản', data.revision.revision],
        ...versionState(data.state, shown),
      ]}/>
      {data.proposal && <ProposalContactFacts engineerName={data.proposal.engineerName} engineerPhone={data.proposal.engineerPhone}
        deliveryAddress={data.proposal.deliveryAddress}/>}
      {data.revision.note && <Typography variant="body2" sx={{ whiteSpace: 'pre-wrap' }}>{data.revision.note}</Typography>}
      <QuoteSnapshot quotes={data.quotes} lines={data.lines} proposalId={proposalId} revisionId={data.revision.proposalRevisionId}
        proposal={proposal.data}/>
      {data.fees.length > 0 && <Register title="Chi phí đi kèm" rows={data.fees} rowKey={row => row.id}
        headings={['Nội dung', 'NCC', 'SL', 'Đơn giá', 'VAT %']}
        render={row => [row.description, data.quotes.find(quote => quote.id === row.quoteId)?.supplierSnapshot,
          number(row.quantity), money(row.unitPrice), number(row.taxRate)]}/>}
    </>}
  </Stack>;
}

function PaymentApprovalContent({ revisionId, shown }: { revisionId: string; shown: string }) {
  const detail = useProcurement<PaymentDetail>('/payment-revisions/' + revisionId);
  const data = detail.data;
  const kindLabel = data?.kind === 'advance' || data?.kind === 'tam-ung' ? 'Tạm ứng' : data?.kind === 'settlement' ? 'Thanh toán / quyết toán' : data?.kind === 'thanh-toan' ? 'Thanh toán' : data?.kind ?? '—';
  const total = data?.lines.every(row => row.amount != null) ? data.lines.reduce((sum, row) => sum + (row.amount ?? 0), 0) : null;
  return <Stack gap={1.5}>
    <Pending loading={detail.isPending} error={detail.error} retry={() => void detail.refetch()}/>
    {data && <>
      <RecordFacts fields={[
        ['Loại phiếu', kindLabel],
        ['Phiên bản', data.revision],
        ...versionState(data.state, shown),
        ['Ngày đề nghị', date(data.requestedOn)],
        ['Số khoản', number(data.lines.length)],
        ['Tổng đề nghị', total != null ? money(total) : 'Theo quyền xem giá'],
      ]}/>
      <Register title="Các khoản thanh toán" rows={data.lines} rowKey={row => row.id}
        headings={['Số tiền đề nghị', 'Tổng giá trị', 'Còn lại trước chi']}
        render={row => [row.amount != null ? money(row.amount) : '—',
          row.totalSnapshot != null ? money(row.totalSnapshot) : '—',
          row.outstandingSnapshot != null ? money(row.outstandingSnapshot) : '—']}/>

    </>}
  </Stack>;
}

function CatalogApprovalContent({ projectId, revisionId }: { projectId: string; revisionId: string }) {
  const detail = useProcurement<CodeRequestDetail>('/projects/' + projectId + '/code-requests/' + revisionId);
  return <Stack gap={1.5}>
    <Pending loading={detail.isPending} error={detail.error} retry={() => void detail.refetch()}/>
    {detail.data && <Register title="Danh sách mã vật tư đề xuất cấp" rows={detail.data.items} rowKey={row => row.id}
      headings={['Mã đề xuất', 'Tên / mô tả vật tư', 'Đơn vị tính']}
      render={row => [row.proposedCode, row.description, row.unitName]}/>}
  </Stack>;
}

function NormApprovalContent({ projectId, revisionId }: { projectId: string; revisionId: string }) {
  const { projects } = useProcurementContext();
  const project = projects.find(row => row.id === projectId);
  return project ? <NormDetail project={project} revision={revisionId} embedded="approval"/> : <Alert severity="info">Dự án không còn trong phạm vi của bạn.</Alert>;
}

const timestamp = new Intl.DateTimeFormat('vi-VN', {
  dateStyle: 'short', timeStyle: 'short', timeZone: 'Asia/Ho_Chi_Minh',
});
const time = (value: string | null) => value ? timestamp.format(new Date(value)) : '—';

function DetailSection({ title, children }: { title: string; children: ReactNode }) {
  const id = useId();
  return <Stack component="section" aria-labelledby={id} gap={1.25} sx={{ minWidth: 0 }}>
    <Typography id={id} component="h3" variant="subtitle1" fontWeight={750}>{title}</Typography>
    {children}
  </Stack>;
}

export function SourceLink({ task, project }: { task: ApprovalRecord; project?: string }) {
  const quotation = canonicalWorkflow(task.workflow) === 'evaluation';
  if (task.proposalId) return procLink('/procurement/proposals/' + task.proposalId + query({
    project, tab: quotation ? 'quote' : 'overview',
    revision: quotation ? undefined : task.revisionId,
    evaluation: quotation ? task.evaluationId : undefined, evaluationRevision: quotation ? task.revisionId : undefined,
  }), 'Mở hồ sơ gốc');
  if (task.workflow === 'payment') return procLink('/procurement/payments' + query({ project, request: task.revisionId }), 'Mở hồ sơ gốc');
  if (task.workflow === 'catalog' || normPaths[task.workflow])
    return procLink('/procurement/projects' + query({ project, tab: task.workflow === 'catalog' ? 'catalog' : 'norm' }), 'Mở hồ sơ gốc');
  return null;
}

function ApprovalAttachments({ task, projects }: { task: ApprovalRecord; projects: Project[] }) {
  const project = projects[0];
  const kind = canonicalWorkflow(task.workflow) === 'evaluation' ? 'quotation' : task.workflow === 'payment' ? 'payment'
    : task.workflow === 'proposal' || task.workflow === 'legacy_proposal' ? 'proposal' : null;
  if (!kind) return <Typography variant="body2" color="text.secondary">Loại hồ sơ này chưa có mục chứng từ riêng.</Typography>;
  if (!project || !permits(project, 'attachment.read') || kind === 'payment' && projects.some(row => !permits(row, 'attachment.read', true)))
    return <Typography variant="body2" color="text.secondary">Chứng từ được hiển thị theo quyền xem của bạn.</Typography>;
  return <Documents project={project.id} targetId={task.revisionId} kind={kind} readOnly/>;
}

export function ApprovalTimeline({ steps, closed }: { steps: ApprovalStep[]; closed: boolean }) {
  return steps.length ? <Stepper steps={steps.map(step => ({
    key: step.position, title: step.role ?? 'Bước ' + (step.position + 1), detail: step.name,
    state: step.outcome === 'approved' ? 'done' : step.outcome === 'rejected' ? 'rejected' : step.current ? 'current' : 'waiting',
    status: <Status value={step.outcome ?? (step.current ? 'Đến lượt ký' : closed ? 'Chưa ký' : 'Chờ đến lượt')}/>,
  }))}/> : <Typography variant="body2" color="text.secondary">Chưa có bước ký được ghi nhận.</Typography>;
}

export function ApprovalHistory({ task, steps, signatureProject }: { task: ApprovalRecord; steps: ApprovalStep[]; signatureProject?: string }) {
  const decisions = steps.filter(step => step.outcome)
    .sort((a, b) => (a.at ? Date.parse(a.at) : Infinity) - (b.at ? Date.parse(b.at) : Infinity) || a.position - b.position);
  return <Stack gap={1}>
    <ActivityTimeline label="Các lần xử lý" items={[
      { key: 'submitted', title: 'Trình ký', time: time(task.submittedAt), actor: task.submittedByName, tone: 'info' },
      ...decisions.map(step => ({
        key: step.position, title: statusLabel(step.outcome), time: step.at ? time(step.at) : undefined,
        actor: [step.name, step.role].filter(Boolean).join(' · ') || 'Bước ' + (step.position + 1), note: step.reason,
        tone: step.outcome === 'approved' ? 'success' as const : step.outcome === 'rejected' ? 'danger' as const : 'neutral' as const,
      })),
    ]}/>
    {!decisions.length && <Typography variant="body2" color="text.secondary">Chưa có quyết định nào trong vòng ký này.</Typography>}
    {signatureProject && <Box component="details">
      <Typography component="summary" variant="body2" sx={{ cursor: 'pointer', color: 'primary.main' }}>Chữ ký đã ghi nhận</Typography>
      <Box sx={{ mt: 1 }}><SignatureEvidence project={signatureProject} round={task.roundId} showEmpty/></Box>
    </Box>}
  </Stack>;
}

/** Saves the signed sheet, for the payment file. */
export function SheetButton({ task, steps, projects, signatureProject }: { task: ApprovalRecord; steps?: ApprovalStep[]; projects: Project[]; signatureProject?: string | null }) {
  const saving = useMutation({ mutationFn: () => downloadSheet(task, steps!, projects, signatureProject ?? undefined) });
  if (!hasSheet(task)) return null;
  return <Stack alignItems="flex-end">
    <Button size="small" variant="outlined" disabled={!steps || saving.isPending} onClick={() => saving.mutate()} startIcon={<ProcurementIcon path="M12 4v11m-5-5 5 5 5-5M5 20h14"/>}>
      {saving.isPending ? 'Đang tạo phiếu…' : 'Tải phiếu PDF'}</Button>
    {saving.isError && <Typography variant="caption" color="error" role="alert">Chưa tạo được phiếu. Hãy thử lại.</Typography>}
  </Stack>;
}

function decisionPath(task: Task) {
  const target = '/rounds/' + task.roundId + '/steps/' + task.stepId + '/decision';
  const project = task.projectIds[0];
  if (task.workflow === 'proposal' && task.proposalId) return '/proposals/' + task.proposalId + target;
  if (task.workflow === 'evaluation' && task.proposalId && task.evaluationId)
    return '/proposals/' + task.proposalId + '/evaluations/' + task.evaluationId + target;
  if (task.workflow === 'payment') return '/payment-revisions/' + task.revisionId + target;
  const path = task.workflow === 'catalog' ? 'code-requests' : normPaths[task.workflow];
  return project && path ? '/projects/' + project + '/' + path + '/' + task.revisionId + target : '';
}

function DecisionDialog({ task, path, approve, close, onSigned }: {
  task: Task; path: string; approve: boolean; close: () => void; onSigned: (approve: boolean) => void;
}) {
  const id = useId();
  const [selected, setSignature] = useState('');
  const [reason, setReason] = useState('');
  const saving = useIsMutating({ mutationKey: ['procurement', 'command'] }) > 0;
  const project = task.projectIds[0];
  const evidence = useEvidence(project, 'signature', approve);
  const signatureId = evidence.isSuccess
    ? (evidence.data.find(row => row.id === selected)?.id ?? (evidence.data.length === 1 ? evidence.data[0].id : '')) : '';
  const label = approve ? 'Xác nhận ký duyệt hồ sơ' : 'Xác nhận gửi từ chối';
  const decision = { expectedVersion: task.version, approve, signatureId: approve ? signatureId : null, reason: reason.trim() };
  return <Dialog open fullWidth maxWidth="xs" onClose={saving ? undefined : close} aria-labelledby={id}>
    <DialogTitle id={id}>{approve ? 'Ký duyệt hồ sơ' : 'Từ chối hồ sơ'}</DialogTitle>
    <DialogContent dividers>
      <Stack gap={2}>
        <Typography variant="body2" fontWeight={700}>{[approvalTitle(task), workflowLabel(task.workflow), supplierLabel(task)].filter(Boolean).join(' · ')}</Typography>
        <CommandForm label={label} disabled={approve ? !signatureId : !reason.trim()}
          request={() => ({ path, body: task.workflow === 'proposal' || task.workflow === 'evaluation'
            ? { revisionId: task.revisionId, decision } : decision })}
          onDone={() => onSigned(approve)}>
          {approve && <EvidenceField project={project} kind="signature" label="Chữ ký của tôi" value={signatureId} set={setSignature}
            compact disabled={saving}/>}
          <TextField autoFocus={!approve} multiline minRows={2} maxRows={5} size="small" label={approve ? 'Ý kiến duyệt' : 'Lý do từ chối'}
            value={reason} onChange={e => setReason(e.target.value)} required={!approve} disabled={saving} slotProps={{ htmlInput: { maxLength: 1200 } }}/>
        </CommandForm>
        <Button type="button" onClick={close} disabled={saving} sx={{ alignSelf: 'flex-start' }}>Hủy</Button>
      </Stack>
    </DialogContent>
  </Dialog>;
}

export default function ApprovalDetail({ task, tab, projects, now, close, onSigned, titleRef }: {
  task: ApprovalRecord; tab: InboxTab; projects: Project[]; now: number; close: () => void;
  onSigned: (approve: boolean) => void; titleRef: React.Ref<HTMLHeadingElement>;
}) {
  const [mode, setMode] = useState<'approve' | 'reject' | null>(null);
  const saving = useIsMutating({ mutationKey: ['procurement', 'command'] }) > 0;
  const isPendingTab = tab === 'pending';
  const current = useProcurement<Task>(isPendingTab ? '/approvals/' + task.roundId + '/my-step' : null);
  const history = useProcurement<Page<{ steps: ApprovalStep[]; closedAt: string | null; signatureProjectId: string | null }>>(
    isPendingTab ? null : task.workflow === 'legacy_evaluation' ? legacyQuotationPath + query({ view: 'all', inbox: true, revisionId: task.revisionId })
      : '/reports/signing-timeline' + query({ view: tab, roundId: task.roundId }));
  const detail = isPendingTab ? current : history;
  const match = history.data?.items[0];
  const steps = isPendingTab ? current.data?.timeline : match?.steps;
  const signable = current.isSuccess ? current.data : undefined;
  const path = signable ? decisionPath(signable) : '';
  const role = signable?.roleSnapshot ?? (signable ? 'Bước ' + (signable.position + 1) : undefined);
  const signatureProject = isPendingTab ? projects.find(project => permits(project, 'signature.read', true))?.id : match?.signatureProjectId;

  return <>
    <Stack component="header" gap={.5} sx={{ flexShrink: 0, px: { xs: 1.5, sm: 2 }, py: 1.25, borderBottom: 1, borderColor: 'divider' }}>
      <Button size="small" onClick={close} disabled={saving} startIcon={<ProcurementIcon path="M19 12H5m7 7-7-7 7-7"/>}
        sx={{ display: { lg: 'none' }, alignSelf: 'flex-start' }}>Danh sách hồ sơ</Button>
      <Stack direction="row" alignItems="center" columnGap={1.25} rowGap={.5} flexWrap="wrap">
        <Typography id="approval-detail-title" component="h2" variant="h6" fontWeight={750} tabIndex={-1} ref={titleRef}
          sx={{ minWidth: 0, overflowWrap: 'anywhere' }}>{approvalTitle(task)}</Typography>
        <Status value={task.status ?? 'Đến lượt ký'}/>
        <Typography variant="body2" color="text.secondary">{workflowLabel(task.workflow)}</Typography>
        <Stack direction="row" alignItems="center" gap={1.5} sx={{ ml: { sm: 'auto' } }}><SourceLink task={task} project={projects[0]?.id}/>
          <SheetButton task={task} steps={steps ?? undefined} projects={projects} signatureProject={signatureProject}/></Stack>
      </Stack>
      {supplierLabel(task) && <Typography variant="body1" fontWeight={700} color={task.supplierSummary ? 'primary.main' : 'text.secondary'}>{[supplierLabel(task), task.subject].filter(Boolean).join(' · ')}</Typography>}
    </Stack>
    <Box sx={{ minHeight: 0, minWidth: 0, flex: 1, containerType: 'inline-size', overflowY: { lg: 'auto' }, overscrollBehaviorY: { lg: 'contain' }, overflowWrap: 'anywhere' }}>
      {/* A wide pane keeps the process beside the content; a narrow one puts it after the documents. */}
      <Box sx={{ display: 'grid', gridTemplateColumns: 'minmax(0, 1fr)', columnGap: 2.5, rowGap: 2.5, px: { xs: 1.5, sm: 2 }, py: 1.75, alignItems: 'start',
        '@container (min-width: 920px)': { gridTemplateColumns: 'minmax(0, 1fr) 280px', '& > [data-rail]': { pl: 2.5, borderLeft: 1, borderColor: 'divider' } } }}>
        <Stack gap={2.25} sx={{ minWidth: 0 }}>
          <DetailSection title="Thông tin tổng quan">
            <RecordFacts fields={[
              ['Dự án', projects.map(projectLabel).join(' · ') || '—'],
              ['Công ty', [...new Set(projects.map(row => row.company).filter(Boolean))].join(' · ') || '—'],
              ...(canonicalWorkflow(task.workflow) === 'evaluation' || task.supplierSummary ? [['NCC được chọn', task.supplierSummary ?? 'Chưa chọn'] as [string, string]] : []),
              ['Giá trị', money(task.totalAmount)],
              ['Người trình', task.submittedByName],
              ['Ngày trình', time(task.submittedAt)],
              ...(task.waitingSince ? [['Thời gian chờ', waitLabel(task, now)] as [string, string]] : []),
            ]}/>
          </DetailSection>
          <DetailSection title="Nội dung nghiệp vụ"><ApprovalContent task={task}/></DetailSection>
          <DetailSection title="Chứng từ đính kèm"><ApprovalAttachments task={task} projects={projects}/></DetailSection>
        </Stack>
        <Stack data-rail gap={2.25} sx={{ minWidth: 0 }}>
          <DetailSection title="Quy trình ký duyệt">
            <Pending loading={detail.isPending} error={detail.error} retry={() => void detail.refetch()}/>
            {steps && <ApprovalTimeline steps={steps} closed={task.status === 'revoked' || Boolean(match?.closedAt)}/>}
            {!isPendingTab && history.isSuccess && !match && <Alert severity="info">Vòng ký này không còn trong phạm vi hiện tại.</Alert>}
          </DetailSection>
          {steps && <DetailSection title="Lịch sử xử lý"><ApprovalHistory task={task} steps={steps} signatureProject={signatureProject ?? undefined}/></DetailSection>}
        </Stack>
      </Box>
    </Box>
    {signable && path && <Stack component="footer" className="no-print" direction="row" flexWrap="wrap" justifyContent="space-between" alignItems="center" gap={1}
      sx={{ position: 'sticky', bottom: 0, zIndex: 2, px: { xs: 1.5, sm: 2 }, py: 1, bgcolor: 'background.paper', borderTop: 1, borderColor: 'divider' }}>
      {role && <Typography variant="body2" color="text.secondary" sx={{ overflowWrap: 'anywhere' }}>{role}</Typography>}
      <Stack direction="row" gap={1} sx={{ ml: 'auto' }}>
        <Button variant="outlined" color="error" disabled={!path || saving || current.isFetching} onClick={() => setMode('reject')}>Từ chối</Button>
        <Button variant="contained" disabled={!path || saving || current.isFetching} onClick={() => setMode('approve')}>Ký duyệt</Button>
      </Stack>
    </Stack>}
    {mode && signable && path && <DecisionDialog task={signable} path={path} approve={mode === 'approve'}
      close={() => setMode(null)} onSigned={approve => { setMode(null); onSigned(approve); }}/>}
  </>;
}
