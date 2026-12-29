import { useState } from 'react';
import { Alert, Button, Chip, LinearProgress, Stack, Typography } from '@mui/material';
import { DashboardHeader, DashboardLayout, StatTile, TileGrid, useKept } from '../ui';
import { permits, query, useProcurement } from './api';
import { DashboardFilters, noPeriod } from './DashboardFilters';
import { DashboardOverview, type Overview } from './DashboardOverview';
import { ProposalDeliveryLines, ProposalReference } from './Proposals';
import { choice, date, DetailDrawer, ExportButton, number, Pagination, Pending, Register, Section, Status, statusLabel } from './shared';
import { useProcurementContext } from './Workspace';

interface ProgressRow { id: string; revisionId: string; projectId: string; number: string | null; businessDate: string; lines: number; delivered: number; overdue: number; risk: number; unconfirmed: number; stale: number | null; status: string }
export interface DashboardPayload { asOf: string; workflow: { status: string; count: number }[]; fulfillment: { status: string; count: number; overdue: number; risk: number; unconfirmed: number; stale: number | null }[]; available: number | null; count: number; items: ProgressRow[]; summary: Overview;
  work?: { active: number; assigned: number; rejected: number; late: number } }
type ReportPath = (extra?: Record<string, string | number | undefined>) => string;
const unassigned = '00000000-0000-0000-0000-000000000000';

export function ProgressReport({ title, overview = false }: { title: string; overview?: boolean }) {
  const { project, projects, company, unit, projectType } = useProcurementContext();
  const [filter, setFilter] = useKept(overview ? 'overview.filter' : 'report.filter', noPeriod);
  const [progress, setProgress] = useKept(overview ? 'overview.progress' : 'report.progress', '');
  const scope = { projectId: project?.id, companyId: company, unitId: unit, projectType };
  const inScope = project ? [project] : projects;
  const visibleProjects = inScope.filter(row => permits(row, 'proposal.read') && (overview || permits(row, 'report.read', true)));
  const canQuery = overview ? visibleProjects.length > 0 : project ? permits(project, 'report.read', true) : visibleProjects.length > 0;
  const validDates = !(filter.fromDate && filter.toDate && filter.fromDate > filter.toDate);
  const filters = { ...scope, buyerId: filter.buyer?.id, fromDate: filter.fromDate, toDate: filter.toDate };
  const path: ReportPath = extra => (overview ? '/overview' : '/reports/dashboard') + query({ ...filters, ...extra });
  const report = useProcurement<DashboardPayload>(canQuery && validDates ? path() : null, true, { keepPrevious: true });
  const data = canQuery && validDates ? report.data : undefined;
  const canExport = inScope.some(row => permits(row, 'report.read', true) && permits(row, 'report.export', true));
  const pickBuyer = (id: string, name: string) => setFilter({ ...filter, buyer: choice(id, name) });
  const orders = data && <OrderProgress key={path({ progress })} path={path} data={data} progress={progress} setProgress={setProgress} overview={overview}/>;
  const header = <DashboardHeader title={title} note={data ? 'Tiến độ tính đến ' + date(data.asOf) : undefined} actions={<>
    {data && !overview && <Button variant="outlined" onClick={() => window.print()}>In báo cáo</Button>}
    {canQuery && canExport && <ExportButton name="Danh sach de xuat.xlsx" path={'/reports/dashboard/proposals/export' + query(filters)}/>}
  </>} refresh={canQuery ? report.refetch : undefined} refreshing={report.isRefetching && !report.isPlaceholderData}/>;
  const bar = <DashboardFilters value={filter} change={setFilter} assigned={data?.work?.assigned}
    buyers={(data?.summary.buyers ?? []).filter(row => row.id !== unassigned).map(row => choice(row.id, row.name))}/>;
  const state = !canQuery ? <Alert severity="info">{overview ? 'Chưa có dự án được cấp quyền xem đề xuất trong phạm vi đã chọn.' : 'Chưa có công trình được cấp quyền xem báo cáo.'}</Alert>
    : !validDates ? <Alert severity="warning">Ngày bắt đầu phải trước ngày kết thúc.</Alert>
      : <Pending loading={report.isPending} error={report.error} retry={() => void report.refetch()}/>;

  if (overview) return <DashboardOverview header={header} filters={bar} state={state} busy={report.isPlaceholderData} data={data} path={path}
    filtered={Boolean(filter.fromDate || filter.toDate || filter.buyer)} pickBuyer={pickBuyer} setProgress={setProgress} orders={orders}/>;
  return <DashboardLayout header={header} filters={bar} busy={report.isPlaceholderData} kpis={state}>{data && <Stack gap={1.5} sx={{ gridColumn: '1 / -1', minWidth: 0 }}>
    <TileGrid label="Đề xuất theo trạng thái" min={140}>
      {data.workflow.map(row => <StatTile key={row.status} minor label={statusLabel(row.status)} value={row.count}/>)}
      {data.available != null && <StatTile minor label="Mã vật tư có sẵn" value={data.available}/>}
    </TileGrid>
    <Section title="Tiến độ theo người mua">
      <Register sortable sticky title="Người mua phụ trách" rows={data.summary.buyers} rowKey={row => row.id}
        headings={['Người mua', 'Đề xuất', 'Dòng vật tư', 'Đã đặt', 'Đã giao', 'Trễ', 'Vượt giá ĐM', 'Thiếu chứng từ']}
        render={row => [row.id === unassigned ? row.name : <Button data-record-detail size="small" onClick={() => pickBuyer(row.id, row.name)}>{row.name}</Button>,
          row.proposals, row.lines, row.ordered,
          <Stack gap={.5} sx={{ minWidth: 90 }}>
            <Typography variant="caption">{row.delivered}/{row.lines}</Typography>
            <LinearProgress variant="determinate" aria-label={'Đã giao của ' + row.name} value={row.lines ? 100 * row.delivered / row.lines : 0}/>
          </Stack>, row.late, row.overPrice, row.missingDocuments]}/>
    </Section>
    <Section title="Tiến độ đơn mua">
      <Register title="Tổng hợp tiến độ" rows={data.fulfillment} rowKey={row => row.status}
        headings={['Trạng thái', 'Số đơn', 'Dòng quá hạn', 'Dòng rủi ro', 'Chờ xác nhận', 'Chậm cập nhật']}
        render={row => [<Status key="status" value={row.status}/>, row.count, row.overdue, row.risk, row.unconfirmed, row.stale]}/>
      {orders}
    </Section>
  </Stack>}</DashboardLayout>;
}

const progressOrder = ['late', 'risk', 'open', 'empty', 'done'];
/** The server returns 25 rows from any position: three short pages come from one request. */
const pageSize = 8;
const block = pageSize * 3;

function OrderProgress({ path, data, progress, setProgress, overview }: { path: ReportPath; data: DashboardPayload; progress: string; setProgress: (value: string) => void; overview: boolean }) {
  const { projects } = useProcurementContext();
  const [offset, setOffset] = useState(0);
  const [expanded, expand] = useState('');
  const size = overview ? pageSize : 25;
  const start = overview ? Math.floor(offset / block) * block : offset;
  // The first unfiltered page is already part of the dashboard, so it costs no second request.
  const result = useProcurement<DashboardPayload>(progress || start ? path({ progress, offset: start || undefined }) : null, true, { keepPrevious: true });
  const current = progress || start ? result.data : data;
  const rows = current?.items.slice(offset - start, offset - start + size) ?? [];
  const order = rows.find(row => row.id === expanded);
  const names = new Map(projects.map(row => [row.id, row]));
  const total = data.fulfillment.reduce((sum, row) => sum + row.count, 0);
  const statuses = progressOrder.flatMap(status => data.fulfillment.find(row => row.status === status) ?? []);
  return <Stack gap={1.25} aria-busy={result.isPlaceholderData || undefined}>
    <Stack direction="row" gap={.75} flexWrap="wrap" role="group" aria-label="Lọc theo tiến độ">
      <Chip size="small" clickable aria-pressed={!progress} label={`Tất cả ${total} lệnh`} color={progress ? 'default' : 'primary'} onClick={() => setProgress('')}/>
      {statuses.map(row => <Chip key={row.status} size="small" clickable aria-pressed={progress === row.status} label={`${statusLabel(row.status)} ${row.count}`} color={progress === row.status ? 'primary' : 'default'} onClick={() => setProgress(row.status)}/>)}
    </Stack>
    <Pending loading={!current && result.isPending} error={result.error} retry={() => void result.refetch()}/>
    {current && <Register title="Tiến độ đơn mua" sticky compact={overview} rows={rows} rowKey={row => row.id} headings={['Đề xuất', 'Dự án', 'Ngày đề xuất', 'Tiến độ', 'Dòng đã giao', 'Dòng quá hạn', 'Chậm cập nhật', 'Chưa xác nhận', 'Chi tiết']}
      render={row => [<ProposalReference key="proposal" id={row.id} revision={row.revisionId} tab="tracking" label={row.number ?? 'Xem hồ sơ'}/>,
        <span key="project" title={names.get(row.projectId)?.name}>{overview ? names.get(row.projectId)?.code || names.get(row.projectId)?.name : names.get(row.projectId)?.name}</span>, date(row.businessDate), <Status key="status" value={row.status}/>,
        number(row.delivered) + '/' + number(row.lines), row.overdue, row.stale, row.unconfirmed,
        <Button key="lines" size="small" aria-haspopup="dialog" onClick={() => expand(row.id)}>Dòng vật tư</Button>]}/>}
    <DetailDrawer open={Boolean(order)} close={() => expand('')} title={'Dòng vật tư · ' + (order?.number ?? 'Đề xuất')}
      subtitle={order ? names.get(order.projectId)?.name : undefined} wide>
      {order && <ProposalDeliveryLines key={order.id} id={order.id} revision={order.revisionId}/>}
    </DetailDrawer>
    {current && <Pagination count={current.count} offset={offset} change={setOffset} size={size}/>}
  </Stack>;
}
export default function Dashboard() {
  return <ProgressReport title="Tổng quan" overview/>;
}
