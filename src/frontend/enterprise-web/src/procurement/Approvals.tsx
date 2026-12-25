import { useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Alert, Button, Stack, TextField, Typography } from '@mui/material';
import { query, useProcurement, type Page } from './api';
import { EvidenceField } from './forms';
import { CommandForm, PageHeader, Pending, Register, Section, date, procLink } from './shared';
import { useProcurementContext } from './Workspace';

interface Task { roundId: string; stepId: string; revisionId: string; workflow: string; version: number; position: number; roleSnapshot: string;
  submittedAt: string; projectIds: string[]; proposalId: string | null; evaluationId: string | null }
const names: Record<string, string> = { proposal: 'Đề xuất mua hàng', evaluation: 'Bảng duyệt giá', payment: 'Đề nghị thanh toán', norm: 'Định mức',
  'norm.price': 'Áp giá định mức', 'norm.price-first': 'Định mức áp giá trước', 'norm.supplement': 'Bổ sung định mức', catalog: 'Yêu cầu cấp mã' };

function Sign({ task }: { task: Task }) {
  const [signatureId, setSignature] = useState('');
  const [reason, setReason] = useState('');
  const [approve, setApprove] = useState(true);
  const id = task.projectIds[0];
  const target = '/rounds/' + task.roundId + '/steps/' + task.stepId + '/decision';
  const detail = '/projects/' + id;
  const model = task.workflow;
  const normPath = ({ norm: 'norms', 'norm.price': 'norms/pricing', 'norm.price-first': 'norms/pricing-first', 'norm.supplement': 'norms/supplements' } as Record<string, string>)[model];
  const path = model === 'proposal' ? '/proposals/' + task.proposalId + target
    : model === 'evaluation' ? '/proposals/' + task.proposalId + '/evaluations/' + task.evaluationId + target
      : model === 'payment' ? '/payment-revisions/' + task.revisionId + target
        : model === 'catalog' ? detail + '/code-requests/' + task.revisionId + target
          : normPath ? detail + '/' + normPath + '/' + task.revisionId + target : '';
  const canOpen = Boolean(task.proposalId);
  const decision = { expectedVersion: task.version, approve, signatureId: approve ? signatureId : null, reason };
  return <Stack gap={1.25}>
    {canOpen && procLink('/procurement/proposals/' + task.proposalId + query({ project: id, tab: model === 'evaluation' ? 'quote' : 'overview' }), 'Mở hồ sơ đề xuất')}
    {model === 'payment' && procLink('/procurement/payments' + query({ project: id, request: task.revisionId }), 'Mở đề nghị thanh toán')}
    {model === 'catalog' && procLink('/procurement/projects' + query({ project: id, tab: 'catalog' }), 'Mở danh sách mã')}
    {normPath && procLink('/procurement/projects' + query({ project: id, tab: 'norm' }), 'Mở định mức công trình')}
    <Stack direction="row" gap={1}>
      <Button variant={approve ? 'contained' : 'outlined'} onClick={() => setApprove(true)}>Duyệt</Button>
      <Button variant={!approve ? 'contained' : 'outlined'} color="error" onClick={() => setApprove(false)}>Từ chối</Button>
    </Stack>
    <CommandForm label={approve ? 'Ký duyệt hồ sơ' : 'Gửi từ chối'} confirm="Quyết định sẽ được ghi vào lịch sử của bước ký."
      disabled={!path || (approve ? !signatureId : !reason.trim())} request={() => ({ path, body: model === 'proposal' || model === 'evaluation'
        ? { revisionId: task.revisionId, decision } : decision })}>
      {approve && <EvidenceField project={id} kind="signature" label="Chữ ký của tôi" value={signatureId} set={setSignature}/>}
      <TextField size="small" label={approve ? 'Ý kiến duyệt' : 'Lý do từ chối'} value={reason} onChange={e => setReason(e.target.value)} required={!approve}/>
    </CommandForm>
  </Stack>;
}

export default function Approvals() {
  const { project, projects, company, unit, projectType, workspace } = useProcurementContext();
  const [params] = useSearchParams();
  const [open, setOpen] = useState('');
  const tasks = useProcurement<Page<Task>>('/approval-inbox' + query({ projectId: project?.id, companyId: company, unitId: unit, projectType }));
  const active = tasks.data?.items.find(task => task.roundId === (open || params.get('round')));
  const name = new Map(workspace.projects.map(row => [row.id, row.code]));
  const queue = [
    { title: 'Đề xuất vật tư cần tôi duyệt', matches: (task: Task) => task.workflow === 'proposal' },
    { title: 'Phiếu so sánh NCC cần tôi duyệt', matches: (task: Task) => task.workflow === 'evaluation' },
    { title: 'Hồ sơ khác chờ tôi ký', matches: (task: Task) => task.workflow !== 'proposal' && task.workflow !== 'evaluation' },
  ];
  return <Stack gap={2}><PageHeader title="Ký duyệt">Các bước đã đến lượt bạn.</PageHeader>
    <Pending loading={tasks.isPending} error={tasks.error} retry={() => void tasks.refetch()}/>
    {tasks.data && queue.map(item => <Section key={item.title} title={item.title}>
      <Register title={item.title} rows={tasks.data.items.filter(item.matches)} rowKey={row => row.roundId}
        headings={['Nghiệp vụ', 'Công trình', 'Vai trò', 'Ngày trình', 'Thao tác']}
        render={row => [names[row.workflow] ?? row.workflow, row.projectIds.map(id => name.get(id) ?? id).join(', '),
          row.roleSnapshot ?? 'Bước ' + (row.position + 1), date(row.submittedAt),
          <Button key="open" onClick={() => setOpen(row.roundId)}>Xem bước ký</Button>]}/>
    </Section>)}
    {!projects.length && <Typography color="text.secondary">Tài khoản chưa có dự án được cấp quyền.</Typography>}
    {params.get('round') && tasks.isSuccess && !active && <Alert severity="info">Bước ký đã kết thúc hoặc không còn trong phạm vi hiện tại.</Alert>}
    {active && <Section title={names[active.workflow] ?? 'Xử lý bước ký'}><Sign key={active.roundId + ':' + active.version} task={active}/></Section>}
  </Stack>;
}
