import { useState } from 'react';
import { Stack, Tab, Tabs, Typography } from '@mui/material';
import { query, useProcurement, type Page } from './api';
import { choice, date, Pagination, Pending, Pick, procLink, Register, Section } from './shared';
import { useProcurementContext } from './Workspace';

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
  steps: { position: number; role: string | null; name: string | null; outcome: string | null; at: string | null; current: boolean }[];
}

export default function SigningTimeline() {
  const { project, company, unit, projectType } = useProcurementContext();
  const [view, setView] = useState('open');
  const [workflow, setWorkflow] = useState('');
  const [offset, page] = useState(0);
  const [open, openRound] = useState('');
  const rounds = useProcurement<Page<SigningRound>>('/reports/signing-timeline' + query({
    view, workflow, offset, projectId: project?.id, companyId: company, unitId: unit, projectType,
  }));
  const active = rounds.data?.items.find(row => row.id === open);
  return <Section title="Timeline trình ký">
    <Tabs value={view} onChange={(_, value: string) => { setView(value); setWorkflow(''); page(0); openRound(''); }}
      aria-label="Timeline trình ký" variant="scrollable" scrollButtons="auto">
      <Tab value="open" label="Đang trình ký"/><Tab value="mine" label="Chờ tôi ký"/><Tab value="done" label="Đã xong 7 ngày"/>
    </Tabs>
    <Pick label="Loại" value={workflow} set={value => { setWorkflow(value); page(0); openRound(''); }}
      choices={Object.entries(kinds).map(([id, label]) => choice(id, label))} all="Tất cả"/>
    <Pending loading={rounds.isPending} error={rounds.error} retry={() => void rounds.refetch()}/>
    {rounds.data && <>
      <Register title="Timeline trình ký" rows={rounds.data.items} rowKey={row => row.id}
        headings={['Loại', 'Người lập', 'Ngày trình', 'Người ký hiện tại', '']}
        render={row => [
          <button key="round" type="button" onClick={() => openRound(open === row.id ? '' : row.id)} aria-expanded={open === row.id}>
            {kinds[row.workflow] ?? row.workflow}
          </button>,
          row.author ?? '—', date(row.submittedAt), row.steps.find(step => step.current)?.name ?? (row.closedAt ? 'Đã xong' : '—'),
          row.mine && !row.closedAt ? procLink('/procurement/approvals' + query({ round: row.id, project: project?.id }),
            'Xem bước ký') : null,
        ]}/>
      <Pagination count={rounds.data.count} offset={offset} change={page}/>
    </>}
    {active && <Stack gap={1}>
      <Typography variant="subtitle2">{kinds[active.workflow]} · Người lập {active.author ?? '—'}</Typography>
      <Register title="Các bước trình ký" rows={active.steps} rowKey={row => String(row.position)}
        headings={['Bước ký', 'Người ký', 'Trạng thái', 'Ngày ký']}
        render={row => [row.role ?? `Người ký ${row.position + 1}`, row.name ?? '—',
          row.outcome === 'approved' ? 'Đã duyệt' : row.outcome === 'rejected' ? 'Trả lại' : row.current ? 'Đang chờ' : 'Chờ',
          date(row.at)]}/>
    </Stack>}
  </Section>;
}
