import { Box, Button, Chip, LinearProgress, Stack, Typography } from '@mui/material';
import type { ReactNode } from 'react';
import { Register, Section, procLink } from './shared';
import { query, type Project } from './api';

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

const vn = new Intl.NumberFormat('vi-VN');
const currency = new Intl.NumberFormat('vi-VN', { style: 'currency', currency: 'VND' });
const compactVn = new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 2 });
const money = (value: Money) => value == null ? '—' : currency.format(value);
const compactMoney = (value: Money) => value == null ? '—' : value >= 1_000_000_000 ? compactVn.format(value / 1_000_000_000) + ' tỷ'
  : value >= 1_000_000 ? compactVn.format(value / 1_000_000) + ' tr' : money(value);
const count = (value: number | null) => value == null ? '—' : vn.format(value);
const warnings: Record<string, readonly [string, string]> = {
  late: ['Trễ giao', '#b42318'], risk: ['Nguy cơ trễ', '#a55208'], commitment: ['Chậm cam kết với giám sát', '#813d38'],
  price: ['Vượt giá định mức', '#6251a4'], quantity: ['Vượt khối lượng', '#92700d'], outside: ['Ngoài định mức', '#a43769'],
  documents: ['Thiếu chứng từ', '#14734e'],
};
const colors = { ok: '#167d58', risk: '#be620e', late: '#b42318' };

export function DashboardOverview({ value, month, changeMonth, changeBuyer, scope, projects, children }: {
  value: Overview; month: string; changeMonth: (value: string) => void;
  changeBuyer: (value: string) => void; scope: { company?: string; unit?: string; projectType?: string }; projects: Project[]; children?: ReactNode;
}) {
  const t = value.totals;
  const cards = [
    { label: 'Tổng giá trị hợp đồng sau VAT', total: compactMoney(t.contract), exact: money(t.contract), color: 'primary.main' },
    { label: 'Định mức vật tư', total: compactMoney(t.budget), exact: money(t.budget), color: 'primary.main' },
    { label: 'Đã chốt nhà cung cấp', total: compactMoney(t.committed), exact: money(t.committed), color: 'success.main' },
    { label: 'Dự báo chi theo các đề xuất', total: compactMoney(t.forecast), exact: money(t.forecast), color: 'primary.main' },
    { label: 'Quá hạn giao, chưa về', total: count(t.overdue), color: t.overdue ? 'error.main' : 'success.main' },
    { label: 'Tổng giá vượt định mức', total: compactMoney(t.overPrice), exact: money(t.overPrice), color: t.overPrice ? 'error.main' : 'success.main' },
    { label: 'Vượt khối lượng / ngoài ĐM', total: `${t.overQuantity} / ${t.outside}`, color: t.overQuantity || t.outside ? 'error.main' : 'success.main' },
    { label: 'Thiếu chứng từ', total: count(t.missingDocuments), color: t.missingDocuments ? 'warning.main' : 'success.main' },
  ];
  return <>
    <Box sx={{ display: 'grid', gridTemplateColumns: { xs: 'repeat(2,minmax(0,1fr))', lg: 'repeat(4,minmax(0,1fr))', xl: 'repeat(8,minmax(0,1fr))' }, gap: 1.25 }}>
      {cards.map(({ label, total, exact, color }) => <Box key={label} sx={{ backgroundColor: 'background.paper', border: 1, borderColor: 'divider',
        borderLeft: 4, borderLeftColor: color, borderRadius: 2, p: { xs: 1, sm: 1.4 }, minWidth: 0 }}>
        <Typography variant="body2" color="text.secondary" sx={{ lineHeight: 1.3, textTransform: 'uppercase', fontSize: { xs: 11, sm: 12 } }}>{label}</Typography>
        <Typography variant="h6" fontWeight={800} title={exact} sx={{ fontSize: { xs: '1.02rem', sm: '1.25rem' } }}>{total}</Typography>
      </Box>)}
    </Box>
    <Box sx={{ display: 'grid', gridTemplateColumns: { xs: 'minmax(0,1fr)', md: 'repeat(2,minmax(0,1fr))', xl: '1fr 1.35fr 1fr' }, gap: 1.5 }}>
      <Section title="Cảnh báo cần xử lý"><WarningChart value={value}/></Section>
      <Section title="Lũy kế đơn trong tháng"><MonthlyChart value={value} month={month} changeMonth={changeMonth}/></Section>
      <Section title="Tình trạng đơn hàng"><Distribution value={value}/></Section>
    </Box>
    <Section title="Theo nhân viên mua hàng">
      <Register title="Theo nhân viên mua hàng" rows={value.buyers} rowKey={row => row.id}
        headings={['Nhân viên', 'Đề xuất', 'Dòng', 'Đã đặt', 'Đã giao', 'Trễ', 'Vượt giá', 'Thiếu CT']}
        render={row => [row.id === '00000000-0000-0000-0000-000000000000' ? row.name :
          <Chip key="buyer" data-record-detail label={row.name} size="small" onClick={() => changeBuyer(row.id)}/>,
        row.proposals, row.lines, row.ordered, row.delivered, row.late, row.overPrice, row.missingDocuments]}/>
    </Section>
    {children}
    <Section title="Tổng hợp theo dự án">
      <Register title="Tổng hợp theo dự án" rows={value.projects} rowKey={row => row.id}
        headings={['Công ty', 'Dự án', 'Giá trị HĐ sau VAT', 'Định mức vật tư', 'Đã chốt NCC', 'Dự báo', 'Thất thoát', 'Mức dùng định mức', 'Giá vượt ĐM', 'Trễ giao', 'Vượt KL / ngoài ĐM', 'Thiếu CT']}
        render={row => [projects.find(project => project.id === row.id)?.company,
          procLink('/procurement' + query({ ...scope, project: row.id }), `${row.code} · ${row.name}`, true),
          money(row.contract), money(row.budget), money(row.committed), money(row.forecast),
          money(row.loss), <BudgetUsage key="budget-usage" forecast={row.forecast} budget={row.budget}/>, money(row.overPrice), row.overdue,
          `${row.overQuantity} / ${row.outside}`, count(row.missingDocuments)]}/>
    </Section>
  </>;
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

function WarningChart({ value }: { value: Overview }) {
  const parts = value.warnings.filter(row => row.count > 0 && row.key in warnings);
  const sum = parts.reduce((n, row) => n + row.count, 0);
  let position = 0;
  const gradient = parts.map(row => {
    const start = position;
    position += row.count / sum * 100;
    return `${warnings[row.key][1]} ${start}% ${position}%`;
  }).join(', ');
  if (!sum) return <Typography color="text.secondary" variant="body2">Không có cảnh báo trong phạm vi đang xem.</Typography>;
  return <Stack direction="row" gap={2} alignItems="center" flexWrap="wrap">
    <Box aria-hidden="true" sx={{ flex: '0 0 92px', height: 92, borderRadius: '50%', display: 'grid', placeItems: 'center',
      background: `conic-gradient(${gradient})` }}>
      <Box sx={{ backgroundColor: 'background.paper', borderRadius: '50%', width: 63, height: 63,
        display: 'grid', placeItems: 'center', fontWeight: 800 }}>{value.warningLines}</Box>
    </Box>
    <Stack component="ul" sx={{ m: 0, pl: 2, flex: '1 1 160px' }}>
      {parts.map(row => <Typography key={row.key} component="li" variant="body2" sx={{ '&::marker': { color: warnings[row.key][1] } }}>
        {warnings[row.key][0]} · {row.count}
      </Typography>)}
    </Stack>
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
      <Button size="small" variant="outlined" sx={{ minWidth: 28 }} aria-label="Tháng trước" onClick={() => stepMonth(-1)} disabled={activeMonth <= '1901-01'}>‹</Button>
      <Typography variant="body2" fontWeight={700} aria-live="polite">{String(monthNumber).padStart(2, '0')}/{year}</Typography>
      <Button size="small" variant="outlined" sx={{ minWidth: 28 }} aria-label="Tháng sau" onClick={() => stepMonth(1)} disabled={activeMonth >= '9998-12'}>›</Button>
    </Stack>
    <Box role="img" aria-label={`Lũy kế đơn trong tháng. Đúng hạn ${final?.ok ?? 0}, nguy cơ ${final?.risk ?? 0}, chậm ${final?.late ?? 0}`}
      sx={{ display: 'grid', gridTemplateColumns: `repeat(${value.daily.length},minmax(0,1fr))`, minHeight: 104, gap: '2px' }}>
      {value.daily.map(row => <Stack key={row.day} justifyContent="flex-end" alignItems="center" sx={{ minWidth: 0 }}
        title={`Ngày ${row.day} · ${row.ok} đúng hạn, ${row.risk} nguy cơ, ${row.late} chậm`}>
        <Stack justifyContent="flex-end" sx={{ width: '100%', height: 88, borderRadius: 1, overflow: 'hidden', backgroundColor: 'action.hover' }}>
          {(['late', 'risk', 'ok'] as const).map(key => row[key] > 0 && <Box key={key} sx={{ height: `${row[key] / max * 100}%`, backgroundColor: colors[key] }}/>)}
        </Stack>
        <Typography variant="caption" color="text.secondary" sx={{ fontSize: 9 }}>{row.day % 5 === 1 ? row.day : '\u00a0'}</Typography>
      </Stack>)}
    </Box>
    <Stack direction="row" gap={1} flexWrap="wrap">
      <Chip label={`Đúng hạn ${final?.ok ?? 0}`} size="small" variant="outlined"/>
      <Chip label={`Nguy cơ ${final?.risk ?? 0}`} size="small" variant="outlined"/>
      <Chip label={`Chậm ${final?.late ?? 0}`} size="small" variant="outlined"/>
    </Stack>
  </Stack>;
}

function Distribution({ value }: { value: Overview }) {
  const d = value.distribution;
  const rows = [
    { name: 'Đề xuất gấp', key: 'urgent', color: 'error.main' },
    { name: 'Đề xuất không gấp', key: 'normal', color: 'success.main' },
    { name: 'Vượt ngoài định mức', key: 'outside', color: 'warning.main' },
    { name: 'Chờ xác nhận nhận hàng', key: 'unconfirmed', color: 'info.main' },
  ] as const;
  return <Stack gap={1.25}>
    {rows.map(row => <Box key={row.name}>
      <Stack direction="row" justifyContent="space-between" gap={1}>
        <Typography variant="body2">{row.name}</Typography><Typography variant="body2" fontWeight={700}>
          {d[row.key]} · tháng trước {value.previous[row.key]}
        </Typography>
      </Stack>
      <Box aria-hidden="true" sx={{ height: 4, mt: .5, backgroundColor: 'action.hover', borderRadius: 1 }}>
        <Box sx={{ height: '100%', width: `${d[row.key] / Math.max(1, d.total) * 100}%`, backgroundColor: row.color, borderRadius: 1 }}/>
      </Box>
    </Box>)}
    <Typography color="text.secondary" variant="body2">Tổng {d.total} đơn · Tháng trước {value.previous.total} đơn</Typography>
  </Stack>;
}
