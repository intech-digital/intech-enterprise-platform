import { useState } from 'react';
import { Alert, Button, Checkbox, FormControlLabel, Stack, TextField, Typography } from '@mui/material';
import { useSearchParams } from 'react-router-dom';
import { useSession } from '../session';
import { permits, query, useProcurement, type Page, type Project } from './api';
import { ProgressReport } from './Dashboard';
import { CommandForm, PageHeader, Pagination, Pending, Register, Section, date, money, number, procLink } from './shared';
import { useProcurementContext } from './Workspace';

interface Price { id: string; proposalLineId: string; projectId: string; supplierSnapshot: string; unitPrice: number; unit: string; recordedAt: string; selected: boolean }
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
  const [material, setMaterial] = useState('');
  const [search, find] = useState('');
  const [selectedOnly, choose] = useState(false);
  const [offset, page] = useState(0);
  const eligible = (project ? [project] : projects).some(row => permits(row, 'price.read') && permits(row, 'evaluation.read'))
  const prices = useProcurement<Page<Price>>(eligible && search ? '/reports/price-history' + query({ projectId: project?.id,
    companyId: company, unitId: unit, projectType, materialCode: search, selectedOnly, offset }) : null);
  const names = new Map(projects.map(row => [row.id, row.name]));
  return <Stack gap={2}><PageHeader title="Lịch sử giá"/>
    {!eligible && <Alert severity="info">Bạn chưa được cấp quyền xem lịch sử giá trong phạm vi này.</Alert>}
    {eligible && <Section title="Lịch sử giá vật tư">
      <Stack component="form" onSubmit={e => { e.preventDefault(); find(material.trim()); page(0); }} direction={{ xs: 'column', sm: 'row' }} gap={1}>
        <TextField label="Mã vật tư" size="small" value={material} onChange={e => setMaterial(e.target.value)} required/>
        <FormControlLabel label="Chỉ phương án được chọn" control={<Checkbox checked={selectedOnly} onChange={e => { choose(e.target.checked); page(0); }}/>}/>
        <Button type="submit" variant="outlined">Tra lịch sử giá</Button>
      </Stack>
      <Pending loading={Boolean(search) && prices.isPending} error={prices.error}/>
      {prices.data && <><Register title="Lịch sử giá" rows={prices.data.items} rowKey={row => row.id + row.proposalLineId}
        headings={['Công trình', 'Nhà cung cấp', 'ĐVT', 'Đơn giá trước VAT', 'Ngày', 'Lựa chọn']}
        render={row => [names.get(row.projectId), row.supplierSnapshot, row.unit, money(row.unitPrice), date(row.recordedAt), row.selected ? 'Được chọn' : '']}/>
        <Pagination count={prices.data.count} offset={offset} change={page}/></>}
    </Section>}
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
    <Stack className="no-print" direction={{ xs: 'column', sm: 'row' }} gap={1}>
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
  return <Section title="Thưởng đơn hàng hoàn thành">
    <Stack className="no-print" direction={{ xs: 'column', sm: 'row' }} gap={1} alignItems={{ sm: 'center' }}>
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
      <Register title="Thưởng theo người phụ trách" rows={data.groups} rowKey={row => row.id} headings={['Người mua', 'Hoàn thành', 'Chờ nhận đủ', 'Tiền thưởng']}
        render={row => [row.name, row.completed, row.pending, money(row.amount)]}/>
      <Register title="Chi tiết đơn tính thưởng" rows={data.items} rowKey={row => row.evaluation}
        headings={['Đề xuất', 'Nhà cung cấp', 'Ngày hoàn thành', 'Vật tư đã nhận']}
        render={row => [procLink('/procurement/proposals/' + row.proposal + query({ project: project.id, tab: 'quote' }), row.businessNumber ?? 'Xem đề xuất'),
          row.supplier, date(row.completedOn), row.received + '/' + row.lines]}/>
      {configure && <Stack className="no-print"><BonusRate key={data.revision} root={root} report={data}/></Stack>}
    </>}
  </Section>;
}

function BonusRate({ root, report }: { root: string; report: BonusReport }) {
  const [rate, setRate] = useState(String(report.rate));
  return <CommandForm label="Lưu đơn giá thưởng" inline disabled={rate === '' || Number(rate) < 0}
    request={() => ({ path: root + '/configuration/order-bonus', method: 'PUT', body: { rate: Number(rate), expectedRevision: report.revision } })}>
    <TextField label="Đơn giá thưởng / đơn hàng (VND)" size="small" type="number" value={rate} onChange={e => setRate(e.target.value)}
      slotProps={{ htmlInput: { min: 0, step: 'any' } }}/>
  </CommandForm>;
}
