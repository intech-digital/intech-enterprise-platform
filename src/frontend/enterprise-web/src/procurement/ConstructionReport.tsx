import { useState } from 'react';
import { Alert, Box, Button, Chip, LinearProgress, Stack, Typography } from '@mui/material';
import { permits, query, useProcurement } from './api';
import { ExportButton, PageHeader, Pending, Pick, Register, Section, choice, date, money, number } from './shared';
import { stages } from './timelineLabels';
import { ProposalReference } from './Proposals';
import { StatTile, TileGrid } from '../ui';
import { useProcurementContext } from './Workspace';

interface Requester {
  authorId: string | null; author: string; projects: string[]; count: number; urgent: number; rate: number;
  near: number; late: number; averageLead: number | null; outside: number; loss: number | null; awaitingReceipt: number; grade: string;
}
interface Order {
  id: string; projectId: string; project: string; number: string | null; author: string; authorId: string | null; date: string | null;
  neededOn: string | null; lead: number | null; explicitlyUrgent: boolean; stage: keyof typeof stages;
}
interface Result {
  count: number; urgent: number; averageLead: number | null; loss: number | null; awaitingReceipt: number; groups: Requester[]; orders: Order[];
  months?: { month: string; count: number; urgent: number }[];
}
const ProjectNames = ({ names }: { names: string[] }) => names.length <= 3 ? <>{names.join(', ')}</>
  : <Box component="details" sx={{ minWidth: 220 }}><Box component="summary" sx={{ cursor: 'pointer' }}>{names.length} dự án</Box>{names.join(', ')}</Box>;
const monthValue = (day: Date) => day.toISOString().slice(0, 7);

export default function ConstructionReport() {
  const { project, projects, company, unit, projectType } = useProcurementContext();
  const day = new Intl.DateTimeFormat('sv-SE', { timeZone: 'Asia/Ho_Chi_Minh', year: 'numeric', month: '2-digit' }).format(new Date());
  const [month, setMonth] = useState(day);
  const [author, setAuthor] = useState('');
  const years = Array.from({ length: 12 }, (_, index) => {
    const [year, month] = day.split('-').map(Number);
    return monthValue(new Date(Date.UTC(year, month - index - 1, 1)));
  });
  const [year, period] = month.split('-').map(Number);
  const fromDate = month ? month + '-01' : '';
  const toDate = month ? new Date(Date.UTC(year, period, 0)).toISOString().slice(0, 10) : '';
  const readable = (project ? [project] : projects).filter(row => permits(row, 'report.read', true) && permits(row, 'proposal.read'));
  const canRead = readable.length > 0;
  const canExport = readable.some(row => permits(row, 'report.export', true));
  const filters = { projectId: project?.id, companyId: company, unitId: unit, projectType, fromDate, toDate };
  const result = useProcurement<{ asOf: string; summary: { construction: Result } }>(canRead
    ? '/reports/dashboard' + query({ ...filters, construction: true }) : null);
  const summary = result.data?.summary.construction;
  const months = summary?.months ?? [];
  const peak = Math.max(1, ...months.map(row => row.count));
  return <Stack gap={2}>
    <PageHeader title="Báo cáo thi công" actions={summary && <>
      <Button variant="outlined" onClick={() => window.print()}>In báo cáo</Button>
      {canExport && <ExportButton path={'/reports/construction/export' + query({ ...filters, urgentAuthorId: author })} name="Bao cao thi cong.xlsx"/>}
    </>}>
      {result.data && 'Số liệu ngày ' + date(result.data.asOf)}
    </PageHeader>
    {!canRead ? <Alert severity="info">Bạn chưa được cấp quyền xem báo cáo thi công.</Alert> : <>
      <Stack direction={{ xs: 'column', sm: 'row' }}>
        <Pick label="Tháng" value={month} set={value => { setMonth(value); setAuthor(''); }}
          choices={years.map(item => choice(item, item.slice(5) + '/' + item.slice(0, 4)))} all="Tất cả"/>
      </Stack>
      <Pending loading={result.isPending} error={result.error} retry={() => void result.refetch()}/>
      {summary && <>
        <TileGrid label="Tổng hợp thi công">
          {[
            ['Đơn đề xuất', number(summary.count)], ['Đơn gấp / sát ngày', number(summary.urgent)], ['Đặt trước trung bình', summary.averageLead == null ? '—' : summary.averageLead.toLocaleString('vi-VN', { maximumFractionDigits: 1 }) + ' ngày'],
            ['Chi phí thất thoát', money(summary.loss)], ['Chưa xác nhận nhận hàng', number(summary.awaitingReceipt)],
          ].map(([label, value]) => <StatTile minor key={label} label={label} value={value}/>)}
        </TileGrid>
        {months.length > 1 && <Section title="Đề xuất theo tháng">
          <Register title="Tổng đơn và đơn gấp theo tháng" rows={months} rowKey={row => row.month}
            headings={['Tháng', 'Đơn đề xuất', 'Đơn gấp / sát ngày']}
            render={row => [row.month.slice(5, 7) + '/' + row.month.slice(0, 4),
              <Stack gap={.5} sx={{ minWidth: 140 }}>
                <Typography variant="body2">{number(row.count)}</Typography>
                <LinearProgress aria-hidden variant="determinate" value={100 * row.count / peak}/>
              </Stack>,
              <Stack gap={.5} sx={{ minWidth: 140 }}>
                <Typography variant="body2">{number(row.urgent)}</Typography>
                <LinearProgress aria-hidden variant="determinate" color="warning" value={100 * row.urgent / peak}/>
              </Stack>]}/>
        </Section>}
        <Section title="Theo giám sát / người đề xuất">
          <Register sortable sticky title="Theo giám sát / người đề xuất" rows={summary.groups} rowKey={row => row.authorId ?? row.author}
            headings={['Người đề xuất', 'Dự án', 'Số đơn', 'Đơn gấp', 'Tỷ lệ gấp', 'Sát ngày (0–3 ngày)', 'Đề xuất sau ngày cần',
              'Đặt trước TB (ngày)', 'Vượt / ngoài ĐM', 'Chi phí thất thoát (đ)', 'Chưa xác nhận', 'Đánh giá']}
            render={row => [row.author, <ProjectNames names={row.projects}/>, number(row.count), number(row.urgent),
              <Stack key="rate" gap={.5} sx={{ minWidth: 72 }}>
                <LinearProgress color={row.rate >= .5 ? 'error' : row.rate >= .25 ? 'warning' : 'primary'}
                  variant="determinate" value={row.rate * 100} aria-label={'Tỷ lệ gấp của ' + row.author}/>
                <Typography variant="caption">{number(Math.round(row.rate * 100))}%</Typography>
              </Stack>, number(row.near), number(row.late), number(row.averageLead == null ? null : Math.round(row.averageLead * 10) / 10), number(row.outside), money(row.loss), number(row.awaitingReceipt),
              <Chip key="grade" size="small" variant="outlined" color={row.grade === 'Tốt' ? 'success' : row.grade === 'Cần chú ý' ? 'warning' : 'error'} label={row.grade}/>]}/>
        </Section>
        <Section title="Danh sách đơn gấp / sát ngày">
          <Pick label="Lọc đơn gấp theo người đề xuất" value={author} set={setAuthor} all="Tất cả"
            choices={summary.groups.flatMap(row => row.authorId ? [choice(row.authorId, row.author)] : [])}/>
          <Register sortable sticky title="Danh sách đơn gấp / sát ngày" rows={summary.orders.filter(row => !author || row.authorId === author)} rowKey={row => row.id}
            headings={['Đề xuất', 'Dự án', 'Người đề xuất', 'Ngày đề xuất', 'Ngày cần', 'Đặt trước', 'Ưu tiên', 'Đang ở khâu']}
            render={row => [<ProposalReference key="proposal" id={row.id} label={row.number ?? 'Xem đề xuất'}/>,
              row.project, row.author, date(row.date), date(row.neededOn), row.lead != null && row.lead < 0 ? `trễ ${-row.lead} ngày` : number(row.lead),
              row.explicitlyUrgent ? 'Cao' : 'Thường', stages[row.stage]]}/>
        </Section>
      </>}
    </>}
  </Stack>;
}
