import { Alert, Box, Button, Chip, Dialog, DialogContent, DialogTitle, Stack, TextField, Typography } from '@mui/material';
import { useIsMutating } from '@tanstack/react-query';
import { useId, useState, type ReactNode } from 'react';
import { Documents, SignatureEvidence } from './Documents';
import { EvidenceField, useEvidence } from './forms';
import { ProposalContactFacts, type ProposalDetail } from './Proposals';
import { CommandForm, Pending, ProcurementIcon, RecordFacts, Register, Status, date, money, number, procLink } from './shared';
import { approvalTitle, canonicalWorkflow, legacyQuotationPath, normPaths, projectLabel, waitLabel, workflowLabel, type ApprovalRecord, type ApprovalStep, type InboxTab, type Task } from './approvalInbox';
import { permits, query, useProcurement, type Page, type Project } from './api';

interface EvaluationDetail {
  businessNumber: string | null;
  revision: { id: string; proposalRevisionId: string; revision: number; recordedAt: string | null };
  proposal: { businessNumber: string | null; engineerName: string | null; engineerPhone: string | null; deliveryAddress: string | null; note: string | null } | null;
  quotes: { id: string; supplierId: string | null; supplierSnapshot: string; selected: boolean; termsSnapshot: string | null;
    shipping: number | null; shippingTaxRate: number | null; subtotal: number | null; tax: number | null; total: number | null }[];
  lines: { quoteId: string; proposalLineId: string; description: string; unitSnapshot: string | null; quantity: number | null;
    unitPrice: number | null; taxRate: number | null; quantityChangeReason: string | null }[];
  fees: { id: string; quoteId: string; description: string; unit: string | null; quantity: number; unitPrice: number | null; taxRate: number; sourceRow: number | null }[];
  state: string;
}

interface PaymentDetail {
  id: string; requestId: string; revision: number; requestedOn: string | null; businessNumber: string | null; kind: string | null; state: string;
  lines: { id: string; projectId: string; evaluationRevisionId: string; amount: number | null; totalSnapshot: number | null; outstandingSnapshot: number | null }[];
}

interface CodeRequestDetail {
  anchorId: string;
  items: { id: string; proposedCode: string; description: string; unitName: string | null }[];
}

interface NormDetail {
  revision: { id: string; revision: number; sourceNumber: string | null };
  lines: { id: string; materialCode: string; unitSnapshot: string | null; quantity: number | null; referencePrice: number | null }[];
}

function ApprovalContent({ task }: { task: ApprovalRecord }) {
  const projectId = task.projectIds[0];
  if ((task.workflow === 'proposal' || task.workflow === 'legacy_proposal') && task.proposalId)
    return <ProposalApprovalContent proposalId={task.proposalId} revisionId={task.revisionId}/>;
  if (canonicalWorkflow(task.workflow) === 'evaluation')
    return <EvaluationApprovalContent revisionId={task.revisionId}/>;
  if (task.workflow === 'payment')
    return <PaymentApprovalContent revisionId={task.revisionId}/>;
  if (task.workflow === 'catalog' && projectId)
    return <CatalogApprovalContent projectId={projectId} revisionId={task.revisionId}/>;
  if (normPaths[task.workflow] && projectId)
    return <NormApprovalContent projectId={projectId} revisionId={task.revisionId}/>;
  return <Alert severity="info" variant="outlined">Nội dung chi tiết của loại hồ sơ này chưa có trong trung tâm ký duyệt.</Alert>;
}

function ProposalApprovalContent({ proposalId, revisionId }: { proposalId: string; revisionId: string }) {
  const detail = useProcurement<ProposalDetail>('/proposals/' + proposalId + '/revisions/' + revisionId);
  const data = detail.data;
  return <Stack gap={1.5}>
    <Pending loading={detail.isPending} error={detail.error} retry={() => void detail.refetch()}/>
    {data && <>
      <Stack direction="row" flexWrap="wrap" gap={1} alignItems="center">
        <Typography variant="subtitle2" fontWeight={700}>{data.revision.businessNumber ?? 'Đề xuất vật tư'} · Phiên bản {data.revision.revision}</Typography>
        <Status value={data.state}/>
        {data.revision.urgent && <Chip size="small" color="error" label="Gấp"/>}
      </Stack>
      <RecordFacts fields={[
        ['Ngày đề xuất', date(data.revision.businessDate)],
        ['Số dòng vật tư', number(data.lines.length)],
        ...(data.revision.note ? [['Ghi chú', data.revision.note] as [string, string]] : []),
      ]}/>
      <ProposalContactFacts engineerName={data.revision.engineerName} engineerPhone={data.revision.engineerPhone}
        deliveryAddress={data.revision.deliveryAddress}/>
      <Register sticky title="Nội dung vật tư đề xuất" rows={data.lines} rowKey={row => row.id}
        headings={['Mã VT', 'Nội dung', 'ĐVT', 'Số lượng', 'Định mức', 'Lũy kế trước', 'Vượt ĐM', 'Ngày cần', 'Lý do']}
        render={row => [row.code, row.description, row.unitSnapshot, number(row.requestedQuantity), number(row.normQuantity), number(row.priorQuantity),
          row.normQuantity == null || row.priorQuantity == null ? '—' : row.normQuantity === 0 ? 'Ngoài ĐM' :
            number(Math.max(0, row.requestedQuantity + row.priorQuantity - row.normQuantity)
              - Math.max(0, row.priorQuantity - row.normQuantity)),
          date(row.requiredOn), row.varianceReason]}/>


    </>}
  </Stack>;
}

function EvaluationApprovalContent({ revisionId }: { revisionId: string }) {
  const detail = useProcurement<EvaluationDetail>('/evaluation-revisions/' + revisionId + '/comparison');
  const data = detail.data;
  const lineRows = data ? [...new Map(data.lines.map(line => [line.proposalLineId, line])).values()] : [];
  const priceMap = new Map((data?.lines ?? []).map(line => [line.proposalLineId + ':' + line.quoteId, line]));
  return <Stack gap={1.5}>
    <Pending loading={detail.isPending} error={detail.error} retry={() => void detail.refetch()}/>
    {data && <>
      <Stack direction="row" flexWrap="wrap" gap={1} alignItems="center">
        <Typography variant="subtitle2" fontWeight={700}>
          {data.businessNumber ?? 'Bảng duyệt giá'}{data.proposal?.businessNumber ? ' · ' + data.proposal.businessNumber : ''} · Phiên bản {data.revision.revision}
        </Typography>
        <Status value={data.state}/>
      </Stack>
      {data.proposal && <ProposalContactFacts engineerName={data.proposal.engineerName} engineerPhone={data.proposal.engineerPhone}
        deliveryAddress={data.proposal.deliveryAddress}/>}
      <Register sticky title="So sánh nhà cung cấp" rows={data.quotes} rowKey={row => row.id}
        headings={['Nhà cung cấp', 'Lựa chọn', 'Vận chuyển', 'Trước thuế', 'VAT', 'Sau thuế', 'Điều khoản']}
        render={row => [row.supplierSnapshot, row.selected ? <Chip key="sel" size="small" color="success" label="Được chọn"/> : '—',
          money(row.shipping), money(row.subtotal), money(row.tax), money(row.total), row.termsSnapshot]}/>
      {lineRows.length > 0 && <Register sticky title="Đơn giá từng dòng vật tư" rows={lineRows} rowKey={row => row.proposalLineId}
        headings={['Vật tư', 'ĐVT', ...data.quotes.map(quote => quote.supplierSnapshot + (quote.selected ? ' · Chọn' : ''))]}
        render={row => [row.description, row.unitSnapshot, ...data.quotes.map(quote => {
          const cell = priceMap.get(row.proposalLineId + ':' + quote.id);
          return cell ? <Box sx={{ minWidth: 112 }}>
            <Typography variant="body2" fontWeight={700}>{money(cell.unitPrice)}</Typography>
            <Typography variant="caption">{number(cell.quantity)} · VAT {number(cell.taxRate)}%</Typography>
            {cell.quantityChangeReason && <Typography variant="caption" display="block">{cell.quantityChangeReason}</Typography>}
          </Box> : '—';
        })]}/>}
      {data.fees.length > 0 && <Register title="Chi phí đi kèm" rows={data.fees} rowKey={row => row.id}
        headings={['Nội dung', 'NCC', 'SL', 'Đơn giá', 'VAT %']}
        render={row => [row.description, data.quotes.find(quote => quote.id === row.quoteId)?.supplierSnapshot,
          number(row.quantity), money(row.unitPrice), number(row.taxRate)]}/>}

    </>}
  </Stack>;
}

function PaymentApprovalContent({ revisionId }: { revisionId: string }) {
  const detail = useProcurement<PaymentDetail>('/payment-revisions/' + revisionId);
  const data = detail.data;
  const kindLabel = data?.kind === 'advance' ? 'Tạm ứng' : data?.kind === 'settlement' ? 'Thanh toán / quyết toán' : data?.kind ?? '—';
  const total = data?.lines.every(row => row.amount != null) ? data.lines.reduce((sum, row) => sum + (row.amount ?? 0), 0) : null;
  return <Stack gap={1.5}>
    <Pending loading={detail.isPending} error={detail.error} retry={() => void detail.refetch()}/>
    {data && <>
      <Stack direction="row" flexWrap="wrap" gap={1} alignItems="center">
        <Typography variant="subtitle2" fontWeight={700}>{data.businessNumber ?? 'Đề nghị thanh toán'} · Phiên bản {data.revision}</Typography>
        <Status value={data.state}/>
      </Stack>
      <RecordFacts fields={[
        ['Loại phiếu', kindLabel],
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
  const detail = useProcurement<NormDetail>('/projects/' + projectId + '/norms/' + revisionId);
  return <Stack gap={1.5}>
    <Pending loading={detail.isPending} error={detail.error} retry={() => void detail.refetch()}/>
    {detail.data && <>
      <RecordFacts fields={[
        ['Phiên bản định mức', 'v' + detail.data.revision.revision],
        ['Số chứng từ gốc', detail.data.revision.sourceNumber ?? '—'],
        ['Số dòng vật tư', number(detail.data.lines.length)],
      ]}/>
      <Register sticky title="Chi tiết dòng định mức" rows={detail.data.lines} rowKey={row => row.id}
        headings={['Mã vật tư', 'ĐVT', 'Số lượng', 'Đơn giá tham chiếu']}
        render={row => [row.materialCode, row.unitSnapshot, number(row.quantity), row.referencePrice != null ? money(row.referencePrice) : '—']}/>
    </>}
  </Stack>;
}

const timestamp = new Intl.DateTimeFormat('vi-VN', {
  dateStyle: 'short', timeStyle: 'short', timeZone: 'Asia/Ho_Chi_Minh',
});
const time = (value: string | null) => value ? timestamp.format(new Date(value)) : '—';

function DetailSection({ title, children }: { title: string; children: ReactNode }) {
  const id = useId();
  return <Stack component="section" aria-labelledby={id} gap={1.5} sx={{ minWidth: 0 }}>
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
  return steps.length ? <Box component="ol" sx={{ mt: 0, mb: 0, pl: 0, listStyle: 'none' }}>
    {steps.map(step => <Stack component="li" key={step.position} direction="row" gap={1.25}
      aria-current={step.current ? 'step' : undefined} sx={{ position: 'relative', pb: 1.5,
        '&:not(:last-child)::before': { content: '""', position: 'absolute', top: 24, bottom: 0, left: 11, borderLeft: 1, borderColor: 'divider' } }}>
      <Box component="span" aria-hidden="true" sx={{ display: 'grid', placeItems: 'center', borderRadius: '50%', flex: '0 0 24px', height: 24,
        bgcolor: step.current ? 'primary.main' : 'action.selected', color: step.current ? 'primary.contrastText' : 'text.primary',
        fontSize: 12, fontWeight: 700 }}>{step.position + 1}</Box>
      <Stack gap={.25} sx={{ flex: 1, minWidth: 0, overflowWrap: 'anywhere' }}>
        <Stack direction="row" gap={.75} flexWrap="wrap" alignItems="center">
          <Typography variant="body2" fontWeight={700}>{step.role ?? 'Bước ' + (step.position + 1)}</Typography>
          <Status value={step.outcome ?? (step.current ? 'Đến lượt ký' : closed ? 'Chưa ký' : 'Chờ đến lượt')}/>
        </Stack>
        {step.name && <Typography variant="body2" color="text.secondary">{step.name}</Typography>}
      </Stack>
    </Stack>)}
  </Box> : <Typography variant="body2" color="text.secondary">Chưa có bước ký được ghi nhận.</Typography>;
}

export function ApprovalHistory({ task, steps, signatureProject }: { task: ApprovalRecord; steps: ApprovalStep[]; signatureProject?: string }) {
  const decisions = steps.filter(step => step.outcome)
    .sort((a, b) => (a.at ? Date.parse(a.at) : Infinity) - (b.at ? Date.parse(b.at) : Infinity) || a.position - b.position);
  return <Stack gap={1}>
    <Typography variant="body2" color="text.secondary">
      Trình ký {time(task.submittedAt)}{task.submittedByName ? ' · ' + task.submittedByName : ''}
    </Typography>
    {decisions.map(step => <Stack key={step.position} sx={{ px: 1.25, py: .75, borderLeft: 2, borderColor: 'divider', overflowWrap: 'anywhere' }} gap={.5}>
      <Stack direction="row" flexWrap="wrap" gap={.75} alignItems="center">
        <Status value={step.outcome}/>
        <Typography variant="body2" fontWeight={700}>{step.name ?? step.role ?? 'Bước ' + (step.position + 1)}</Typography>
        {step.at && <Typography variant="caption" color="text.secondary">{time(step.at)}</Typography>}
      </Stack>
      {step.reason && <Typography variant="body2" sx={{ whiteSpace: 'pre-wrap' }}>{step.reason}</Typography>}
    </Stack>)}
    {!decisions.length && <Typography variant="body2" color="text.secondary">Chưa có quyết định nào trong vòng ký này.</Typography>}
    {signatureProject && <Box component="details">
      <Typography component="summary" variant="body2" sx={{ cursor: 'pointer', color: 'primary.main' }}>Chữ ký đã ghi nhận</Typography>
      <Box sx={{ mt: 1 }}><SignatureEvidence project={signatureProject} round={task.roundId} showEmpty/></Box>
    </Box>}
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
        <Typography variant="body2" fontWeight={700}>{approvalTitle(task)} · {workflowLabel(task.workflow)}</Typography>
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
    <Stack gap={2.5} sx={{ px: { xs: 1.5, sm: 2 }, py: 2, minHeight: 0, flex: 1,
      overflowY: { lg: 'auto' }, overscrollBehaviorY: { lg: 'contain' }, overflowWrap: 'anywhere' }}>
      <Stack component="header" gap={.75}>
        <Button size="small" onClick={close} disabled={saving} startIcon={<ProcurementIcon path="M19 12H5m7 7-7-7 7-7"/>}
          sx={{ display: { lg: 'none' }, alignSelf: 'flex-start' }}>Danh sách hồ sơ</Button>
        <Stack direction="row" alignItems="center" gap={.75} flexWrap="wrap">
          <Typography variant="body2" color="text.secondary">{workflowLabel(task.workflow)}</Typography>
          <Status value={task.status ?? 'Đến lượt ký'}/>
        </Stack>
        <Typography id="approval-detail-title" component="h2" variant="h5" fontWeight={800} tabIndex={-1} ref={titleRef}>{approvalTitle(task)}</Typography>
        <SourceLink task={task} project={projects[0]?.id}/>
      </Stack>
      <DetailSection title="Thông tin tổng quan">
        <RecordFacts fields={[
          ['Dự án', projects.map(projectLabel).join(' · ') || '—'],
          ['Công ty', [...new Set(projects.map(row => row.company).filter(Boolean))].join(' · ') || '—'],
          ['Người trình', task.submittedByName],
          ['Ngày trình', time(task.submittedAt)],
          ['Giá trị', money(task.totalAmount)],
          ...(task.waitingSince ? [['Thời gian chờ', waitLabel(task, now)] as [string, string]] : []),
        ]}/>
      </DetailSection>
      <DetailSection title="Nội dung nghiệp vụ"><ApprovalContent task={task}/></DetailSection>
      <DetailSection title="Chứng từ đính kèm"><ApprovalAttachments task={task} projects={projects}/></DetailSection>
      <DetailSection title="Quy trình ký duyệt">
        <Pending loading={detail.isPending} error={detail.error} retry={() => void detail.refetch()}/>
        {steps && <ApprovalTimeline steps={steps} closed={Boolean(match?.closedAt)}/>}
        {!isPendingTab && history.isSuccess && !match && <Alert severity="info">Vòng ký này không còn trong phạm vi hiện tại.</Alert>}
      </DetailSection>
      {steps && <DetailSection title="Lịch sử xử lý"><ApprovalHistory task={task} steps={steps} signatureProject={signatureProject ?? undefined}/></DetailSection>}
    </Stack>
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
