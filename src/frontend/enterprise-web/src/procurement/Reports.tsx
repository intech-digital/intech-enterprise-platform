import { useState } from 'react';
import { Alert, Box, Button, Checkbox, FormControlLabel, Stack, Tab, Tabs, TextField, Typography } from '@mui/material';
import { useSearchParams } from 'react-router-dom';
import { useSession } from '../session';
import { permits, ProcurementError, query, useProcurement, type Page, type Project } from './api';
import { ProgressReport } from './Dashboard';
import { useKept } from '../ui';
import { DecimalField, CommandForm, DetailButton, DetailDrawer, ExportButton, PageHeader, Pagination, Pending, Register, Section, date, money, number, procLink } from './shared';
import { useProcurementContext } from './Workspace';
import { ProposalReference } from './Proposals';

interface Price { id: string; proposalLineId: string; projectId: string; proposalId?: string; proposalRevisionId?: string; proposalNumber: string | null;
  supplierSnapshot: string; unitPrice: number; unit: string | null; recordedAt: string | null; selected: boolean }
interface MaterialPrice { code: string; unit: string | null; description: string; quotes: number; minimum: number;
  minimumSupplier: string; minimumDate: string | null; latestSelected: number | null; latestSupplier: string | null;
  latestDate: string | null; selectedAverage: number | null }
interface MaterialPricePage extends Page<MaterialPrice> {
  summary: { all: number; selected: number; aboveMinimum: number; evaluations: number };
}
const vietnamDate = new Intl.DateTimeFormat('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh', dateStyle: 'short' });
const historyDate = (value: string | null) => value ? vietnamDate.format(new Date(value)) : '—';
export default function Reports() {
  const { project } = useProcurementContext();
  const [params] = useSearchParams();
  if (params.get('view') === 'prices') return <PriceHistory/>;
  return <Stack gap={2}><ProgressReport title="Báo cáo mua hàng"/>
    {project && permits(project, 'report.read', true) && <ApprovalPeriod key={project.id} project={project}/>}
    {project && permits(project, 'report.read', true) && permits(project, 'price.read', true) && <OrderBonus key={project.id} project={project}/>}
  </Stack>;
}

function PriceHistory() {
  const { project, projects, company, unit, projectType } = useProcurementContext();
  const [search, find] = useKept('price.search', '');
  const [view, setView] = useKept('price.view', 'all');
  const [selectedOnly, choose] = useState(false);
  const [offset, page] = useState(0);
  const [active, select] = useState<MaterialPrice>();
  const [detailOffset, detailPage] = useState(0);
  const [from, setFrom] = useState('');
  const [through, setThrough] = useState('');
  const [chronological, setChronological] = useState(true);
  const eligible = (project ? [project] : projects).some(row => permits(row, 'price.read') && permits(row, 'evaluation.read'));
  const exportable = (project ? [project] : projects).some(row => permits(row, 'price.read') && permits(row, 'evaluation.read') && permits(row, 'report.export'));
  const validPeriod = !from || !through || from <= through;
  const scope = { projectId: project?.id, companyId: company, unitId: unit, projectType };
  const filters = { ...scope, search, from, through, view: view === 'all' ? undefined : view };
  const materials = useProcurement<MaterialPricePage>(eligible && validPeriod ? '/reports/price-history/materials' + query({ ...filters, offset }) : null);
  const prices = useProcurement<Page<Price>>(eligible && validPeriod && active ? '/reports/price-history' + query({
    ...scope, from, through, materialCode: active.code, unit: active.unit, matchUnit: true, selectedOnly, chronological, offset: detailOffset,
  }) : null);
  const names = new Map(projects.map(row => [row.id, row.name]));
  const summary = materials.data?.summary;
  const chartRows = (prices.data?.items ?? []).filter(row => row.recordedAt).slice().sort((a, b) => Date.parse(a.recordedAt!) - Date.parse(b.recordedAt!));
  const maximum = Math.max(1, ...chartRows.map(row => row.unitPrice));
  return <Stack gap={2}><PageHeader title="Lịch sử giá" actions={exportable && materials.data &&
    <ExportButton path={'/reports/price-history/materials/export' + query(filters)} name="Lich su gia.xlsx"/>}/>
    {!eligible && <Alert severity="info">Bạn chưa được cấp quyền xem lịch sử giá trong phạm vi này.</Alert>}
    {eligible && <Section title="Lịch sử giá vật tư">
      <Typography variant="body2" color="text.secondary">Đơn giá trước VAT, gồm cả báo giá của nhà cung cấp không được chọn.</Typography>
      {summary && <Typography color="text.secondary" variant="body2">{number(summary.all)} mã theo đơn vị tính · {number(summary.evaluations)} bảng so sánh</Typography>}
      <Tabs value={view} aria-label="Phương án báo giá" variant="scrollable" onChange={(_, value: string) => { setView(value); page(0); }}>
        <Tab value="all" label={summary ? 'Tất cả (' + number(summary.all) + ')' : 'Tất cả'}/>
        <Tab value="selected" label={summary ? 'Có phương án được chọn (' + number(summary.selected) + ')' : 'Có phương án được chọn'}/>
        <Tab value="above-minimum" label={summary ? 'Giá chọn cao hơn giá thấp nhất (' + number(summary.aboveMinimum) + ')' : 'Giá chọn cao hơn giá thấp nhất'}/>
      </Tabs>
      <Stack direction={{ xs: 'column', sm: 'row' }} gap={2} flexWrap="wrap">
        <TextField label="Tìm mã hoặc tên vật tư" type="search" size="small" value={search} slotProps={{ htmlInput: { maxLength: 160 } }}
          onChange={event => { find(event.target.value); page(0); }}/>
        <TextField label="Từ ngày báo giá" type="date" size="small" value={from} slotProps={{ inputLabel: { shrink: true } }}
          onChange={event => { setFrom(event.target.value); page(0); select(undefined); }}/>
        <TextField label="Đến ngày báo giá" type="date" size="small" value={through} slotProps={{ inputLabel: { shrink: true } }}
          onChange={event => { setThrough(event.target.value); page(0); select(undefined); }}/>
      </Stack>
      {!validPeriod && <Alert severity="warning">Ngày kết thúc phải bằng hoặc sau ngày bắt đầu.</Alert>}
      {materials.error instanceof ProcurementError && materials.error.status === 404
        ? <Alert severity="warning" action={<Button color="inherit" onClick={() => void materials.refetch()}>Tải lại</Button>}>
          Không mở được bảng tổng hợp giá. Kiểm tra phạm vi dự án và phiên bản API đang chạy.
        </Alert>
        : <Pending loading={validPeriod && materials.isPending} error={materials.error} retry={() => void materials.refetch()}/>}
      {materials.data && <>
        <Register sticky title="Giá theo vật tư" rows={materials.data.items} rowKey={row => JSON.stringify([row.code, row.unit])}
          headings={['Mã vật tư', 'Nội dung', 'ĐVT', 'Lần báo giá', 'Giá thấp nhất', 'NCC / ngày giá thấp nhất', 'Giá chọn gần nhất', 'NCC / ngày chọn', 'Chênh lệch', 'Giá chọn TB']}
          render={row => [
            <DetailButton key="code" onClick={() => { select(row); detailPage(0); choose(false); }}>{row.code}</DetailButton>,
            row.description, row.unit, number(row.quotes), money(row.minimum), row.minimumSupplier + ' · ' + historyDate(row.minimumDate),
            money(row.latestSelected), row.latestSupplier ? row.latestSupplier + ' · ' + historyDate(row.latestDate) : '—',
            row.latestSelected == null ? '—' : number((row.latestSelected - row.minimum) / row.minimum * 100) + '%', money(row.selectedAverage),
          ]}/>
        <Pagination count={materials.data.count} offset={offset} change={page}/>
      </>}
    </Section>}
    <DetailDrawer open={Boolean(eligible && active)} close={() => select(undefined)} title={active?.code ?? 'Lịch sử giá'} subtitle={active?.description} wide>
      <FormControlLabel label="Chỉ phương án được chọn" control={<Checkbox checked={selectedOnly}
        onChange={event => { choose(event.target.checked); detailPage(0); }}/>}/>
      <FormControlLabel label="Sắp xếp mới nhất trước" control={<Checkbox checked={chronological}
        onChange={event => { setChronological(event.target.checked); detailPage(0); }}/>}/>
      {chartRows.length > 0 && <Section title="Đơn giá theo thời gian · trang hiện tại">
        {chartRows.map(row => <Stack key={row.id + row.proposalLineId} gap={.25}>
          <Typography variant="caption">{historyDate(row.recordedAt)} · {row.supplierSnapshot} · {money(row.unitPrice)}</Typography>
          <Box aria-hidden sx={{ height: 5, width: (row.unitPrice / maximum * 100) + '%', bgcolor: row.selected ? 'primary.main' : 'action.selected', borderRadius: 1 }}/>
        </Stack>)}
      </Section>}
      <Pending loading={Boolean(active) && prices.isPending} error={prices.error} retry={() => void prices.refetch()}/>
      {prices.data && <><Register title="Lịch sử giá" rows={prices.data.items} rowKey={row => row.id + row.proposalLineId}
        headings={['Dự án', 'Đề xuất', 'Nhà cung cấp', 'ĐVT', 'Đơn giá trước VAT', 'Ngày', 'Lựa chọn']}
        render={row => [names.get(row.projectId),
          row.proposalId && permits(projects.find(project => project.id === row.projectId), 'proposal.read') ?
            procLink('/procurement/proposals/' + row.proposalId + query({ project: row.projectId, revision: row.proposalRevisionId, tab: 'quote' }), row.proposalNumber ?? 'Mở đề xuất', true)
            : row.proposalNumber, row.supplierSnapshot, row.unit, money(row.unitPrice), historyDate(row.recordedAt), row.selected ? 'Được chọn' : '']}/>
        <Pagination count={prices.data.count} offset={detailOffset} change={detailPage}/></>}
    </DetailDrawer>
  </Stack>;
}

interface BonusReport {
  rate: number; revision: number; completed: number; pending: number; total: number; unresolved: number;
  groups: { id: string; name: string; completed: number; pending: number; amount: number }[];
  items: { evaluation: string; proposal: string; businessNumber: string; supplier: string; completedOn: string | null; lines: number; received: number }[];
}
interface ApprovalMetric {
  id: string; name: string; completed: number; proposals: number; quotations: number; average: number; longest: number;
  late: number; pending: number; lateWaiting: number; rating: string;
}
function localMonth() {
  return new Intl.DateTimeFormat('sv-SE', { timeZone: 'Asia/Ho_Chi_Minh', year: 'numeric', month: '2-digit' }).format(new Date());
}
function ApprovalPeriod({ project }: { project: Project }) {
  const [month, setMonth] = useState(localMonth);
  const [mine, setMine] = useState(false);
  const result = useProcurement<{ items: ApprovalMetric[] }>(month ?
    '/projects/' + project.id + '/reports/approval-period' + query({ month, mine }) : null);
  const hours = (value: number) => number(Math.round(value * 10) / 10);
  return <Section title="Thời gian ký duyệt theo tháng">
    <Stack className="no-print" direction={{ xs: 'column', sm: 'row' }} gap={2} flexWrap="wrap">
      <TextField label="Tháng ký duyệt" size="small" type="month" value={month} onChange={e => setMonth(e.target.value)}
        slotProps={{ inputLabel: { shrink: true } }}/>
      <FormControlLabel label="Chỉ bước ký của tôi" control={<Checkbox checked={mine} onChange={e => setMine(e.target.checked)}/>}/>
    </Stack>
    <Typography variant="body2">Tính từ khi hồ sơ đến lượt người ký. Ngưỡng theo dõi chậm là 24 giờ.</Typography>
    <Pending loading={Boolean(month) && result.isPending} error={result.error}/>
    {result.data && <Register title="Chỉ số thời gian ký" rows={result.data.items} rowKey={row => row.id}
      headings={['Người ký', 'Đã xử lý', 'ĐX / PĐG', 'Trung bình (giờ)', 'Lâu nhất (giờ)', 'Sau 24 giờ', 'Đang chờ', 'Chờ quá 24 giờ', 'Đánh giá']}
      render={row => [row.name, row.completed, row.proposals + ' / ' + row.quotations, row.completed ? hours(row.average) : '—',
        hours(row.longest), row.late, row.pending, row.lateWaiting, row.rating]}/>}
  </Section>;
}
function OrderBonus({ project }: { project: Project }) {
  const session = useSession();
  const [month, setMonth] = useState(localMonth);
  const [mine, setMine] = useState(false);
  const root = '/projects/' + project.id;
  const result = useProcurement<BonusReport>(month ? root + '/reports/order-bonus' + query({ month, mine }) : null);
  const data = result.data;
  const configure = permits(project, 'business_config.write', true) && ['director', 'admin'].includes(session.data?.user.role ?? '');
  return <Section title="Thưởng đơn hàng hoàn thành" anchor="project-order-bonus">
    <Stack className="no-print" direction={{ xs: 'column', sm: 'row' }} gap={2} flexWrap="wrap" alignItems={{ sm: 'center' }}>
      <TextField label="Tháng tính thưởng" size="small" type="month" value={month} onChange={e => setMonth(e.target.value)}
        slotProps={{ inputLabel: { shrink: true } }}/>
      <FormControlLabel label="Đơn tôi phụ trách" control={<Checkbox checked={mine} onChange={e => setMine(e.target.checked)}/>}/>
      <Button type="button" disabled={!data} variant="outlined" onClick={() => window.print()}>In báo cáo</Button>
    </Stack>
    <Pending loading={Boolean(month) && result.isPending} error={result.error}/>
    {data && <>
      <Typography>{month} · {data.completed} đơn hoàn thành · {data.pending} đơn chờ nhận đủ · Tổng thưởng {money(data.total)}</Typography>
      <Typography variant="body2">Tháng tính theo lần xác nhận nhận hàng cuối cùng. Đơn giá hiện hành {money(data.rate)} mỗi bảng giá đã duyệt và nhận đủ.</Typography>
      {data.unresolved > 0 && <Alert severity="warning">Có {data.unresolved} bảng giá chồng dòng cần đối soát trước khi tính thưởng.</Alert>}
      <Register sortable title="Thưởng theo người phụ trách" rows={data.groups} rowKey={row => row.id} headings={['Người mua', 'Hoàn thành', 'Chờ nhận đủ', 'Tiền thưởng']}
        render={row => [row.name, row.completed, row.pending, money(row.amount)]}/>
      <Register title="Chi tiết đơn tính thưởng" rows={data.items} rowKey={row => row.evaluation}
        headings={['Đề xuất', 'Nhà cung cấp', 'Ngày hoàn thành', 'Vật tư đã nhận']}
        render={row => [<ProposalReference key="proposal" id={row.proposal} tab="quote" label={row.businessNumber ?? 'Xem đề xuất'}/>,
          row.supplier, date(row.completedOn), row.received + '/' + row.lines]}/>
      {configure && <Stack className="no-print"><BonusRate key={data.revision} root={root} report={data}/></Stack>}
    </>}
  </Section>;
}

function BonusRate({ root, report }: { root: string; report: BonusReport }) {
  const [rate, setRate] = useState(String(report.rate));
  return <CommandForm label="Lưu đơn giá thưởng" inline disabled={rate === '' || Number(rate) < 0}
    request={() => ({ path: root + '/configuration/order-bonus', method: 'PUT', body: { rate: Number(rate), expectedRevision: report.revision } })}>
    <DecimalField label="Đơn giá thưởng / đơn hàng (VND)" size="small" value={rate} change={value => setRate(value)}
      min={0}/>
  </CommandForm>;
}
