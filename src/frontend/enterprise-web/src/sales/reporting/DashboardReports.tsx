import { Button, Stack, Typography } from '@mui/material';
import { Link as RouterLink } from 'react-router-dom';
import { useSession } from '../../session';
import { ClipText, CompactDataTable, DrillDownLink, ExpandableReportSection, StatusIndicator, type Column } from '../../ui';
import { queryString, useSalesQuery } from '../api';
import type { Dashboard, Opportunity, OwnerResult, Page } from '../contracts';
import { businessDate, compactMoney, money, moneyCents } from '../money';
import { Money, QueryState, sourceLabels, Stage, stageLabels, useNames } from '../shared';
import ContactChart from './ContactChart';

type Scope = { companyId: string | null; businessUnitId: string | null; ownerId: string | null };
export const reportId = { biggest: 'sales-biggest', contacts: 'sales-contacts', pipeline: 'sales-pipeline', people: 'sales-people', organization: 'sales-organization', detail: 'sales-detail' } as const;
type Report = keyof typeof reportId;
const nobody = '00000000-0000-0000-0000-000000000000';
/** One million tỷ. Real contracts are far below it, so the amount deserves a second look; nothing is changed or hidden. */
const implausible = 1_000_000_000_000_000n * 100n;

const risks: Record<string, ['danger' | 'warning' | 'success', string]> = { high: ['danger', 'Cao'], mid: ['warning', 'Cần theo dõi'], low: ['success', 'Đã đạt'] };
const against = (actual: string, target: string) => <><Money value={actual}/><Typography variant="caption" display="block" color="text.secondary">/ <Money value={target}/></Typography></>;
const byRole: Record<string, Report[]> = {
  director: ['organization', 'people', 'biggest', 'pipeline', 'contacts', 'detail'],
  manager: ['people', 'biggest', 'pipeline', 'contacts', 'organization', 'detail'],
  sale: ['biggest', 'pipeline', 'contacts', 'people', 'organization', 'detail'],
};

export function DashboardReports({ data, scope, expanded }: { data: Dashboard; scope: Scope; expanded?: boolean }) {
  const names = useNames();
  const role = useSession().data?.user.role ?? '';
  const list = (extra: Record<string, string | boolean>) => '/sales/opportunities' + queryString({ ...scope, ...extra });
  const open = data.stages.filter(row => !['trung', 'mat', 'khong_cs'].includes(row.key)).reduce((total, row) => total + row.count, 0);
  const atRisk = data.salespeople.filter(row => row.risk === 'high').length;
  const section = (report: Report, title: string, rest: Omit<Parameters<typeof ExpandableReportSection>[0], 'id' | 'title'>) =>
    <ExpandableReportSection key={report} id={reportId[report] + (expanded ? '-report' : '')} title={title} defaultOpen={expanded && report !== 'biggest'} {...rest}/>;

  const people: Column<OwnerResult>[] = [
    { id: 'name', label: 'Nhân viên', sort: row => names.person(row.ownerId), render: row => row.ownerId === nobody ? names.person(row.ownerId)
      : <DrillDownLink to={list({ ownerId: row.ownerId, activeOnly: true })}>{names.person(row.ownerId)}</DrillDownLink> },
    { id: 'month', label: 'Tháng: đạt / chỉ tiêu', align: 'right', sort: row => Number(row.monthActual), render: row => against(row.monthActual, row.monthTarget) },
    { id: 'ytd', label: 'Lũy kế: đạt / chỉ tiêu', align: 'right', sort: row => Number(row.ytdActual), render: row => against(row.ytdActual, row.ytdTarget) },
    { id: 'year', label: 'Cả năm: đạt / chỉ tiêu', align: 'right', sort: row => Number(row.yearActual), render: row => against(row.yearActual, row.yearTarget) },
    { id: 'open', label: 'Đang theo / chậm', sort: row => row.open, render: row => <>{row.open} / {row.slow}<Typography variant="caption" display="block" color="text.secondary">{row.load || '—'} · TB {row.idle} ngày</Typography></> },
    { id: 'risk', label: 'Nguy cơ lũy kế', render: row => risks[row.risk] ? <StatusIndicator tone={risks[row.risk][0]}>{risks[row.risk][1]}</StatusIndicator> : 'Chưa đặt chỉ tiêu' },
  ];
  const breakdown = (label: string, link: boolean): Column<Dashboard['serviceStats'][number]>[] => [
    { id: 'key', label, sort: row => sourceLabels[row.key] || row.key, render: row => link && row.key ? <DrillDownLink to={list({ service: row.key, activeOnly: true })}>{row.key}</DrillDownLink> : sourceLabels[row.key] || row.key || '—' },
    { id: 'open', label: 'Đang theo', align: 'right', sort: row => row.open, render: row => row.open },
    { id: 'result', label: 'Trúng / Mất', align: 'right', sort: row => row.won, render: row => `${row.won} / ${row.lost}` },
    { id: 'value', label: 'Giá trị trúng', align: 'right', sort: row => Number(row.wonValue), render: row => <Money value={row.wonValue}/> },
    { id: 'rate', label: 'Tỷ lệ trúng', align: 'right', sort: row => row.winRate, render: row => row.winRate == null ? '—' : row.winRate + '%' },
  ];

  const reports: Record<Report, React.ReactNode> = {
    biggest: section('biggest', 'Cơ hội giá trị lớn', { count: `${open} cơ hội đang theo`, viewAll: { to: list({ activeOnly: true, sort: 'value' }) },
      warning: moneyCents(data.activePipeline) + moneyCents(data.waitingValue) >= implausible && 'Có giá trị lớn bất thường, cần kiểm tra', children: () => <Biggest scope={scope}/> }),
    contacts: section('contacts', 'Khách hàng và cơ hội mới', { count: `Năm ${data.year} · ${data.customerCount} khách hàng trong phạm vi`, viewAll: { to: '/sales/trends' + queryString({ ...scope, year: data.year, month: data.month }) },
      children: () => <Stack sx={{ p: 1.75 }}><ContactChart dashboard={data}/></Stack> }),
    pipeline: section('pipeline', 'Pipeline chi tiết', { count: `${data.stages.reduce((total, row) => total + row.count, 0)} cơ hội, mọi giai đoạn`, viewAll: { to: list({ view: 'board' }), label: 'Mở Pipeline' },
      children: () => <CompactDataTable label="Pipeline chi tiết" size={10} rowKey={row => row.key} rows={Object.keys(stageLabels).map(key => data.stages.find(row => row.key === key) ?? { key, count: 0, value: '0' })} columns={[
        { id: 'stage', label: 'Giai đoạn', render: row => <DrillDownLink to={list({ stage: row.key })}>{stageLabels[row.key]}</DrillDownLink> },
        { id: 'count', label: 'Số cơ hội', align: 'right', sort: row => row.count, render: row => row.count },
        { id: 'value', label: 'Giá trị cơ hội', align: 'right', sort: row => Number(row.value), render: row => <Money value={row.value}/> },
      ]}/> }),
    people: section('people', 'Chỉ tiêu và kết quả từng nhân viên', { count: `${data.salespeople.length} nhân viên · đến tháng ${data.month}/${data.year}`, warning: atRisk > 0 && `${atRisk} nguy cơ không đạt`, viewAll: { to: '/sales/results' + queryString(scope) },
      children: () => <CompactDataTable label="Doanh số nhân viên" size={10} rows={data.salespeople} rowKey={row => row.ownerId} columns={people}/> }),
    organization: section('organization', 'Theo công ty, đơn vị', { count: `${data.blocks.length} công ty · ${data.businessUnits.length} nhóm đơn vị`,
      children: () => <>
        <CompactDataTable label="Theo công ty" rows={data.blocks} rowKey={row => row.companyId} columns={[
          { id: 'company', label: 'Công ty', render: row => <DrillDownLink to={list({ companyId: row.companyId, activeOnly: true })}>{names.company(row.companyId)}</DrillDownLink> },
          { id: 'open', label: 'Đang theo', align: 'right', sort: row => row.open, render: row => row.open },
          { id: 'pipeline', label: 'Giá trị đang theo', align: 'right', sort: row => Number(row.pipeline), render: row => <Money value={row.pipeline}/> },
          { id: 'month', label: 'Tháng: đạt / chỉ tiêu', align: 'right', sort: row => Number(row.monthActual), render: row => against(row.monthActual, row.monthTarget) },
          { id: 'ytd', label: 'Lũy kế: đạt / chỉ tiêu', align: 'right', sort: row => Number(row.ytdActual), render: row => against(row.ytdActual, row.ytdTarget) },
          { id: 'slow', label: 'Chậm', align: 'right', sort: row => row.slow, render: row => row.slow },
        ]}/>
        {data.businessUnits.length > 0 && <CompactDataTable label="Theo đơn vị kinh doanh" rows={data.businessUnits} rowKey={row => row.key} columns={[
          { id: 'unit', label: 'Đơn vị', render: row => row.key === 'unassigned' ? names.unit(null) : <DrillDownLink to={list({ businessUnitId: row.key })}>{names.unit(row.key)}</DrillDownLink> },
          { id: 'count', label: 'Số cơ hội', align: 'right', sort: row => row.count, render: row => row.count },
          { id: 'value', label: 'Giá trị trúng', align: 'right', sort: row => Number(row.value), render: row => <Money value={row.value}/> },
        ]}/>}
      </> }),
    detail: section('detail', 'Báo cáo chi tiết theo dịch vụ, nguồn khách hàng', { count: `${data.serviceStats.length} dịch vụ · ${data.sourceStats.length} nguồn`,
      children: () => <>
        <CompactDataTable label="Theo loại dịch vụ" rows={data.serviceStats} rowKey={row => row.key} columns={breakdown('Dịch vụ', true)}/>
        <CompactDataTable label="Theo nguồn khách hàng" rows={data.sourceStats} rowKey={row => row.key} columns={breakdown('Nguồn khách hàng', false)}
          footer={<Stack direction="row" flexWrap="wrap" gap={1}>
            {[['/sales/targets', 'Chỉ tiêu doanh số'], ['/sales/salespeople', 'Tình trạng sale'], ['/sales/trends', 'Xu hướng khách hàng'], ...(expanded ? [] : [['/sales/reports', 'Báo cáo kinh doanh']])].map(([path, label]) =>
              <Button key={path} size="small" component={RouterLink} to={path + queryString(scope)}>{label}</Button>)}
          </Stack>}/>
      </> }),
  };
  return <>{(byRole[role] ?? byRole.sale).map(report => reports[report])}</>;
}

function Biggest({ scope }: { scope: Scope }) {
  const names = useNames();
  const query = useSalesQuery<Page<Opportunity & { customerName: string }>>(['dashboard-biggest', scope], '/opportunities' + queryString({ ...scope, size: 8, activeOnly: true, sort: 'value' }));
  if (!query.data) return <QueryState pending={query.isPending} error={query.error} retry={query.refetch}/>;
  return <CompactDataTable label="Cơ hội giá trị lớn" rows={query.data.items} rowKey={row => row.id} empty="Chưa có cơ hội đang theo." columns={[
    { id: 'name', label: 'Dự án / cơ hội', render: row => <DrillDownLink to={'/sales/opportunities/' + row.id}>{row.name}</DrillDownLink> },
    { id: 'customer', label: 'Khách hàng', render: row => <ClipText width={200}>{row.customerName}</ClipText> },
    { id: 'stage', label: 'Giai đoạn', render: row => <Stage value={row.stage}/> },
    { id: 'owner', label: 'Phụ trách', render: row => <ClipText width={150}>{names.person(row.ownerId)}</ClipText> },
    { id: 'value', label: 'Giá trị', align: 'right', render: row => <span title={money(row.value)}>{compactMoney(row.value)}</span> },
    { id: 'next', label: 'Việc tiếp theo', render: row => <ClipText width={240}>{[row.nextDate && businessDate(row.nextDate), row.nextAction].filter(Boolean).join(' · ')}</ClipText> },
  ]}/>;
}
