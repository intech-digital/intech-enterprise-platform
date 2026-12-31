import { Box, Button, ButtonBase, LinearProgress, Stack, Typography } from '@mui/material';
import { useState, type ReactNode } from 'react';
import { useSession } from '../session';
import { AlertSummary, AreaChart, ChartCard, ClipText, CompactDataTable, DashboardLayout, DonutChart, DrillDownLink, fromDashboard, GaugeChart, HorizontalBarChart, KpiCard, KpiGrid, ReportCenter, StackedBarChart, tones, useOpenReport, WorkQueue, type Bar, type Report as ReportCardProps, type WorkItem } from '../ui';
import { permits, query, useProcurement, type Page } from './api';
import type { DashboardPayload } from './Dashboard';
import { procurementScreens, screenAllowed } from './navigation';
import { date, Pending, Status, statusLabel } from './shared';
import { useProcurementContext } from './Workspace';

type Money = number | null;
interface Metrics { contract: Money; budget: Money; committed: Money; forecast: Money; overPrice: Money; loss: Money; overdue: number; overQuantity: number; outside: number; missingDocuments: number | null }
interface Day { day: number; future: boolean; ok: number; risk: number; late: number }
interface OrderDistribution { total: number; urgent: number; normal: number; outside: number; unconfirmed: number }
export interface Overview {
  month: string; daily: Day[]; previous: OrderDistribution; distribution: OrderDistribution;
  incomplete: { total: number; overdue: number; risk: number; stale: number | null };
  warnings: { key: string; count: number }[]; warningLines: number;
  totals: Metrics & { risk: number; lateDelivered: number };
  buyers: { id: string; name: string; proposals: number; lines: number; ordered: number; delivered: number; late: number; overPrice: number; missingDocuments: number }[];
  projects: (Metrics & { id: string; code: string; name: string })[];
}

const currency = new Intl.NumberFormat('vi-VN', { style: 'currency', currency: 'VND' });
const compactVn = new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 2 });
type ProjectRow = Overview['projects'][number];
const byUse = (a: ProjectRow, b: ProjectRow) => b.forecast! / b.budget! - a.forecast! / a.budget!;
const budgetBar = (row: ProjectRow, link: (id: string) => string): Bar => ({ key: row.id, label: row.name, value: row.forecast!, of: row.budget, text: percent(row.forecast! / row.budget! * 100), title: `${money(row.forecast)} / ${money(row.budget)}`, tone: row.forecast! > row.budget! ? 'danger' : undefined, to: link(row.id) });
const percent = (value: number) => value.toLocaleString('vi-VN', { maximumFractionDigits: 1 }) + '%';
const money = (value: Money) => value == null ? '—' : currency.format(value);
export const compactMoney = (value: Money) => value == null ? '—' : value >= 1e15 ? compactVn.format(value / 1e15) + '\u00a0triệu\u00a0tỷ' : value >= 1_000_000_000 ? compactVn.format(value / 1_000_000_000) + '\u00a0tỷ'
  : value >= 1_000_000 ? compactVn.format(value / 1_000_000) + '\u00a0tr' : money(value);
/** Red and orange are hard to tell apart side by side, so any other colour goes between them. */
const progressParts = [['late', 'danger'], ['open', 'info'], ['risk', 'warning'], ['done', 'success'], ['empty', 'neutral']] as const;
const dailyParts = [['late', 'Chậm', 'danger'], ['ok', 'Đúng hạn', 'success'], ['risk', 'Nguy cơ', 'warning']] as const;
/** Budget use over the projects that have a budget; spending without one cannot be a share of it. */
function budgetUse(rows: Overview['projects']) {
  const known = rows.filter(row => row.budget != null && row.budget > 0 && row.forecast != null);
  const budget = known.reduce((sum, row) => sum + row.budget!, 0);
  return { known, share: budget ? known.reduce((sum, row) => sum + row.forecast!, 0) / budget * 100 : null,
    outside: rows.reduce((sum, row) => sum + (known.includes(row) ? 0 : row.forecast ?? 0), 0) };
}
const unassigned = '00000000-0000-0000-0000-000000000000';
const signatureActions = procurementScreens.find(screen => screen.id === 'ky-duyet')?.actions ?? [];
const sections = { orders: 'procurement-orders', projects: 'procurement-projects', buyers: 'procurement-buyers', monthly: 'procurement-monthly', distribution: 'procurement-distribution', debt: 'procurement-debt' } as const;
type Report = keyof typeof sections;
interface DebtTotals { orders: number; remaining: number; overdueOrders: number; overdueAmount: number }
interface Debt { revisionId: string; projectName: string; projectCode?: string; evaluationNumber: string | null; supplierId: string; supplier: string; remaining: number; due: string | null; status: string }
const short = (value: Money) => <span title={money(value)}>{compactMoney(value)}</span>;

export function DashboardOverview({ header, filters, state, busy, data, path, filtered, pickBuyer, setProgress, orders }: {
  header: ReactNode; filters: ReactNode; state: ReactNode; busy: boolean; data?: DashboardPayload; path: (extra?: Record<string, string>) => string; filtered: boolean;
  pickBuyer: (id: string, name: string) => void; setProgress: (value: string) => void; orders: ReactNode;
}) {
  const { workspace, project, projects, company, unit, projectType } = useProcurementContext();
  const role = useSession().data?.user.role;
  const [month, setMonth] = useState('');
  const [, showReport] = useOpenReport();
  const inScope = project ? [project] : projects;
  const can = (...actions: string[]) => inScope.some(row => actions.every(action => permits(row, action, true)));
  const apiScope = { projectId: project?.id, companyId: company, unitId: unit, projectType };
  const canSign = signatureActions.some(action => can(action));
  const canReadDebt = can('payment.read', 'price.read', 'report.read');
  const signing = useProcurement<{ count: number }>(canSign ? '/approval-inbox' + query(apiScope) : null);
  const debt = useProcurement<{ totals: DebtTotals }>(canReadDebt ? '/reports/payment-control' + query({ ...apiScope, status: 'all', limit: 1 }) : null);

  const link = (page: string, extra: Record<string, string> = {}) => '/procurement/' + page + query({ company, unit, projectType, project: project?.id, ...fromDashboard, ...extra });
  const canWork = procurementScreens.some(screen => screen.id === 'lap-de-xuat' && screenAllowed(screen, workspace, role === 'director' || role === 'admin'));
  const canTimeline = can('report.read') && inScope.some(row => permits(row, 'proposal.read'));
  // These lists have no date or buyer filter, so a filtered figure has no list with the same records.
  const work = (state = '') => filtered ? undefined : canWork ? link('proposals', { view: 'mine', state }) : canTimeline ? link('timeline') : undefined;
  const approvals = link('approvals', { approvalTab: 'pending' });
  const report = (id: Report, progress?: string) => () => { if (progress !== undefined) setProgress(progress); showReport(sections[id]); };
  const always = filtered ? 'Không lọc theo kỳ' : undefined;
  const totals = debt.data?.totals;
  const value = data?.summary;
  const t = value?.totals;
  const later = data?.fulfillment.reduce((sum, row) => sum + row.unconfirmed, 0) ?? 0;

  const usage = budgetUse(value?.projects ?? []);
  const lines = data?.fulfillment.reduce((sum, row) => sum + row.count, 0) ?? 0;
  const overdueShare = totals && totals.remaining > 0 ? totals.overdueAmount / totals.remaining * 100 : null;

  const kpis = <KpiGrid label="Chỉ số mua hàng">
    {canSign && <KpiCard icon="pen" label="Hồ sơ cần ký" value={signing.data?.count ?? '—'} unit="hồ sơ" note={signing.error ? 'Chưa tải được' : always ?? 'Đang đến lượt tôi'} tone={signing.data?.count ? 'warning' : undefined} to={approvals}/>}
    {data?.work && <>
      <KpiCard icon="cart" label="Đang thực hiện" value={data.work.active} unit="đề xuất" note={data.work.rejected ? `Chưa kể ${data.work.rejected} bị trả lại` : 'Đến khi nhận hàng'} to={work()}/>
      <KpiCard icon="clock" label="Chậm tiến độ" value={data.work.late} unit="lệnh" note="Có dòng quá hạn" tone={data.work.late ? 'danger' : undefined} onClick={report('orders', 'late')}/>
    </>}
    {t && <>
      <KpiCard icon="truck" label="Vật tư quá hạn" value={t.overdue} unit="dòng" note={data?.work ? `Chưa giao, ${data.work.late} lệnh` : 'Chưa giao'} tone={t.overdue ? 'danger' : undefined} onClick={report('orders', 'late')}/>
      {t.forecast != null && <KpiCard wide icon="chart" label="Dự báo chi" value={compactMoney(t.forecast)} exact={money(t.forecast)} note={usage.share == null ? 'Theo đề xuất đã duyệt' : `Dùng ${percent(usage.share)} định mức`} progress={usage.share} onClick={report('projects')}/>}
    </>}
    {canReadDebt && <KpiCard wide icon="wallet" label="Còn phải trả" value={totals ? compactMoney(totals.remaining) : '—'} exact={totals && money(totals.remaining)} note={debt.error ? 'Chưa tải được' : totals?.overdueOrders ? `${totals.overdueOrders} khoản quá hạn` + (overdueShare == null ? '' : `, ${percent(overdueShare)}`) : always ?? 'Công nợ nhà cung cấp'}
      tone={totals?.overdueOrders ? 'warning' : undefined} progress={overdueShare} to={link('payments')}/>}
  </KpiGrid>;

  const todo: Record<string, WorkItem | false | undefined> = {
    sign: Boolean(signing.data?.count) && { key: 'sign', title: 'Hồ sơ chờ tôi ký', detail: 'Mở hộp ký duyệt', badge: signing.data!.count + ' hồ sơ', tone: 'warning', to: approvals },
    late: Boolean(data?.work?.late) && { key: 'late', title: 'Lệnh chậm tiến độ', detail: 'Đôn đốc giao hàng hoặc cập nhật ngày giao', badge: data!.work!.late + ' lệnh', tone: 'danger', onClick: report('orders', 'late') },
    rejected: Boolean(data?.work?.rejected) && { key: 'rejected', title: 'Đề xuất bị trả lại', detail: 'Cần sửa và trình lại', badge: data!.work!.rejected + ' đề xuất', tone: 'warning', ...(work('rejected') && canWork ? { to: work('rejected') } : { onClick: report('orders', '') }) },
    receive: later > 0 && { key: 'receive', title: 'Đã giao, chờ xác nhận nhận hàng', detail: 'Chỉ huy trưởng hoặc người lập đề xuất xác nhận', badge: later + ' dòng', tone: 'info', ...(canTimeline && !filtered ? { to: link('timeline', { step: 'receive' }) } : { onClick: report('orders', 'done') }) },
    debt: Boolean(totals?.overdueOrders) && { key: 'debt', title: 'Công nợ quá hạn thanh toán', detail: compactMoney(totals!.overdueAmount) + (always ? ' · ' + always.toLowerCase() : ''), badge: totals!.overdueOrders + ' khoản', tone: 'danger', to: link('payments', { status: 'overdue' }) },
    stale: Boolean(value?.incomplete.stale) && { key: 'stale', title: 'Mua hàng chưa cập nhật tiến độ', detail: 'Lệnh thiếu ngày hẹn hoặc ngày cam kết', badge: value!.incomplete.stale + ' lệnh', tone: 'warning', onClick: report('orders', '') },
  };
  // Order only. Which figures appear is decided by the permissions above.
  const kind = role === 'director' || role === 'admin' ? 'executive' : can('payment.post') || can('payment.write') ? 'accounting' : can('evaluation.write') ? 'buying'
    : can('proposal.sign.site_lead') || canWork ? 'site' : 'executive';
  const priority: Record<typeof kind, { work: string[]; reports: Report[] }> = {
    executive: { work: ['sign', 'late', 'debt', 'rejected', 'receive', 'stale'], reports: ['projects', 'orders', 'debt', 'buyers', 'monthly', 'distribution'] },
    accounting: { work: ['debt', 'sign', 'receive', 'late', 'rejected', 'stale'], reports: ['debt', 'projects', 'orders', 'buyers', 'monthly', 'distribution'] },
    buying: { work: ['late', 'stale', 'rejected', 'sign', 'receive', 'debt'], reports: ['orders', 'buyers', 'debt', 'projects', 'monthly', 'distribution'] },
    site: { work: ['receive', 'rejected', 'sign', 'late', 'stale', 'debt'], reports: ['orders', 'projects', 'monthly', 'distribution', 'buyers', 'debt'] },
  };

  const count = (key: string) => value?.warnings.find(row => row.key === key)?.count ?? 0;
  const alerts: Bar[] = t ? [
    { key: 'late', label: 'Trễ giao', value: count('late'), detail: t.overdue + ' chưa về', tone: 'danger', onClick: report('orders', 'late') },
    { key: 'risk', label: 'Nguy cơ trễ', value: count('risk'), tone: 'warning', onClick: report('orders', 'risk') },
    { key: 'commitment', label: 'Chậm cam kết', value: count('commitment'), title: 'Chậm so với ngày cam kết với giám sát', onClick: report('orders', '') },
    { key: 'price', label: 'Vượt giá định mức', value: count('price'), onClick: report('projects') },
    { key: 'quantity', label: 'Vượt khối lượng', value: count('quantity'), onClick: report('projects') },
    { key: 'outside', label: 'Ngoài định mức', value: count('outside'), onClick: report('projects') },
    { key: 'documents', label: 'Thiếu chứng từ', value: count('documents'),
      ...(!filtered && can('attachment.read') ? { to: link('documents', { documentsTab: 'missing' }) } : { onClick: report('projects') }) },
  ].map(row => ({ ...row, text: row.value }) as Bar) : [];
  const projectLink = (id: string) => '/procurement' + query({ company, unit, projectType, project: id });
  const against = { contract: t?.contract, budget: t?.contract, committed: t?.budget, forecast: t?.budget, over: t?.budget };
  const costs = t ? ([['contract', 'Hợp đồng sau VAT', t.contract], ['budget', 'Định mức vật tư', t.budget], ['committed', 'Đã chốt NCC', t.committed], ['forecast', 'Dự báo chi', t.forecast], ['over', 'Giá vượt định mức', t.overPrice]] as const)
    .map(([key, label, amount]): Bar => ({ key, label, value: amount ?? 0, of: against[key] || null, text: compactMoney(amount), title: money(amount), tone: key === 'over' && amount ? 'danger' : key === 'contract' || key === 'budget' ? 'neutral' : undefined, onClick: report('projects') })) : [];
  const statuses = progressParts.flatMap(([status, tone]) => { const row = data?.fulfillment.find(item => item.status === status); return row ? [{ key: status, name: statusLabel(status), color: tones[tone].fill, count: row.count }] : []; });

  const parts: Record<Report, Omit<ReportCardProps, 'id'> | false> | undefined = value && data ? {
    orders: { icon: 'truck', title: 'Lệnh vật tư chưa hoàn thành', summary: `${value.incomplete.total} trên ${lines} lệnh`, warning: value.incomplete.overdue > 0 && value.incomplete.overdue + ' lệnh chậm', viewAll: work() ? { to: work()! } : undefined,
      children: () => <Stack gap={1} sx={{ p: 1.75 }}>
        <Typography variant="caption" color="text.secondary">{value.incomplete.total} lệnh chưa hoàn thành gồm cả lệnh đã giao đủ nhưng chưa xác nhận nhận hàng. Bảng xếp lệnh trễ trước, lệnh đã xong ở cuối.</Typography>{orders}</Stack> },
    projects: { icon: 'organization', title: 'Chi phí theo dự án', summary: `${value.projects.length} dự án`, warning: value.projects.some(row => (row.overPrice ?? 0) > 0) && value.projects.filter(row => (row.overPrice ?? 0) > 0).length + ' dự án có giá vượt định mức',
      children: () => <ProjectSummary rows={value.projects} link={projectLink}/> },
    buyers: { icon: 'users', title: 'Theo nhân viên mua hàng', summary: `${value.buyers.filter(row => row.id !== unassigned).length} người mua`, warning: value.buyers.some(row => row.id === unassigned) && 'Có đề xuất chưa phân công',
      children: () => <BuyerSummary rows={value.buyers} pick={(id, name) => { showReport(null); pickBuyer(id, name); }}/> },
    monthly: { icon: 'calendar', title: 'Lũy kế đơn hàng', summary: `${value.distribution.total} đơn trong tháng`, narrow: true, children: () => <MonthReport path={path} data={data} month={month}>{shown => <MonthlyChart value={shown} month={month} changeMonth={setMonth}/>}</MonthReport> },
    distribution: { icon: 'chart', title: 'Tình trạng đơn hàng', summary: 'So với tháng trước', narrow: true, children: () => <MonthReport path={path} data={data} month={month}>{shown => <Distribution value={shown}/>}</MonthReport> },
    debt: canReadDebt && { icon: 'wallet', title: 'Công nợ và thanh toán', summary: totals && `${compactMoney(totals.remaining)} còn phải trả`, warning: Boolean(totals?.overdueOrders) && totals!.overdueOrders + ' khoản quá hạn', viewAll: { to: link('payments') },
      children: () => <DebtList path={'/reports/payment-control' + query({ ...apiScope, status: 'open', limit: 25 })} link={supplier => link('payments', { supplier })}/> },
  } : undefined;

  return <DashboardLayout header={header} filters={filters} busy={busy} kpis={<>{state}{data && kpis}
    {data && !data.workflow.length && <Typography variant="body2" color="text.secondary">Chưa có đề xuất trong phạm vi và thời gian đang xem.</Typography>}</>}
    sections={parts && <ReportCenter reports={priority[kind].reports.flatMap(id => { const part = parts[id]; return part ? [{ ...part, id: sections[id] }] : []; })}/>}>
    {value && <>
      <WorkQueue span={t?.forecast == null && !canReadDebt ? 3 : 4} items={priority[kind].work.flatMap(key => todo[key] || []).slice(0, 5)} pending={canSign && signing.isPending || canReadDebt && debt.isPending}/>
      <ChartCard span={5} title="Tiến độ lệnh vật tư" empty={!lines && 'Chưa có lệnh vật tư trong phạm vi đang xem.'} note={`${lines} lệnh theo tình trạng giao hàng.`}
        table={{ head: ['Tình trạng', 'Số lệnh'], rows: statuses.map(row => [row.name, row.count]) }}>
        <Stack gap={1}>
          <StackedBarChart tall label="Tiến độ lệnh vật tư" parts={statuses} rows={[{ key: 'all', values: statuses.map(row => row.count) }]} onSelect={status => report('orders', status)()}/>
          <Typography variant="caption" component="p" color="text.secondary" sx={{ m: 0, mt: .5 }}>Đơn lũy kế trong tháng {monthName(value.month)}: {value.distribution.total} đơn, tháng trước {value.previous.total} đơn.</Typography>
          <DailyArea value={value} height={122}/>
        </Stack>
      </ChartCard>
      {t?.forecast != null && <ChartCard span={3} title="Mức dùng định mức" note={filtered && 'Dự báo của kỳ đang lọc trên toàn bộ định mức.'} empty={usage.share == null && 'Chưa có định mức trong phạm vi đang xem.'}>
        <Stack gap={1} sx={{ flex: 1 }}>
          <ButtonBase onClick={report('projects')} title="Mở chi phí theo dự án" sx={{ alignSelf: 'center', borderRadius: 1.5, p: .5, font: 'inherit', '&:hover': { bgcolor: 'action.hover' } }}><GaugeChart label="Mức dùng định mức" value={usage.share} caption="dự báo chi"/></ButtonBase>
          <Box><Pair label="Dự án có định mức">{usage.known.length} / {value.projects.length}</Pair>
            <Pair label="Dự án dùng quá 100%">{usage.known.filter(row => row.forecast! > row.budget!).length}</Pair>
            {usage.outside > 0 && <Pair label="Dự báo khi chưa có định mức">{compactMoney(usage.outside)}</Pair>}</Box>
          <Typography variant="caption" component="p" color="text.secondary" sx={{ m: 0, mb: -.5 }}>Dùng nhiều nhất</Typography>
          <HorizontalBarChart label="Dự án dùng định mức nhiều nhất" bars={[...usage.known].sort(byUse).slice(0, 2).map(row => budgetBar(row, projectLink))}/>
        </Stack></ChartCard>}
      {costs.some(row => row.text !== '—') && <ChartCard span={5} title="Kiểm soát chi phí" note="Định mức đo theo hợp đồng. Ba dòng sau đo theo định mức."
        table={{ head: ['Khoản', 'Giá trị'], rows: costs.map(row => [row.label, row.title]) }}><HorizontalBarChart label="Kiểm soát chi phí" bars={costs}/></ChartCard>}
      {canReadDebt && <ChartCard span={3} title="Công nợ phải trả" note={always} pending={debt.isPending} error={debt.error ? 'Chưa tải được công nợ.' : undefined} retry={debt.refetch} empty={totals && !(totals.remaining > 0) && 'Không còn công nợ phải trả.'}>
        {totals && <DonutChart label="Công nợ phải trả" center={percent(Math.round(overdueShare ?? 0))} caption="quá hạn" slices={[
          { key: 'overdue', name: 'Quá hạn', value: totals.overdueAmount, text: compactMoney(totals.overdueAmount), color: tones.danger.fill, to: link('payments', { status: 'overdue' }) },
          { key: 'due', name: 'Chưa quá hạn', value: Math.max(0, totals.remaining - totals.overdueAmount), text: compactMoney(Math.max(0, totals.remaining - totals.overdueAmount)), color: tones.neutral.fill }]}/>}</ChartCard>}
      <AlertSummary span={4} title="Kiểm soát rủi ro" note={`${value.warningLines} dòng vật tư có cảnh báo. Một dòng có thể thuộc nhiều loại.`} alerts={alerts}/>
    </>}
  </DashboardLayout>;
}

const monthName = (value: string) => value.slice(5, 7) + '/' + value.slice(0, 4);
const Pair = ({ label, children }: { label: string; children: ReactNode }) => <Box component="span" sx={{ display: 'flex', justifyContent: 'space-between', gap: 1 }}><Typography component="span" variant="caption" color="text.secondary">{label}</Typography><Typography component="span" variant="caption" fontWeight={700}>{children}</Typography></Box>;

/** Orders of the month, added up day by day, by their state today. Days to come are left out. */
function DailyArea({ value, height }: { value: Overview; height: number }) {
  return <AreaChart stacked whole height={height} label={'Đơn lũy kế trong tháng ' + monthName(value.month)} categories={value.daily.map(row => String(row.day))} title={index => `Ngày ${value.daily[index].day}/${monthName(value.month)}`}
    series={dailyParts.map(([key, name, tone]) => ({ key, name, color: tones[tone].fill, values: value.daily.map(row => row.future ? null : row[key]) }))}/>;
}

function ProjectSummary({ rows, link }: { rows: Overview['projects']; link: (id: string) => string }) {
  const { projects } = useProcurementContext();
  const byId = new Map(projects.map(row => [row.id, row]));
  const amount = (id: 'contract' | 'budget' | 'committed' | 'forecast' | 'loss' | 'overPrice', label: string) => ({ id, label, align: 'right' as const, sort: (row: Overview['projects'][number]) => row[id], render: (row: Overview['projects'][number]) => short(row[id]) });
  const used = budgetUse(rows).known.sort(byUse).slice(0, 8);
  return <>{used.length > 0 && <Box sx={{ p: 1.75, pb: 1 }}><Typography variant="caption" component="p" color="text.secondary" sx={{ m: 0, mb: .5 }}>Dự báo chi trên định mức, tám dự án dùng nhiều nhất.</Typography>
    <HorizontalBarChart label="Mức dùng định mức theo dự án" bars={used.map(row => budgetBar(row, link))}/></Box>}
  <CompactDataTable label="Tổng hợp theo dự án" rows={rows} rowKey={row => row.id} columns={[
    { id: 'project', label: 'Dự án', sort: row => row.code, render: row => <DrillDownLink to={link(row.id)} width={210}>{row.code + ' · ' + row.name}</DrillDownLink> },
    { id: 'company', label: 'Công ty', sort: row => byId.get(row.id)?.company, render: row => <ClipText width={130}>{byId.get(row.id)?.company}</ClipText> },
    amount('contract', 'HĐ sau VAT'), amount('budget', 'Định mức'), amount('committed', 'Đã chốt NCC'), amount('forecast', 'Dự báo chi'), amount('loss', 'Thất thoát'),
    { id: 'usage', label: 'Mức dùng ĐM', render: row => <BudgetUsage forecast={row.forecast} budget={row.budget}/> },
    amount('overPrice', 'Giá vượt ĐM'),
    { id: 'overdue', label: 'Dòng quá hạn', align: 'right', sort: row => row.overdue, render: row => row.overdue },
    { id: 'quantity', label: 'Vượt KL / ngoài ĐM', align: 'right', sort: row => row.overQuantity + row.outside, render: row => `${row.overQuantity} / ${row.outside}` },
    { id: 'documents', label: 'Thiếu CT', align: 'right', sort: row => row.missingDocuments, render: row => row.missingDocuments ?? '—' },
  ]}/></>;
}

function BuyerSummary({ rows, pick }: { rows: Overview['buyers']; pick: (id: string, name: string) => void }) {
  const figure = (id: 'proposals' | 'lines' | 'ordered' | 'delivered' | 'late' | 'overPrice' | 'missingDocuments', label: string) => ({ id, label, align: 'right' as const, sort: (row: Overview['buyers'][number]) => row[id], render: (row: Overview['buyers'][number]) => row[id] });
  const busiest = rows.filter(row => row.lines > 0).sort((a, b) => b.lines - a.lines).slice(0, 8);
  return <>{busiest.length > 0 && <Box sx={{ p: 1.75, pb: 1 }}><StackedBarChart label="Tiến độ theo nhân viên mua hàng" parts={[{ key: 'delivered', name: 'Đã giao', color: tones.success.fill }, { key: 'ordered', name: 'Đã đặt, chưa giao', color: tones.info.fill }, { key: 'waiting', name: 'Chưa đặt', color: tones.neutral.fill }]}
    rows={busiest.map(row => ({ key: row.id, label: row.name, values: [row.delivered, Math.max(0, row.ordered - row.delivered), row.lines - Math.max(row.ordered, row.delivered)], note: `${row.lines} dòng` + (row.late ? `, ${row.late} trễ` : '') }))}/></Box>}
  <CompactDataTable label="Theo nhân viên mua hàng" rows={rows} rowKey={row => row.id} columns={[
    { id: 'name', label: 'Nhân viên', sort: row => row.name, render: row => row.id === unassigned ? row.name : <Button data-record-detail size="small" sx={{ px: 0, minWidth: 0, textAlign: 'left', whiteSpace: { xs: 'normal', md: 'nowrap' } }} title="Lọc tổng quan theo người mua này" onClick={() => pick(row.id, row.name)}>{row.name}</Button> },
    figure('proposals', 'Đề xuất'), figure('lines', 'Dòng vật tư'), figure('ordered', 'Dòng đã đặt'), figure('delivered', 'Dòng đã giao'), figure('late', 'Dòng trễ'), figure('overPrice', 'Dòng vượt giá'), figure('missingDocuments', 'Dòng thiếu CT'),
  ]}/></>;
}

function DebtList({ path, link }: { path: string; link: (supplier: string) => string }) {
  const result = useProcurement<Page<Debt>>(path);
  if (!result.data) return <Pending loading={result.isPending} error={result.error} retry={() => void result.refetch()}/>;
  return <CompactDataTable label="Công nợ còn phải trả" rows={result.data.items} rowKey={row => row.revisionId} empty="Không còn công nợ phải trả." columns={[
    { id: 'supplier', label: 'Nhà cung cấp', render: row => <DrillDownLink to={link(row.supplierId)}>{row.supplier}</DrillDownLink> },
    { id: 'project', label: 'Dự án', render: row => <ClipText width={220}>{row.projectName}</ClipText> },
    { id: 'number', label: 'Phiếu duyệt giá', render: row => row.evaluationNumber ?? '—' },
    { id: 'remaining', label: 'Còn phải trả', align: 'right', render: row => money(row.remaining) },
    { id: 'due', label: 'Hạn trả', render: row => date(row.due) },
    { id: 'status', label: 'Trạng thái', render: row => <Status value={row.status}/> },
  ]} footer={result.data.count > result.data.items.length && <Typography variant="caption" color="text.secondary">{result.data.items.length} trên {result.data.count} khoản còn phải trả.</Typography>}/>;
}

/** The two monthly reports share one month. The current month is already loaded with the dashboard. */
function MonthReport({ path, data, month, children }: { path: (extra?: Record<string, string>) => string; data: DashboardPayload; month: string; children: (value: Overview) => ReactNode }) {
  const result = useProcurement<DashboardPayload>(month ? path({ month: month + '-01' }) : null, true, { keepPrevious: true });
  const value = month ? result.data?.summary : data.summary;
  return <Box sx={{ p: 1.75 }} aria-busy={result.isPlaceholderData || undefined}><Pending loading={Boolean(month) && result.isPending} error={result.error} retry={() => void result.refetch()}/>{value && children(value)}</Box>;
}

function BudgetUsage({ forecast, budget }: { forecast: Money; budget: Money }) {
  if (forecast === null || budget === null || budget <= 0) return '—';
  const percentage = forecast / budget * 100;
  const value = new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 1 }).format(percentage) + '%';
  return <Stack gap={.4} sx={{ minWidth: 100 }}>
    <Typography variant="caption">{value} dự báo</Typography>
    <LinearProgress variant="determinate" value={Math.min(percentage, 100)} aria-label="Mức dự báo trên ngân sách"
      aria-valuetext={value} color={percentage > 100 ? 'error' : 'primary'}/>
  </Stack>;
}

function MonthlyChart({ value, month, changeMonth }: { value: Overview; month: string; changeMonth: (value: string) => void }) {
  const activeMonth = month || value.month.slice(0, 7);
  const [year, monthNumber] = activeMonth.split('-').map(Number);
  const stepMonth = (direction: number) => {
    const shifted = new Date(Date.UTC(year, monthNumber - 1 + direction, 1));
    changeMonth(shifted.toISOString().slice(0, 7));
  };
  return <Stack gap={1.25}>
    <Stack direction="row" alignItems="center" alignSelf="start" gap={.5}>
      <Button size="small" variant="outlined" sx={{ minWidth: 28 }} aria-label="Tháng trước" title="Tháng trước" onClick={() => stepMonth(-1)} disabled={activeMonth <= '1901-01'}>‹</Button>
      <Typography variant="body2" fontWeight={700} aria-live="polite">{String(monthNumber).padStart(2, '0')}/{year}</Typography>
      <Button size="small" variant="outlined" sx={{ minWidth: 28 }} aria-label="Tháng sau" title="Tháng sau" onClick={() => stepMonth(1)} disabled={activeMonth >= '9998-12'}>›</Button>
    </Stack>
    <DailyArea value={value} height={240}/>
  </Stack>;
}

function Distribution({ value }: { value: Overview }) {
  const d = value.distribution;
  const [year, month] = value.month.split('-');
  return <Stack gap={1}>
    <Typography variant="body2" color="text.secondary">Tháng {month}/{year}: {d.total} đơn. Tháng trước: {value.previous.total} đơn.</Typography>
    <HorizontalBarChart label="Tình trạng đơn hàng" bars={([['urgent', 'Đề xuất gấp'], ['normal', 'Đề xuất không gấp'], ['outside', 'Vượt hoặc ngoài định mức'], ['unconfirmed', 'Chờ xác nhận nhận hàng']] as const)
      .map(([key, label]) => ({ key, label, value: d[key], text: <>{d[key]} <Typography component="span" variant="caption" color="text.secondary">tháng trước {value.previous[key]}</Typography></>, tone: key === 'urgent' ? 'danger' : undefined }))}/>
  </Stack>;
}
