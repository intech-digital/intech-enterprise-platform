import { Box, Button, LinearProgress, Stack, Typography } from '@mui/material';
import { useState, type ReactNode } from 'react';
import { useSession } from '../session';
import { AlertSummary, BarList, ChartCard, ClipText, CompactDataTable, DashboardLayout, DrillDownLink, ExpandableReportSection, fromDashboard, KpiCard, KpiGrid, openReport, tones, WorkQueue, type Bar, type WorkItem } from '../ui';
import { permits, query, useProcurement, type Page } from './api';
import type { DashboardPayload } from './Dashboard';
import { procurementScreens, screenAllowed } from './navigation';
import { date, Pending, Status } from './shared';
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
const money = (value: Money) => value == null ? '—' : currency.format(value);
export const compactMoney = (value: Money) => value == null ? '—' : value >= 1e15 ? compactVn.format(value / 1e15) + '\u00a0triệu\u00a0tỷ' : value >= 1_000_000_000 ? compactVn.format(value / 1_000_000_000) + '\u00a0tỷ'
  : value >= 1_000_000 ? compactVn.format(value / 1_000_000) + '\u00a0tr' : money(value);
const colors = { ok: tones.success.fill, risk: tones.warning.fill, late: tones.danger.fill };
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
  const report = (id: Report, progress?: string) => () => { if (progress !== undefined) setProgress(progress); openReport(sections[id]); };
  const always = filtered ? 'Không lọc theo kỳ' : undefined;
  const totals = debt.data?.totals;
  const value = data?.summary;
  const t = value?.totals;
  const later = data?.fulfillment.reduce((sum, row) => sum + row.unconfirmed, 0) ?? 0;

  const kpis = <KpiGrid label="Chỉ số mua hàng" columns={3 + Number(canSign) + Number(canReadDebt) + Number(t?.forecast != null)}>
    {canSign && <KpiCard label="Cần tôi ký" value={signing.data?.count ?? '—'} unit="hồ sơ" note={signing.error ? 'Chưa tải được' : always ?? 'Đang đến lượt tôi'} tone={signing.data?.count ? 'warning' : undefined} to={approvals}/>}
    {data?.work && <>
      <KpiCard label="Đang thực hiện" value={data.work.active} unit="đề xuất" note={data.work.rejected ? `Danh sách thêm ${data.work.rejected} bị trả lại` : 'Đến khi nhận hàng'} to={work()}/>
      <KpiCard label="Chậm tiến độ" value={data.work.late} unit="lệnh" note="Có dòng quá hạn" tone={data.work.late ? 'danger' : undefined} onClick={report('orders', 'late')}/>
    </>}
    {t && <>
      <KpiCard label="Quá hạn, chưa giao" value={t.overdue} unit="dòng vật tư" note={data?.work && `Thuộc ${data.work.late} lệnh`} tone={t.overdue ? 'danger' : undefined} onClick={report('orders', 'late')}/>
      {t.forecast != null && <KpiCard label="Dự báo chi" value={compactMoney(t.forecast)} exact={money(t.forecast)} note="Theo đề xuất đã duyệt" onClick={report('projects')}/>}
    </>}
    {canReadDebt && <KpiCard label="Còn phải trả" value={totals ? compactMoney(totals.remaining) : '—'} exact={totals && money(totals.remaining)} note={debt.error ? 'Chưa tải được' : totals?.overdueOrders ? `${totals.overdueOrders} khoản quá hạn` : always ?? 'Công nợ nhà cung cấp'} to={link('payments')}/>}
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
    { key: 'documents', label: 'Thiếu chứng từ', value: count('documents'), onClick: report('projects') },
  ].map(row => ({ ...row, text: row.value }) as Bar) : [];
  const costs = t ? ([['contract', 'Hợp đồng sau VAT', t.contract], ['budget', 'Định mức vật tư', t.budget], ['committed', 'Đã chốt NCC', t.committed], ['forecast', 'Dự báo chi', t.forecast], ['over', 'Vượt định mức', t.overPrice]] as const)
    .map(([key, label, amount]): Bar => ({ key, label, value: amount ?? 0, text: compactMoney(amount), title: money(amount), tone: key === 'over' && amount ? 'danger' : undefined, onClick: report('projects') })) : [];

  const parts: Record<Report, ReactNode> = value && data ? {
    orders: <ExpandableReportSection key="orders" id={sections.orders} title="Lệnh vật tư chưa hoàn thành" count={`${value.incomplete.total} trên ${data.fulfillment.reduce((sum, row) => sum + row.count, 0)} lệnh`} warning={value.incomplete.overdue > 0 && value.incomplete.overdue + ' chậm'}
      viewAll={work() ? { to: work()! } : undefined}>{() => <Stack gap={1} sx={{ p: 1.75 }}>
        <Typography variant="caption" color="text.secondary">{value.incomplete.total} lệnh chưa hoàn thành gồm cả lệnh đã giao đủ nhưng chưa xác nhận nhận hàng. Bảng xếp lệnh trễ trước, lệnh đã xong ở cuối.</Typography>{orders}</Stack>}</ExpandableReportSection>,
    projects: <ExpandableReportSection key="projects" id={sections.projects} title="Tổng hợp theo dự án" count={`${value.projects.length} dự án`} warning={value.projects.some(row => (row.overPrice ?? 0) > 0) && value.projects.filter(row => (row.overPrice ?? 0) > 0).length + ' dự án vượt định mức'}>
      {() => <ProjectSummary rows={value.projects} link={id => '/procurement' + query({ company, unit, projectType, project: id })}/>}</ExpandableReportSection>,
    buyers: <ExpandableReportSection key="buyers" id={sections.buyers} title="Theo nhân viên mua hàng" count={`${value.buyers.filter(row => row.id !== unassigned).length} người mua`}
      warning={value.buyers.some(row => row.id === unassigned) && 'Có đề xuất chưa phân công'}>{() => <BuyerSummary rows={value.buyers} pick={pickBuyer}/>}</ExpandableReportSection>,
    monthly: <ExpandableReportSection key="monthly" id={sections.monthly} title="Lũy kế đơn hàng" count="Theo tháng">{() => <MonthReport path={path} data={data} month={month}>{shown =>
      <MonthlyChart value={shown} month={month} changeMonth={setMonth}/>}</MonthReport>}</ExpandableReportSection>,
    distribution: <ExpandableReportSection key="distribution" id={sections.distribution} title="Tình trạng đơn hàng" count="So với tháng trước">{() => <MonthReport path={path} data={data} month={month}>{shown =>
      <Distribution value={shown}/>}</MonthReport>}</ExpandableReportSection>,
    debt: canReadDebt && <ExpandableReportSection key="debt" id={sections.debt} title="Công nợ và thanh toán chi tiết" count={totals && `${compactMoney(totals.remaining)} còn phải trả`} warning={Boolean(totals?.overdueOrders) && totals!.overdueOrders + ' khoản quá hạn'}
      viewAll={{ to: link('payments') }}>{() => <DebtList path={'/reports/payment-control' + query({ ...apiScope, status: 'open', limit: 8 })} link={supplier => link('payments', { supplier })}/>}</ExpandableReportSection>,
  } : {} as Record<Report, ReactNode>;

  return <DashboardLayout header={header} filters={filters} busy={busy} kpis={<>{state}{data && kpis}
    {data && !data.workflow.length && <Typography variant="body2" color="text.secondary">Chưa có đề xuất trong phạm vi và thời gian đang xem.</Typography>}</>}
    sections={value && priority[kind].reports.map(id => parts[id])}>
    {value && <>
      <WorkQueue items={priority[kind].work.flatMap(key => todo[key] || []).slice(0, 5)} pending={canSign && signing.isPending || canReadDebt && debt.isPending}/>
      <AlertSummary title="Kiểm soát rủi ro" note={`${value.warningLines} dòng vật tư có cảnh báo. Một dòng có thể thuộc nhiều loại.`} alerts={alerts}/>
      {costs.some(row => row.text !== '—') && <ChartCard title="Kiểm soát chi phí" note="Giá trị tiền theo phạm vi đang xem."><BarList label="Kiểm soát chi phí" bars={costs}/></ChartCard>}
    </>}
  </DashboardLayout>;
}

function ProjectSummary({ rows, link }: { rows: Overview['projects']; link: (id: string) => string }) {
  const { projects } = useProcurementContext();
  const byId = new Map(projects.map(row => [row.id, row]));
  const amount = (id: 'contract' | 'budget' | 'committed' | 'forecast' | 'loss' | 'overPrice', label: string) => ({ id, label, align: 'right' as const, sort: (row: Overview['projects'][number]) => row[id], render: (row: Overview['projects'][number]) => short(row[id]) });
  return <CompactDataTable label="Tổng hợp theo dự án" rows={rows} rowKey={row => row.id} columns={[
    { id: 'project', label: 'Dự án', sort: row => row.code, render: row => <DrillDownLink to={link(row.id)} width={210}>{row.code + ' · ' + row.name}</DrillDownLink> },
    { id: 'company', label: 'Công ty', sort: row => byId.get(row.id)?.company, render: row => <ClipText width={130}>{byId.get(row.id)?.company}</ClipText> },
    amount('contract', 'HĐ sau VAT'), amount('budget', 'Định mức'), amount('committed', 'Đã chốt NCC'), amount('forecast', 'Dự báo chi'), amount('loss', 'Thất thoát'),
    { id: 'usage', label: 'Mức dùng ĐM', render: row => <BudgetUsage forecast={row.forecast} budget={row.budget}/> },
    amount('overPrice', 'Giá vượt ĐM'),
    { id: 'overdue', label: 'Dòng quá hạn', align: 'right', sort: row => row.overdue, render: row => row.overdue },
    { id: 'quantity', label: 'Vượt KL / ngoài ĐM', align: 'right', sort: row => row.overQuantity + row.outside, render: row => `${row.overQuantity} / ${row.outside}` },
    { id: 'documents', label: 'Thiếu CT', align: 'right', sort: row => row.missingDocuments, render: row => row.missingDocuments ?? '—' },
  ]}/>;
}

function BuyerSummary({ rows, pick }: { rows: Overview['buyers']; pick: (id: string, name: string) => void }) {
  const figure = (id: 'proposals' | 'lines' | 'ordered' | 'delivered' | 'late' | 'overPrice' | 'missingDocuments', label: string) => ({ id, label, align: 'right' as const, sort: (row: Overview['buyers'][number]) => row[id], render: (row: Overview['buyers'][number]) => row[id] });
  return <CompactDataTable label="Theo nhân viên mua hàng" rows={rows} rowKey={row => row.id} columns={[
    { id: 'name', label: 'Nhân viên', sort: row => row.name, render: row => row.id === unassigned ? row.name : <Button data-record-detail size="small" sx={{ px: 0, minWidth: 0 }} title="Lọc tổng quan theo người mua này" onClick={() => pick(row.id, row.name)}>{row.name}</Button> },
    figure('proposals', 'Đề xuất'), figure('lines', 'Dòng vật tư'), figure('ordered', 'Dòng đã đặt'), figure('delivered', 'Dòng đã giao'), figure('late', 'Dòng trễ'), figure('overPrice', 'Dòng vượt giá'), figure('missingDocuments', 'Dòng thiếu CT'),
  ]}/>;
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
  return <Box sx={{ p: 1.75, maxWidth: 760 }} aria-busy={result.isPlaceholderData || undefined}><Pending loading={Boolean(month) && result.isPending} error={result.error} retry={() => void result.refetch()}/>{value && children(value)}</Box>;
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
  const max = Math.max(1, ...value.daily.map(row => row.ok + row.risk + row.late));
  const final = [...value.daily].reverse().find(row => !row.future);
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
    <Box role="img" aria-label={`Lũy kế đơn trong tháng. Đúng hạn ${final?.ok ?? 0}, nguy cơ ${final?.risk ?? 0}, chậm ${final?.late ?? 0}`}
      sx={{ display: 'grid', gridTemplateColumns: `repeat(${value.daily.length},minmax(0,1fr))`, minHeight: 104, gap: '2px' }}>
      {value.daily.map(row => <Stack key={row.day} justifyContent="flex-end" alignItems="center" sx={{ minWidth: 0 }}
        title={`Ngày ${row.day} · ${row.ok} đúng hạn, ${row.risk} nguy cơ, ${row.late} chậm`}>
        <Stack justifyContent="flex-end" gap="1px" sx={{ width: '100%', height: 96, borderBottom: 1, borderColor: 'divider' }}>
          {(['late', 'risk', 'ok'] as const).map(key => row[key] > 0 && <Box key={key} sx={{ height: `${row[key] / max * 100}%`, backgroundColor: colors[key], '&:first-of-type': { borderRadius: '3px 3px 0 0' } }}/>)}
        </Stack>
        <Typography variant="caption" color="text.secondary" sx={{ fontSize: 10.5 }}>{row.day % 5 === 1 ? row.day : '\u00a0'}</Typography>
      </Stack>)}
    </Box>
    <Stack direction="row" gap={1} flexWrap="wrap">
      {([['ok', 'Đúng hạn'], ['risk', 'Nguy cơ'], ['late', 'Chậm']] as const).map(([key, label]) => <Stack key={key} direction="row" gap={.6} alignItems="center">
        <Box aria-hidden sx={{ width: 10, height: 10, borderRadius: .5, bgcolor: colors[key] }}/><Typography variant="body2">{label} {final?.[key] ?? 0}</Typography></Stack>)}
    </Stack>
  </Stack>;
}

function Distribution({ value }: { value: Overview }) {
  const d = value.distribution;
  const [year, month] = value.month.split('-');
  return <Stack gap={1}>
    <Typography variant="body2" color="text.secondary">Tháng {month}/{year}: {d.total} đơn. Tháng trước: {value.previous.total} đơn.</Typography>
    <BarList label="Tình trạng đơn hàng" bars={([['urgent', 'Đề xuất gấp'], ['normal', 'Đề xuất không gấp'], ['outside', 'Vượt hoặc ngoài định mức'], ['unconfirmed', 'Chờ xác nhận nhận hàng']] as const)
      .map(([key, label]) => ({ key, label, value: d[key], text: <>{d[key]} <Typography component="span" variant="caption" color="text.secondary">tháng trước {value.previous[key]}</Typography></>, tone: key === 'urgent' ? 'danger' : undefined }))}/>
  </Stack>;
}
