import { useState } from 'react';
import { Alert, Button, Checkbox, Chip, FormControlLabel, LinearProgress, Stack, TextField, Typography } from '@mui/material';
import { useSession } from '../session';
import { permits, query, useProcurement } from './api';
import { DetailDrawer, ExportButton, PageHeader, Pagination, Pending, Pick, Register, Section, Status, choice, date, money, number, statusLabel } from './shared';
import { StatTile, TileGrid } from '../ui';
import { useProcurementContext } from './Workspace';
import { compactMoney, DashboardOverview, type Overview } from './DashboardOverview';
import { ProposalDeliveryLines, ProposalReference } from './Proposals';
import { procurementScreens } from './navigation';

interface ProgressRow { id: string; revisionId: string; projectId: string; number: string | null; businessDate: string; lines: number; delivered: number; overdue: number; risk: number; unconfirmed: number; stale: number | null; status: string }
interface DashboardPayload { asOf: string; workflow: { status: string; count: number }[]; fulfillment: { status: string; count: number; overdue: number; risk: number; unconfirmed: number; stale: number | null }[]; available: number | null; count: number; items: ProgressRow[]; summary: Overview;
  work?: { active: number; assigned: number; rejected: number; late: number } }
const signatureActions = procurementScreens.find(screen => screen.id === 'ky-duyet')?.actions ?? [];
export function ProgressReport({ title, overview = false }: { title: string; overview?: boolean }) {
  const user = useSession().data?.user;
  const [mine, setMine] = useState(false);
  const [buyer, setBuyer] = useState('');
  const [month, setMonth] = useState('');
  const { project, projects, company, unit, projectType } = useProcurementContext();
  const [dates, setDates] = useState({ fromDate: '', toDate: '' });
  const [progress, setProgress] = useState('');
  const [offset, setOffset] = useState(0);
  const [expanded, expand] = useState('');
  const scope = { projectId: project?.id, companyId: company, unitId: unit, projectType };
  const inScope = project ? [project] : projects;
  const visibleProjects = inScope.filter(row => permits(row, 'proposal.read') && (overview || permits(row, 'report.read', true)));
  const canQuery = overview ? visibleProjects.length > 0 : project ? permits(project, 'report.read', true) : visibleProjects.length > 0;
  const filters = { ...scope, buyerId: mine ? user?.id : buyer, ...dates };
  const report = useProcurement<DashboardPayload>(canQuery ? (overview ? '/overview' : '/reports/dashboard') +
    query({ ...filters, progress, offset, month: month ? month + '-01' : '' }) : null);
  const canSign = overview && inScope.some(row => signatureActions.some(action => permits(row, action, true)));
  const signing = useProcurement<{ count: number }>(canSign ? '/approval-inbox' + query(scope) : null);
  const canReadDebt = overview && inScope.some(row => ['payment.read', 'price.read', 'report.read'].every(action => permits(row, action, true)));
  const debt = useProcurement<{ totals: { remaining: number } }>(canReadDebt ? '/reports/payment-control' + query({ ...scope, status: 'all', limit: 1 }) : null);
  const data = report.data;
  const order = data?.items.find(row => row.id === expanded);
  const names = new Map(projects.map(p => [p.id, p.name]));
  const canExport = inScope.some(row => permits(row, 'report.read', true) && permits(row, 'report.export', true));

  const progressSection = data && <Section title={overview ? 'Lệnh vật tư chưa hoàn thành' : 'Tiến độ đơn mua'}>
    {overview && data.summary && <Stack direction="row" gap={1} flexWrap="wrap">
      <Chip variant="outlined" label={`${data.summary.incomplete.total} lệnh chưa hoàn thành`}/>
      <Chip variant="outlined" label={`${data.summary.incomplete.overdue} chậm`} onClick={() => { setProgress('late'); setOffset(0); }}/>
      <Chip variant="outlined" label={`${data.summary.incomplete.risk} nguy cơ chậm`} onClick={() => { setProgress('risk'); setOffset(0); }}/>
      {data.summary.incomplete.stale != null && <Chip variant="outlined" label={`${data.summary.incomplete.stale} mua hàng chưa cập nhật`}/>}
    </Stack>}
    {!overview && <Register title="Tổng hợp tiến độ" rows={data.fulfillment} rowKey={row => row.status}
      headings={['Trạng thái', 'Số đơn', 'Dòng quá hạn', 'Dòng rủi ro', 'Chờ xác nhận', 'Chậm cập nhật']}
      render={row => [<Status key="status" value={row.status}/>, row.count, row.overdue, row.risk, row.unconfirmed, row.stale]}/>}
    <Register title="Tiến độ đơn mua" rows={data.items} rowKey={row => row.id} headings={['Đề xuất', 'Dự án', 'Ngày đề xuất', 'Tiến độ', 'Đã giao', 'Chậm cập nhật', 'Chưa xác nhận', 'Chi tiết']}
      render={row => [<ProposalReference key="proposal" id={row.id} revision={row.revisionId} tab="tracking" label={row.number ?? 'Xem hồ sơ'}/>,
        names.get(row.projectId), date(row.businessDate), <Status key="status" value={row.status}/>,
        number(row.delivered) + '/' + number(row.lines), row.stale, row.unconfirmed,
        <Button size="small" aria-haspopup="dialog" onClick={() => expand(row.id)}>Dòng vật tư</Button>]}/>
    <DetailDrawer open={Boolean(order)} close={() => expand('')} title={'Dòng vật tư · ' + (order?.number ?? 'Đề xuất')}
      subtitle={order ? names.get(order.projectId) : undefined} wide>
      {order && <ProposalDeliveryLines key={order.id} id={order.id} revision={order.revisionId}/>}
    </DetailDrawer>
    <Pagination count={data.count} offset={offset} change={setOffset}/>
  </Section>;
  return <Stack gap={2}>
    <PageHeader title={title} actions={<>
      {data && !overview && <Button variant="outlined" onClick={() => window.print()}>In báo cáo</Button>}
      {canQuery && canExport && <ExportButton name="Danh sach de xuat.xlsx" path={'/reports/dashboard/proposals/export' + query(filters)}/>}
    </>}>
      {data ? 'Tiến độ tính đến ' + date(data.asOf) : undefined}
    </PageHeader>
    {!canQuery && <Alert severity="info">{overview ? 'Chưa có dự án được cấp quyền xem đề xuất trong phạm vi đã chọn.'
      : 'Chưa có công trình được cấp quyền xem báo cáo.'}</Alert>}
    {canQuery && <><Stack direction={{ xs: 'column', sm: 'row' }} flexWrap="wrap" gap={2} alignItems={{ sm: 'center' }}>
      <TextField size="small" label="Từ ngày" type="date" value={dates.fromDate} onChange={e => { setDates({ ...dates, fromDate: e.target.value }); setOffset(0); }} slotProps={{ inputLabel: { shrink: true } }}/>
      <TextField size="small" label="Đến ngày" type="date" value={dates.toDate} onChange={e => { setDates({ ...dates, toDate: e.target.value }); setOffset(0); }} slotProps={{ inputLabel: { shrink: true } }}/>
      <Pick label="Tiến độ" value={progress} set={value => { setProgress(value); setOffset(0); }}
        choices={[choice('late', 'Trễ'), choice('risk', 'Có rủi ro'), choice('open', 'Đang thực hiện'), choice('done', 'Hoàn thành'), choice('empty', 'Chưa có dòng')]} all="Tất cả tiến độ"/>
      <FormControlLabel label="Đơn tôi phụ trách" control={<Checkbox checked={mine} onChange={event => { setMine(event.target.checked); setOffset(0); }}/>}/>
      {buyer && !mine && <Chip label="Bỏ lọc người mua" onDelete={() => { setBuyer(''); setOffset(0); }} size="small"/>}
    </Stack><Pending loading={report.isPending} error={report.error} retry={() => void report.refetch()}/></>}
    {overview && (data?.work || canSign || canReadDebt) && <>
      <TileGrid label="Công việc cần theo dõi" min={130}>
        {signing.data && <StatTile minor label="Cần tôi ký" value={signing.data.count} tone={signing.data.count ? 'warning' : undefined} to="/procurement/approvals"/>}
        {data?.work && <>
          <StatTile minor label="Tôi phụ trách" value={data.work.assigned} selected={mine} onClick={() => { setMine(!mine); setBuyer(''); setOffset(0); }}/>
          <StatTile minor label="Đang thực hiện" value={data.work.active}/>
          <StatTile minor label="Chậm tiến độ" value={data.work.late} tone={data.work.late ? 'danger' : undefined}/>
          <StatTile minor label="Bị trả lại" value={data.work.rejected} tone={data.work.rejected ? 'warning' : undefined}/>
          <StatTile minor label="Dự án" value={visibleProjects.length}/>
        </>}
        {debt.data && <StatTile minor label="Còn phải trả" value={compactMoney(debt.data.totals.remaining)} exact={money(debt.data.totals.remaining)}/>}
      </TileGrid>
      {canSign && <Pending loading={signing.isPending} error={signing.error} retry={() => void signing.refetch()}/>}
      {canReadDebt && <Pending loading={debt.isPending} error={debt.error} retry={() => void debt.refetch()}/>}
    </>}
    {overview && data && !data.workflow.length && <Alert severity="info">Chưa có đề xuất trong phạm vi và thời gian đang xem.</Alert>}
    {data && overview && data.summary && <DashboardOverview value={data.summary} month={month} changeMonth={setMonth}
      changeBuyer={id => { setMine(false); setBuyer(id); setOffset(0); }} scope={{ company, unit, projectType }} projects={projects}>
      {progressSection}
    </DashboardOverview>}
    {data && !overview && <>
      <TileGrid label="Đề xuất theo trạng thái" min={140}>
        {data.workflow.map(row => <StatTile key={row.status} minor label={statusLabel(row.status)} value={row.count}/>)}
        {data.available != null && <StatTile minor label="Mã vật tư có sẵn" value={data.available}/>}
      </TileGrid>
      <Section title="Tiến độ theo người mua">
        <Register sortable sticky title="Người mua phụ trách" rows={data.summary.buyers} rowKey={row => row.id}
          headings={['Người mua', 'Đề xuất', 'Dòng vật tư', 'Đã đặt', 'Đã giao', 'Trễ', 'Vượt giá ĐM', 'Thiếu chứng từ']}
          render={row => [<Button data-record-detail size="small" onClick={() => { setMine(false); setBuyer(row.id); setOffset(0); }}>{row.name}</Button>,
            row.proposals, row.lines, row.ordered,
            <Stack gap={.5} sx={{ minWidth: 90 }}>
              <Typography variant="caption">{row.delivered}/{row.lines}</Typography>
              <LinearProgress variant="determinate" aria-label={'Đã giao của ' + row.name} value={row.lines ? 100 * row.delivered / row.lines : 0}/>
            </Stack>, row.late, row.overPrice, row.missingDocuments]}/>
      </Section>
      {progressSection}
    </>}
  </Stack>;
}
export default function Dashboard() {
  return <ProgressReport title="Tổng quan" overview/>;
}
