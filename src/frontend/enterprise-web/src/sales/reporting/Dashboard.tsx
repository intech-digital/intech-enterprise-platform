import { useSearchParams } from 'react-router-dom';
import { Alert } from '@mui/material';
import { useSession } from '../../session';
import { BarList, ChartCard, DashboardHeader, DashboardLayout, KpiCard, KpiGrid, openReport, WorkQueue, type Tone } from '../../ui';
import { queryString, salesError, useSalesQuery } from '../api';
import type { Dashboard as DashboardData, Page } from '../contracts';
import { businessDate, compactMoney, fromMoneyCents, money, moneyCents, vietnamToday } from '../money';
import { QueryState, stageLabels, useNames } from '../shared';
import DashboardFilters from './DashboardFilters';
import { DashboardReports, reportId } from './DashboardReports';
export { default as ReportFilters } from './ReportFilters';

type Action = { id: string; name: string; ownerId: string; nextAction: string; nextDate: string | null; closeDate: string | null; overdueFollowup: boolean; overdueClose: boolean; inactive: boolean };
const openStages = ['moi', 'khao_sat', 'bao_gia', 'cham_soc', 'thuong_thao', 'ket_thuc'];
const sum = (values: string[]) => values.reduce((total, value) => total + moneyCents(value), 0n);

export function useDashboard() {
  const [params] = useSearchParams();
  const today = vietnamToday();
  const filters = { year: params.get('year') || today.slice(0, 4), month: params.get('month') || today.slice(5, 7), companyId: params.get('companyId'), businessUnitId: params.get('businessUnitId'), ownerId: params.get('ownerId') };
  return useSalesQuery<DashboardData>(['dashboard', filters], '/dashboard' + queryString(filters), true, false, key => key[2] === 'dashboard');
}
const useScope = () => {
  const [params] = useSearchParams();
  return { companyId: params.get('companyId'), businessUnitId: params.get('businessUnitId'), ownerId: params.get('ownerId') };
};

export default function Dashboard({ mode = 'dashboard' }: { mode?: 'dashboard' | 'reports' }) {
  const query = useDashboard();
  const scope = useScope();
  const data = query.data;
  const reports = mode === 'reports';
  return <DashboardLayout busy={query.isPlaceholderData}
    header={<DashboardHeader title={reports ? 'Báo cáo kinh doanh' : 'Tổng quan kinh doanh'} refresh={query.refetch} refreshing={query.isRefetching && !query.isPlaceholderData}/>}
    filters={<DashboardFilters/>}
    kpis={<><QueryState pending={query.isPending} error={query.error} retry={query.refetch}/>{data && (reports ? <ReportFigures data={data}/> : <Figures data={data} scope={scope}/>)}</>}
    sections={data && <><DashboardReports data={data} scope={scope} expanded={reports}/>
      {reports && <Alert severity="info">Đây là báo cáo dữ liệu kinh doanh. Cấu hình lịch gửi và người nhận cần quyền quản lý.</Alert>}</>}>
    {data && !reports && <Priorities data={data} scope={scope}/>}
  </DashboardLayout>;
}

type Scope = ReturnType<typeof useScope>;
const useActions = (kind: 'over' | 'due', scope: Scope) => useSalesQuery<Page<Action>>(['dashboard-actions', kind, scope], '/actions' + queryString({ ...scope, kind, size: 5 }));
const stageCount = (data: DashboardData, stage: string) => data.stages.find(row => row.key === stage)?.count ?? 0;

function Figures({ data, scope }: { data: DashboardData; scope: Scope }) {
  const over = useActions('over', scope).data?.total;
  const due = useActions('due', scope).data?.total;
  const waiting = stageCount(data, 'ket_thuc');
  // Same records as the list it opens: everything not yet won, lost or dropped.
  const open = openStages.reduce((total, stage) => total + stageCount(data, stage), 0);
  const openValue = fromMoneyCents(sum([data.activePipeline, data.waitingValue]));
  const actual = sum(data.salespeople.map(row => row.ytdActual));
  const target = sum(data.salespeople.map(row => row.ytdTarget));
  // The yearly figure counts deals with a recorded win date; the revenue page also places the others by their last stage date.
  const undated = sum(data.salespeople.map(row => row.yearActual)) - moneyCents(data.explicitWonYear);
  const thisYear = Number(vietnamToday().slice(0, 4));
  const period = undated !== 0n ? null : data.year === thisYear ? 'year' : data.year === thisYear - 1 ? 'previous-year' : null;
  const alerts = '/sales/alerts' + queryString(scope);
  const tone = (count: number | undefined, value: Tone) => count ? value : undefined;
  return <KpiGrid label="Chỉ số kinh doanh" columns={6}>
    <KpiCard label="Đang mở" value={compactMoney(openValue)} exact={money(openValue)} unit={open + ' cơ hội'} note={waiting ? `Gồm ${waiting} chờ xác nhận` : 'Mọi giai đoạn đang theo'}
      to={'/sales/opportunities' + queryString({ ...scope, activeOnly: true, sort: 'value' })}/>
    <KpiCard label="Chờ xác nhận" value={compactMoney(data.waitingValue)} exact={money(data.waitingValue)} unit={waiting + ' cơ hội'} note="Cần chốt Trúng hoặc Mất" tone={tone(waiting, 'warning')}
      to={'/sales/opportunities' + queryString({ ...scope, stage: 'ket_thuc' })}/>
    <KpiCard label={'Trúng năm ' + data.year} value={compactMoney(data.explicitWonYear)} exact={money(data.explicitWonYear)} tone="success"
      note={undated > 0n ? `${compactMoney(fromMoneyCents(undated))} thiếu ngày trúng` : `Tháng ${data.month}: ${compactMoney(data.wonValue)}`}
      {...(period ? { to: '/sales/results' + queryString({ ...scope, period }) } : { onClick: () => openReport(reportId.people) })}/>
    <KpiCard label={`Chỉ tiêu đến T${data.month}/${data.year}`} unit="đã đạt" value={target ? (Number(actual * 1000n / target) / 10).toLocaleString('vi-VN') + '%' : '—'}
      note={target ? `${compactMoney(fromMoneyCents(actual))} / ${compactMoney(fromMoneyCents(target))}` : 'Chưa đặt chỉ tiêu'} onClick={() => openReport(reportId.people)}/>
    <KpiCard label="Quá hạn" value={over ?? '—'} unit="cơ hội" note="Tính đến hôm nay" tone={tone(over, 'danger')} to={alerts}/>
    <KpiCard label="Sắp đến hạn" value={due ?? '—'} unit="cơ hội" note="Theo ngưỡng của đơn vị" tone={tone(due, 'info')} to={alerts}/>
  </KpiGrid>;
}

function ReportFigures({ data }: { data: DashboardData }) {
  return <KpiGrid label="Chỉ số báo cáo" columns={4}>
    <KpiCard label="Khách hàng" value={data.customerCount} note="Hiện tại"/>
    <KpiCard label="Giá trị đang theo" value={compactMoney(data.activePipeline)} exact={money(data.activePipeline)} note="Hiện tại, không gồm chờ xác nhận"/>
    <KpiCard label={`Trúng tháng ${data.month}/${data.year}`} value={compactMoney(data.wonValue)} exact={money(data.wonValue)} note={`${data.won} cơ hội · ${data.lost} cơ hội mất`}/>
    <KpiCard label="Tỷ lệ trúng" value={data.winRate == null ? '—' : data.winRate + '%'} note={`Trúng / (Trúng + Mất) trong tháng ${data.month}`}/>
  </KpiGrid>;
}

function Priorities({ data, scope }: { data: DashboardData; scope: Scope }) {
  const names = useNames();
  const role = useSession().data?.user.role;
  const over = useActions('over', scope);
  const due = useActions('due', scope);
  const total = openStages.reduce((sum, stage) => sum + stageCount(data, stage), 0);
  const rows = [...over.data?.items ?? [], ...(due.data?.items ?? []).filter(row => !over.data?.items.some(item => item.id === row.id))].slice(0, 5);
  const failed = over.error ?? due.error;
  const pipeline = <ChartCard key="pipeline" title="Pipeline theo giai đoạn" note={`${total} cơ hội hiện tại. Độ dài theo số cơ hội.`}>
    <BarList label="Pipeline theo giai đoạn" bars={openStages.map(stage => {
      const row = data.stages.find(item => item.key === stage);
      return { key: stage, label: stageLabels[stage], value: row?.count ?? 0, tone: stage === 'ket_thuc' ? 'warning' : undefined, title: money(row?.value ?? '0'),
        text: <>{row?.count ?? 0} · {compactMoney(row?.value ?? '0')}</>, to: '/sales/opportunities' + queryString({ ...scope, stage }) };
    })}/>
  </ChartCard>;
  const work = <WorkQueue key="work" title="Việc cần làm ngay" pending={over.isPending || due.isPending} error={failed ? salesError(failed) : undefined}
    retry={() => { void over.refetch(); void due.refetch(); }} empty="Không có cơ hội quá hạn hoặc sắp đến hạn."
    items={rows.map(row => {
      const late = row.overdueClose || row.overdueFollowup || row.inactive;
      return { key: row.id, title: row.name, detail: `${names.person(row.ownerId)} · ${businessDate(row.nextDate || row.closeDate)} · ${row.nextAction || 'Chưa có kế hoạch'}`,
        badge: late ? 'Quá hạn' : 'Sắp đến hạn', tone: late ? 'danger' : 'warning', to: '/sales/opportunities/' + row.id + queryString(scope).replace(/^\?$/, '') };
    })}/>;
  // Whoever follows deals starts from the work; whoever oversees starts from the pipeline. The figures are the same.
  return role === 'sale' ? <>{work}{pipeline}</> : <>{pipeline}{work}</>;
}
