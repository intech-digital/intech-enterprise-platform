import { useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Alert, Box, Button, Stack, Tab, Tabs, TextField, Typography } from '@mui/material';
import SigningTimeline from './SigningTimeline';
import { permits } from './api';
import { query, useProcurement, type Page } from './api';
import { EvidenceField } from './forms';
import { SignatureEvidence } from './Documents';
import { CommandForm, PageHeader, Pending, Pick, Register, Section, choice, date, procLink } from './shared';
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
    {id && <SignatureEvidence project={id} round={task.roundId}/>}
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
  const [params, setParams] = useSearchParams();
  const [workflow, setWorkflow] = useState('');
  const [tab, setTab] = useState<'pending' | 'submitted' | 'processed'>('pending');
  const [search, setSearch] = useState('');
  function setRound(round: string) {
    const next = new URLSearchParams(params);
    if (round) next.set('round', round); else next.delete('round');
    setParams(next, { replace: true });
  }
  const [offset, setOffset] = useState(0);
  const canReadHistory = (project ? [project] : projects).some(row => permits(row, 'report.read', true));
  const tasks = useProcurement<Page<Task>>('/approval-inbox' + query({ projectId: project?.id, companyId: company, unitId: unit, projectType }));
  const active = tasks.data?.items.find(task => task.roundId === params.get('round'));
  const name = new Map(workspace.projects.map(row => [row.id, row.code + ' · ' + row.name]));
  const rows = (tasks.data?.items ?? []).filter(task => (!workflow || task.workflow === workflow) &&
    [names[task.workflow], task.roleSnapshot, ...task.projectIds.map(id => name.get(id))].join(' ').toLocaleLowerCase('vi').includes(search.trim().toLocaleLowerCase('vi')));
  return <Stack gap={2}><PageHeader title="Ký duyệt">{tasks.data ? tasks.data.count + ' hồ sơ đã đến lượt bạn' : undefined}</PageHeader>
    {canReadHistory && <Tabs value={tab} onChange={(_, value: typeof tab) => { setTab(value); setRound(''); }} aria-label="Hồ sơ ký duyệt" variant="scrollable">
      <Tab value="pending" label="Cần tôi ký"/><Tab value="submitted" label="Tôi đã trình"/><Tab value="processed" label="Đã xử lý"/>
    </Tabs>}
    {canReadHistory && tab !== 'pending' ? <SigningTimeline key={tab} history={tab}/> : <>
    <Pending loading={tasks.isPending} error={tasks.error} retry={() => void tasks.refetch()}/>
    {tasks.data && <Box sx={{ display: 'grid', gridTemplateColumns: { xs: 'minmax(0, 1fr)', xl: 'minmax(0, 1.15fr) minmax(0, 1fr)' }, gap: 2, alignItems: 'start' }}>
      <Section title="Cần tôi ký">
        <TextField size="small" type="search" label="Tìm nghiệp vụ, dự án hoặc vai trò" value={search} onChange={event => { setSearch(event.target.value); setOffset(0); }}/>
        <Pick label="Loại hồ sơ" value={workflow} set={value => { setWorkflow(value); setOffset(0); }} choices={Object.entries(names).map(([id, label]) => choice(id, label))} all="Tất cả"/>
        <Register title="Hồ sơ cần tôi ký" rows={rows.slice(offset, offset + 25)} rowKey={row => row.roundId}
          headings={['Nghiệp vụ', 'Dự án', 'Vai trò', 'Ngày trình']}
          render={row => [<Button data-record-detail size="small" aria-label={'Xem bước ký · ' + (names[row.workflow] ?? row.workflow)}
            aria-pressed={active?.roundId === row.roundId} onClick={() => setRound(row.roundId)}>
            {names[row.workflow] ?? row.workflow}</Button>, row.projectIds.map(id => name.get(id)).filter(Boolean).join(', '),
            row.roleSnapshot ?? 'Bước ' + (row.position + 1), date(row.submittedAt)]}/>
        {rows.length > 25 && <Stack direction="row" gap={1}>
          <Button disabled={offset === 0} onClick={() => { setRound(''); setOffset(Math.max(0, offset - 25)); }}>Trang trước</Button>
          <Button disabled={offset + 25 >= rows.length} onClick={() => { setRound(''); setOffset(offset + 25); }}>Trang sau</Button>
        </Stack>}
      </Section>
      <Section title={active ? names[active.workflow] ?? 'Xử lý bước ký' : 'Chi tiết hồ sơ'}>
        {active ? <>
          <Typography variant="body2" color="text.secondary">{active.roleSnapshot} · Trình ngày {date(active.submittedAt)}</Typography>
          <Sign key={active.roundId + ':' + active.version} task={active}/>
        </> : <Typography variant="body2" color="text.secondary">Chọn một hồ sơ để xem và ký duyệt.</Typography>}
      </Section>
    </Box>}
    {!projects.length && <Typography color="text.secondary">Tài khoản chưa có dự án được cấp quyền.</Typography>}
    {params.get('round') && tasks.isSuccess && !active && <Alert severity="info">Bước ký đã kết thúc hoặc không còn trong phạm vi hiện tại.</Alert>}
    </>}
  </Stack>;
}
