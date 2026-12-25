import { useState } from 'react';
import { Box, Stack, Step, StepLabel, Stepper, Tab, Tabs, Typography } from '@mui/material';
import { query, useProcurement, type Page } from './api';
import { choice, date, Pagination, Pending, Pick, procLink, Register, Section, Status } from './shared';
import { useProcurementContext } from './Workspace';
import { SignatureEvidence } from './Documents';

const kinds = {
  'norm.supplement': 'Đề xuất định mức',
  'norm.price': 'Áp giá định mức',
  'norm.price-first': 'Định mức áp giá trước',
  norm: 'Định mức dự án',
  catalog: 'Tạo mã mới',
  payment: 'Đề nghị thanh toán',
  proposal: 'Đề xuất vật tư',
  evaluation: 'Phiếu duyệt giá NCC',
};
interface SigningRound {
  id: string; workflow: keyof typeof kinds; submittedAt: string; closedAt: string | null; author: string | null; mine: boolean;
  signatureProjectId: string | null;
  steps: { position: number; role: string | null; name: string | null; outcome: string | null; at: string | null; current: boolean }[];
}

export default function SigningTimeline({ history }: { history?: 'submitted' | 'processed' } = {}) {
  const { project, company, unit, projectType } = useProcurementContext();
  const [view, setView] = useState('open');
  const [workflow, setWorkflow] = useState('');
  const [offset, page] = useState(0);
  const rounds = useProcurement<Page<SigningRound>>('/reports/signing-timeline' + query({
    view: history ?? view, workflow, offset, projectId: project?.id, companyId: company, unitId: unit, projectType,
  }));
  return <Section title={history === 'processed' ? 'Hồ sơ tôi đã xử lý' : history === 'submitted' ? 'Hồ sơ tôi đã trình' : 'Timeline trình ký'}>
    {!history && <Tabs value={view} onChange={(_, value: string) => { setView(value); setWorkflow(''); page(0); }}
      aria-label="Timeline trình ký" variant="scrollable" scrollButtons="auto">
      <Tab value="open" label="Đang trình ký"/><Tab value="mine" label="Chờ tôi ký"/><Tab value="done" label="Đã xong 7 ngày"/>
    </Tabs>}
    <Pick label="Loại" value={workflow} set={value => { setWorkflow(value); page(0); }}
      choices={Object.entries(kinds).map(([id, label]) => choice(id, label))} all="Tất cả"/>
    <Pending loading={rounds.isPending} error={rounds.error} retry={() => void rounds.refetch()}/>
    {rounds.data && <>
      <Register title="Timeline trình ký" rows={rounds.data.items} rowKey={row => row.id}
        headings={['Loại', 'Người lập', 'Ngày trình', 'Các bước ký', '']}
        render={row => [
          kinds[row.workflow] ?? row.workflow,
          row.author ?? '—', date(row.submittedAt), <SigningSteps round={row}/>,
          row.mine && !row.closedAt ? procLink('/procurement/approvals' + query({ round: row.id, project: project?.id }),
            'Xem bước ký', true) : null,
        ]}/>
      <Pagination count={rounds.data.count} offset={offset} change={page}/>
    </>}
  </Section>;
}

function SigningSteps({ round }: { round: SigningRound }) {
  return <Stack gap={1}><Box sx={{ minWidth: round.steps.length * 155 }}>
    <Stepper alternativeLabel activeStep={round.steps.findIndex(step => step.current)} aria-label="Các bước trình ký">
      {round.steps.map(step => <Step key={step.position} completed={step.outcome === 'approved'}>
        <StepLabel error={step.outcome === 'rejected'}>
          {step.role ?? `Người ký ${step.position + 1}`}
          <Stack alignItems="center" gap={.5}>
            <Typography variant="body2">{step.name ?? 'Chưa có người ký'}</Typography>
            <Status value={step.outcome ?? (step.current ? 'Đến lượt ký' : round.closedAt ? 'Chưa ký' : 'Chờ đến lượt')}/>
            {step.at && <Typography variant="caption">{new Date(step.at).toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh' })}</Typography>}
          </Stack>
        </StepLabel>
      </Step>)}
    </Stepper>
  </Box>
    {round.signatureProjectId && <SignatureEvidence project={round.signatureProjectId} round={round.id}/>}
  </Stack>;
}
