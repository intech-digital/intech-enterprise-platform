import { useState } from 'react';
import { Alert, Paper, Stack, Typography } from '@mui/material';
import { permits, query, useProcurement } from './api';
import { PageHeader, Pending, Pick, Register, Section, choice, date, money, number, procLink } from './shared';
import { stages } from './Timeline';
import { useProcurementContext } from './Workspace';

interface Requester {
  authorId: string | null; author: string; projects: string[]; count: number; urgent: number; rate: number;
  near: number; late: number; averageLead: number | null; outside: number; loss: number | null; awaitingReceipt: number; grade: string;
}
interface Order {
  id: string; projectId: string; project: string; number: string | null; author: string; date: string | null;
  neededOn: string | null; lead: number | null; explicitlyUrgent: boolean; stage: keyof typeof stages;
}
interface Result { count: number; urgent: number; averageLead: number | null; loss: number | null; awaitingReceipt: number; groups: Requester[]; orders: Order[] }
const monthValue = (day: Date) => day.toISOString().slice(0, 7);

export default function ConstructionReport() {
  const { project, projects, company, unit, projectType } = useProcurementContext();
  const day = new Intl.DateTimeFormat('sv-SE', { timeZone: 'Asia/Ho_Chi_Minh', year: 'numeric', month: '2-digit' }).format(new Date());
  const [month, setMonth] = useState(day);
  const years = Array.from({ length: 12 }, (_, index) => {
    const [year, month] = day.split('-').map(Number);
    return monthValue(new Date(Date.UTC(year, month - index - 1, 1)));
  });
  const [year, period] = month.split('-').map(Number);
  const fromDate = month ? month + '-01' : '';
  const toDate = month ? new Date(Date.UTC(year, period, 0)).toISOString().slice(0, 10) : '';
  const canRead = (project ? [project] : projects).some(row => permits(row, 'report.read', true) && permits(row, 'proposal.read'));
  const result = useProcurement<{ asOf: string; summary: { construction: Result } }>(canRead ? '/reports/dashboard' + query({
    projectId: project?.id, companyId: company, unitId: unit, projectType, fromDate, toDate, construction: true,
  }) : null);
  const summary = result.data?.summary.construction;
  return <Stack gap={2}>
    <PageHeader title="Báo cáo thi công">{result.data && 'Số liệu ngày ' + date(result.data.asOf)}</PageHeader>
    {!canRead ? <Alert severity="info">Bạn chưa được cấp quyền xem báo cáo thi công.</Alert> : <>
      <Pick label="Tháng" value={month} set={setMonth} choices={years.map(item => choice(item, item.slice(5) + '/' + item.slice(0, 4)))} all="Tất cả"/>
      <Pending loading={result.isPending} error={result.error} retry={() => void result.refetch()}/>
      {summary && <>
        <Stack direction={{ xs: 'column', md: 'row' }} flexWrap="wrap" gap={1}>
          {[
            ['Đơn đề xuất', summary.count], ['Đơn gấp / sát ngày', summary.urgent], ['Đặt trước trung bình', number(summary.averageLead)],
            ['Chi phí thất thoát', money(summary.loss)], ['Chưa xác nhận nhận hàng', summary.awaitingReceipt],
          ].map(([label, value]) => <Paper variant="outlined" key={label} sx={{ p: 1.5, flex: '1 1 150px' }}>
            <Typography variant="body2">{label}</Typography><Typography variant="h6">{value}</Typography>
          </Paper>)}
        </Stack>
        <Section title="Theo giám sát / người đề xuất">
          <Register title="Theo giám sát / người đề xuất" rows={summary.groups} rowKey={row => row.authorId ?? row.author}
            headings={['Người đề xuất', 'Dự án', 'Số đơn', 'Đơn gấp', 'Tỷ lệ gấp', 'Sát ngày (0–3 ngày)', 'Đề xuất sau ngày cần',
              'Đặt trước TB (ngày)', 'Vượt / ngoài ĐM', 'Chi phí thất thoát (đ)', 'Chưa xác nhận', 'Đánh giá']}
            render={row => [row.author, row.projects.join(', '), row.count, row.urgent, Math.round(row.rate * 100) + '%', row.near,
              row.late, number(row.averageLead), row.outside, money(row.loss), row.awaitingReceipt, row.grade]}/>
        </Section>
        <Section title="Danh sách đơn gấp / sát ngày">
          <Register title="Danh sách đơn gấp / sát ngày" rows={summary.orders} rowKey={row => row.id}
            headings={['Đề xuất', 'Dự án', 'Người đề xuất', 'Ngày đề xuất', 'Ngày cần', 'Đặt trước', 'Ưu tiên', 'Đang ở khâu']}
            render={row => [procLink('/procurement/proposals/' + row.id + query({ project: row.projectId, view: 'control' }), row.number ?? 'Xem đề xuất'),
              row.project, row.author, date(row.date), date(row.neededOn), row.lead != null && row.lead < 0 ? `trễ ${-row.lead} ngày` : number(row.lead),
              row.explicitlyUrgent ? 'Cao' : 'Thường', stages[row.stage]]}/>
        </Section>
      </>}
    </>}
  </Stack>;
}
