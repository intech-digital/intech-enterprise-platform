import { useSearchParams } from 'react-router-dom';
import { Alert, Box, ButtonBase, Stack, ToggleButton, ToggleButtonGroup, Typography } from '@mui/material';
import { useSession } from '../../session';
import { useState } from 'react';
import { ChartCard, color, ColumnChart, DashboardHeader, DashboardLayout, DonutChart, HorizontalBarChart, KpiCard, KpiGrid, RadialProgress, series, Sparkline, tones, useOpenReport, WorkQueue, type Tone } from '../../ui';
import { queryString, salesError, useSalesQuery } from '../api';
import type { Dashboard as DashboardData, Page } from '../contracts';
import { businessDate, compactMoney, fromMoneyCents, money, moneyCents, vietnamToday } from '../money';
import { QueryState, stageLabels, useNames } from '../shared';
import DashboardFilters from './DashboardFilters';
import { ContactArea, contactMonths, monthNames } from './ContactArea';
import { DashboardReports, reportId } from './DashboardReports';
import { reached, useMonthly } from './monthly';
export { default as ReportFilters } from './ReportFilters';

type Action = { id: string; name: string; ownerId: string; nextAction: string; nextDate: string | null; closeDate: string | null; overdueFollowup: boolean; overdueClose: boolean; inactive: boolean };
const openStages = ['moi', 'khao_sat', 'bao_gia', 'cham_soc', 'thuong_thao', 'ket_thuc'];
const sum = (values: string[]) => values.reduce((total, value) => total + moneyCents(value), 0n);
const share = (actual: bigint, target: bigint) => target ? Number(actual * 1000n / target) / 10 : null;
const short = (cents: bigint) => compactMoney(fromMoneyCents(cents));
const axisMoney = (value: number) => compactMoney(String(Math.round(value)));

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
  const monthly = useMonthly(reports ? undefined : data, scope);
  return <DashboardLayout busy={query.isPlaceholderData}
    header={<DashboardHeader title={reports ? 'Báo cáo kinh doanh' : 'Tổng quan kinh doanh'} refresh={query.refetch} refreshing={query.isRefetching && !query.isPlaceholderData}/>}
    filters={<DashboardFilters/>}
    kpis={<><QueryState pending={query.isPending} error={query.error} retry={query.refetch}/>{data && (reports ? <ReportFigures data={data}/> : <Figures data={data} scope={scope} monthly={monthly}/>)}</>}
    sections={data && <><DashboardReports data={data} scope={scope} expanded={reports}/>
      {reports && <Alert severity="info">Đây là báo cáo dữ liệu kinh doanh. Cấu hình lịch gửi và người nhận cần quyền quản lý.</Alert>}</>}>
    {data && !reports && <Analysis data={data} scope={scope} monthly={monthly}/>}
  </DashboardLayout>;
}

type Scope = ReturnType<typeof useScope>;
type Monthly = ReturnType<typeof useMonthly>;
const useActions = (kind: 'over' | 'due', scope: Scope) => useSalesQuery<Page<Action>>(['dashboard-actions', kind, scope], '/actions' + queryString({ ...scope, kind, size: 5 }));
const stageCount = (data: DashboardData, stage: string) => data.stages.find(row => row.key === stage)?.count ?? 0;

function Figures({ data, scope, monthly }: { data: DashboardData; scope: Scope; monthly: Monthly }) {
  const [, openReport] = useOpenReport();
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
  const before = data.month > 1 && !monthly.missing ? monthly.actual?.[data.month - 2] : undefined;
  const waitingShare = open ? waiting / open * 100 : null;
  return <KpiGrid label="Chỉ số kinh doanh">
    <KpiCard wide icon="layers" label="Cơ hội đang mở" value={compactMoney(openValue)} exact={money(openValue)} unit={open + ' cơ hội'} note={waiting ? `Gồm ${waiting} chờ xác nhận` : 'Mọi giai đoạn đang theo'}
      to={'/sales/opportunities' + queryString({ ...scope, activeOnly: true, sort: 'value' })}/>
    <KpiCard wide icon="trophy" label={'Trúng năm ' + data.year} value={compactMoney(data.explicitWonYear)} exact={money(data.explicitWonYear)} tone="success"
      trend={monthly.actual && !monthly.missing && <Sparkline values={monthly.actual.map((value, month) => reached(data.year, month) ? Number(value / 100n) : null)}/>}
      note={undated > 0n ? `${short(undated)} thiếu ngày trúng` : `T${data.month}: ${compactMoney(data.wonValue)}` + (before === undefined ? '' : ` · T${data.month - 1}: ${short(before)}`)}
      {...(period ? { to: '/sales/results' + queryString({ ...scope, period }) } : { onClick: () => openReport(reportId.people) })}/>
    <KpiCard wide icon="target" label="Đạt chỉ tiêu" unit={`lũy kế T${data.month}`} value={target ? share(actual, target)!.toLocaleString('vi-VN') + '%' : '—'} progress={share(actual, target)}
      note={target ? `${short(actual)} / ${short(target)}` : 'Chưa đặt chỉ tiêu'} onClick={() => openReport(reportId.people)}/>
    <KpiCard icon="tasks" label="Chờ xác nhận" value={waiting} unit="cơ hội" note={compactMoney(data.waitingValue)} exact={money(data.waitingValue)} tone={tone(waiting, 'warning')} progress={waitingShare}
      to={'/sales/opportunities' + queryString({ ...scope, stage: 'ket_thuc' })}/>
    <KpiCard icon="alert" label="Quá hạn" value={over ?? '—'} unit="cơ hội" note="Tính đến hôm nay" tone={tone(over, 'danger')} progress={over != null && open ? over / open * 100 : null} to={alerts}/>
    <KpiCard icon="clock" label="Sắp đến hạn" value={due ?? '—'} unit="cơ hội" note="Theo ngưỡng đơn vị" tone={tone(due, 'info')} to={alerts}/>
  </KpiGrid>;
}

function ReportFigures({ data }: { data: DashboardData }) {
  return <KpiGrid label="Chỉ số báo cáo">
    <KpiCard icon="users" label="Khách hàng" value={data.customerCount} note="Hiện tại"/>
    <KpiCard icon="layers" label="Giá trị đang theo" value={compactMoney(data.activePipeline)} exact={money(data.activePipeline)} note="Hiện tại, không gồm chờ xác nhận"/>
    <KpiCard icon="trophy" tone="success" label={`Trúng tháng ${data.month}/${data.year}`} value={compactMoney(data.wonValue)} exact={money(data.wonValue)} note={`${data.won} cơ hội · ${data.lost} cơ hội mất`}/>
    <KpiCard icon="target" label="Tỷ lệ trúng" value={data.winRate == null ? '—' : data.winRate + '%'} progress={data.winRate} note={`Trúng / (Trúng + Mất) trong tháng ${data.month}`}/>
  </KpiGrid>;
}

function Analysis({ data, scope, monthly }: { data: DashboardData; scope: Scope; monthly: Monthly }) {
  const names = useNames();
  const role = useSession().data?.user.role;
  const over = useActions('over', scope);
  const due = useActions('due', scope);
  const rows = [...over.data?.items ?? [], ...(due.data?.items ?? []).filter(row => !over.data?.items.some(item => item.id === row.id))].slice(0, 5);
  const failed = over.error ?? due.error;
  const work = <WorkQueue key="work" span={4} title="Việc cần làm ngay" pending={over.isPending || due.isPending} error={failed ? salesError(failed) : undefined}
    retry={() => { void over.refetch(); void due.refetch(); }} empty="Không có cơ hội quá hạn hoặc sắp đến hạn."
    items={rows.map(row => {
      const late = row.overdueClose || row.overdueFollowup || row.inactive;
      return { key: row.id, title: row.name, detail: `${names.person(row.ownerId)} · ${businessDate(row.nextDate || row.closeDate)} · ${row.nextAction || 'Chưa có kế hoạch'}`,
        badge: late ? 'Quá hạn' : 'Sắp đến hạn', tone: late ? 'danger' : 'warning', to: '/sales/opportunities/' + row.id + queryString(scope).replace(/^\?$/, '') };
    })}/>;
  const pipeline = <Pipeline key="pipeline" data={data} scope={scope}/>;
  const goal = <Goal key="goal" data={data}/>;
  const results = <Results key="results" data={data} monthly={monthly}/>;
  const outcome = <Outcome key="outcome" data={data} scope={scope}/>;
  const contacts = <Contacts key="contacts" data={data}/>;
  // Whoever follows deals starts from the work; whoever oversees starts from the results. The figures are the same.
  return role === 'sale' ? <>{work}{pipeline}{goal}{results}{outcome}{contacts}</> : <>{results}{goal}{work}{pipeline}{outcome}{contacts}</>;
}

function Results({ data, monthly }: { data: DashboardData; monthly: Monthly }) {
  const { query, actual = [], target = [], missing, hasTarget } = monthly;
  const known = (month: number) => reached(data.year, month);
  const nothing = !hasTarget && actual.every(value => !value);
  return <ChartCard span={5} title="Doanh số và chỉ tiêu theo tháng" pending={query.isPending} error={query.error ? salesError(query.error) : undefined} retry={query.refetch}
    empty={monthly.partial ? 'Phạm vi có quá nhiều người. Chọn công ty hoặc người phụ trách để xem theo tháng.' : nothing && `Chưa có doanh số và chỉ tiêu năm ${data.year}.`}
    note={missing ? `Năm ${data.year}. Chênh ${compactMoney(missing)} so với tổng năm: doanh số của người ngoài danh sách chỉ tiêu.` : `Năm ${data.year}, theo ngày trúng.${hasTarget ? '' : ' Chưa đặt chỉ tiêu.'}`}
    table={{ head: ['Tháng', 'Doanh số', 'Chỉ tiêu', 'Đạt'], rows: actual.map((value, month) => { const rate = share(value, target[month]); return ['T' + (month + 1), known(month) ? money(fromMoneyCents(value)) : '—', target[month] ? money(fromMoneyCents(target[month])) : '—', known(month) && rate != null ? rate.toLocaleString('vi-VN') + '%' : '—']; }) }}>
    <ColumnChart label="Doanh số và chỉ tiêu theo tháng" categories={monthNames} title={month => `Tháng ${month + 1}/${data.year}`} highlight={data.month - 1} axis={axisMoney} series={[
      { key: 'actual', name: 'Doanh số', color: series[0], values: actual.map((value, month) => known(month) ? Number(value) / 100 : null), texts: actual.map(short) },
      ...(hasTarget ? [{ key: 'target', name: 'Chỉ tiêu', color: color.chartTarget, values: target.map(value => value ? Number(value) / 100 : null), texts: target.map(short) }] : []),
    ]}/>
  </ChartCard>;
}

function Goal({ data }: { data: DashboardData }) {
  const [, openReport] = useOpenReport();
  const total = (field: 'monthActual' | 'monthTarget' | 'ytdActual' | 'ytdTarget' | 'yearActual' | 'yearTarget') => sum(data.salespeople.map(row => row[field]));
  const year = share(total('yearActual'), total('yearTarget'));
  const rows = [['Tháng ' + data.month, total('monthActual'), total('monthTarget')], ['Lũy kế', total('ytdActual'), total('ytdTarget')], ['Cả năm', total('yearActual'), total('yearTarget')]] as const;
  return <ChartCard span={3} title="Hoàn thành chỉ tiêu năm" empty={year == null && `Chưa đặt chỉ tiêu năm ${data.year}.`}>
    <ButtonBase onClick={() => openReport(reportId.people)} title="Mở kết quả từng nhân viên" sx={{ width: '100%', flex: 1, borderRadius: 1.5, p: .5, font: 'inherit', '&:hover': { bgcolor: 'action.hover' } }}>
      <Stack alignItems="center" gap={1} sx={{ width: '100%' }}>
        <RadialProgress label="Hoàn thành chỉ tiêu năm" value={year} caption={'năm ' + data.year} size={132}/>
        <Stack component="span" sx={{ width: '100%' }}>{rows.map(([label, actual, target]) => <Box component="span" key={label} sx={{ display: 'flex', flexWrap: 'wrap', justifyContent: 'space-between', columnGap: 1 }}>
          <Typography component="span" variant="caption" color="text.secondary">{label}</Typography>
          <Typography component="span" variant="caption" noWrap title={`${money(fromMoneyCents(actual))} / ${money(fromMoneyCents(target))}`}>{short(actual)} / {target ? short(target) : '—'} <b>{target ? share(actual, target)!.toLocaleString('vi-VN') + '%' : '—'}</b></Typography></Box>)}</Stack>
      </Stack>
    </ButtonBase>
  </ChartCard>;
}

function Pipeline({ data, scope }: { data: DashboardData; scope: Scope }) {
  const [by, setBy] = useState<'count' | 'value'>('count');
  const rows = openStages.map(stage => ({ stage, count: stageCount(data, stage), value: data.stages.find(row => row.key === stage)?.value ?? '0' }));
  const total = rows.reduce((all, row) => all + row.count, 0);
  return <ChartCard span={5} title="Pipeline theo giai đoạn" empty={!total && 'Chưa có cơ hội đang mở.'}
    action={<ToggleButtonGroup exclusive size="small" value={by} aria-label="Đo pipeline theo" onChange={(_, value: 'count' | 'value' | null) => { if (value) setBy(value); }} sx={{ '& .MuiToggleButton-root': { py: .15, px: 1, fontSize: 12.5, minHeight: { xs: 40, md: 26 } } }}>
      <ToggleButton value="count">Số lượng</ToggleButton><ToggleButton value="value">Giá trị</ToggleButton></ToggleButtonGroup>}
    note={`${total} cơ hội hiện tại. Thanh đo theo ${by === 'count' ? 'số cơ hội' : 'giá trị'}.`}
    table={{ head: ['Giai đoạn', 'Số cơ hội', 'Giá trị'], rows: rows.map(row => [stageLabels[row.stage], row.count, money(row.value)]) }}>
    <HorizontalBarChart label="Pipeline theo giai đoạn" bars={rows.map(row => ({ key: row.stage, label: stageLabels[row.stage], value: by === 'count' ? row.count : Number(row.value), tone: row.stage === 'ket_thuc' ? 'warning' : undefined,
      title: money(row.value), detail: by === 'count' ? compactMoney(row.value) : row.count + ' cơ hội', text: by === 'count' ? row.count : compactMoney(row.value), to: '/sales/opportunities' + queryString({ ...scope, stage: row.stage }) }))}/>
  </ChartCard>;
}

function Outcome({ data, scope }: { data: DashboardData; scope: Scope }) {
  const won = stageCount(data, 'trung');
  const lost = stageCount(data, 'mat');
  const dropped = stageCount(data, 'khong_cs');
  const value = (stage: string) => compactMoney(data.stages.find(row => row.key === stage)?.value ?? '0');
  const list = (stage: string) => '/sales/opportunities' + queryString({ ...scope, stage });
  return <ChartCard span={3} title="Trúng và mất" note={`Từ trước đến nay.${dropped ? ` Không tính ${dropped} không chăm sóc.` : ''}`} empty={!(won + lost) && 'Chưa có cơ hội trúng hoặc mất.'}
    table={{ head: ['Kết quả', 'Số cơ hội', 'Giá trị cơ hội'], rows: [['Trúng', won, value('trung')], ['Mất', lost, value('mat')]] }}>
    <DonutChart label="Cơ cấu trúng và mất" center={Math.round(won / (won + lost) * 100) + '%'} caption="tỷ lệ trúng" slices={[
      { key: 'won', name: 'Trúng', value: won, color: tones.success.fill, to: list('trung') }, { key: 'lost', name: 'Mất', value: lost, color: tones.danger.fill, to: list('mat') }]}/>
  </ChartCard>;
}

function Contacts({ data }: { data: DashboardData }) {
  const { customers, opportunities, total } = contactMonths(data);
  return <ChartCard span={4} title="Khách hàng và cơ hội mới" empty={!total && `Chưa có khách hàng và cơ hội mới năm ${data.year}.`}
    table={{ head: ['Tháng', 'Khách hàng mới', 'Cơ hội mới'], rows: customers.map((value, month) => ['T' + (month + 1), value ?? '—', opportunities[month] ?? '—']) }}>
    <ContactArea data={data}/>
  </ChartCard>;
}
