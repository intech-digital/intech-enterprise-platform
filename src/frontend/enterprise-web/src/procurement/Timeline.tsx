import { useState } from 'react';
import { Alert, Button, Chip, Stack, Tab, Tabs, TextField } from '@mui/material';
import { permits, query, useProcurement, type Page } from './api';
import { choice, date, PageHeader, Pagination, Pending, Pick, procLink, Register } from './shared';
import { useProcurementContext } from './Workspace';
import SigningTimeline from './SigningTimeline';

export const stages = {
  SignProposal: 'Trình ký đề xuất',
  Resubmit: 'Sửa và trình lại',
  AssignBuyer: 'Phân công mua hàng',
  CompareSuppliers: 'Hỏi giá, so sánh NCC',
  ApprovePrices: 'Ký duyệt giá',
  PlaceOrder: 'Đặt hàng',
  AwaitDelivery: 'Chờ giao hàng',
  ConfirmReceipt: 'Xác nhận nhận hàng',
  Complete: 'Hoàn thành',
};
const statuses = {
  OnTime: ['Đảm bảo tiến độ', 'success'],
  Risk: ['Nguy cơ chậm', 'warning'],
  Late: ['Chậm tiến độ', 'error'],
} as const;
interface TimelineItem {
  id: string; projectId: string; projectName: string; number: string | null; revisionId: string;
  businessDate: string | null; stage: keyof typeof stages; status: keyof typeof statuses; lineCount: number;
}

export default function Timeline() {
  const { project, projects, company, unit, projectType } = useProcurementContext();
  const [status, setStatus] = useState('');
  const [search, setSearch] = useState('');
  const [term, setTerm] = useState('');
  const [offset, paginate] = useState(0);
  const [timelineView, setView] = useState('open');
  const canRead = (project ? [project] : projects).some(row => permits(row, 'report.read', true) && permits(row, 'proposal.read'));
  const result = useProcurement<Page<TimelineItem> & { asOf: string }>(canRead ? '/reports/dashboard' + query({
    timelineOnly: true, timelineStatus: status, projectId: project?.id, companyId: company, unitId: unit, projectType, timelineView, search: term, offset,
  }) : null);

  return <Stack gap={2}>
    <PageHeader title="Timeline">{result.data && 'Tiến độ tính đến ' + date(result.data.asOf)}</PageHeader>
    {canRead ? <>
      <SigningTimeline/>
      <Tabs value={timelineView} onChange={(_, value: string) => { setView(value); paginate(0); }} variant="scrollable" scrollButtons="auto" aria-label="Trạng thái xử lý">
        <Tab value="mine" label="Chờ tôi xử lý"/><Tab value="open" label="Đang xử lý"/><Tab value="receive" label="Chờ xác nhận nhận hàng"/>
        <Tab value="done" label="Hoàn thành"/><Tab value="all" label="Tất cả"/>
      </Tabs>
      <Stack component="form" direction={{ xs: 'column', sm: 'row' }} gap={1.25} onSubmit={event => {
        event.preventDefault();
        setTerm(search.trim());
        paginate(0);
      }}>
        <TextField label="Tìm công trình hoặc số đề xuất" type="search" size="small" value={search} onChange={event => {
          setSearch(event.target.value);
          if (!event.target.value) { setTerm(''); paginate(0); }
        }} slotProps={{ htmlInput: { maxLength: 120 } }}/>
        <Button type="submit" variant="outlined">Tìm kiếm</Button>
        <Pick label="Tình trạng" value={status} set={value => { setStatus(value); paginate(0); }}
          choices={Object.entries(statuses).map(([key, [label]]) => choice(key, label))} all="Tất cả tình trạng"/>
      </Stack>
      <Pending loading={result.isPending} error={result.error} retry={() => void result.refetch()}/>
      {result.data && <>
        <Register title="Đề xuất theo công đoạn" rows={result.data.items} rowKey={row => row.id}
          headings={['Đề xuất', 'Công trình', 'Ngày đề xuất', 'Công đoạn hiện tại', 'Tiến độ', 'Dòng vật tư']}
          render={row => {
            const state = statuses[row.status];
            const tab = row.stage === 'CompareSuppliers' || row.stage === 'ApprovePrices' ? 'quote'
              : ['PlaceOrder', 'AwaitDelivery', 'ConfirmReceipt', 'Complete'].includes(row.stage) ? 'tracking' : undefined;
            return [procLink('/procurement/proposals/' + row.id + query({ project: row.projectId, revision: row.revisionId, tab }),
              row.number ?? 'Xem đề xuất'), row.projectName, date(row.businessDate), stages[row.stage],
            <Chip key="status" size="small" label={state[0]} color={state[1]} variant="outlined"/>, row.lineCount];
          }}/>
        <Pagination count={result.data.count} offset={offset} change={paginate}/>
      </>}
    </> : <Alert severity="info">Chưa có công trình được cấp quyền xem tiến độ.</Alert>}
  </Stack>;
}
