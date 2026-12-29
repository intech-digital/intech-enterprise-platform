import { Box, Button, Chip, LinearProgress, Stack, Typography } from '@mui/material';
import type { ReactNode } from 'react';
import { Register, Section, procLink } from './shared';
import { query, type Project } from './api';
import { StatTile, TileGrid, tones, type Tone } from '../ui';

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
export const compactMoney = (value: Money) => value == null ? '—' : value >= 1e15 ? compactVn.format(value / 1e15) + '\u00a0triệu\u00a0tỷ' : value >= 1_000_000_000 ? compactVn.format(value / 1_000_000_000) + '\u00a0tỷ'
  : value >= 1_000_000 ? compactVn.format(value / 1_000_000) + '\u00a0tr' : money(value);
const count = (value: number | null) => value == null ? '—' : vn.format(value);
const warnings: Record<string, string> = { late: 'Trễ giao', risk: 'Nguy cơ trễ', commitment: 'Chậm cam kết với giám sát', price: 'Vượt giá định mức',
  quantity: 'Vượt khối lượng', outside: 'Ngoài định mức', documents: 'Thiếu chứng từ' };
const colors = { ok: tones.success.fill, risk: tones.warning.fill, late: tones.danger.fill };

export function DashboardOverview({ value, month, changeMonth, changeBuyer, scope, projects, children }: {
  value: Overview; month: string; changeMonth: (value: string) => void;
  changeBuyer: (value: string) => void; scope: { company?: string; unit?: string; projectType?: string }; projects: Project[]; children?: ReactNode;
}) {
  const t = value.totals;
  const flag = (value: number | null, tone: Tone) => value ? tone : undefined;
  return <>
    <TileGrid label="Giá trị mua hàng" min={170}>
      <StatTile label="Tổng giá trị hợp đồng sau VAT" value={compactMoney(t.contract)} exact={money(t.contract)}/>
      <StatTile label="Định mức vật tư" value={compactMoney(t.budget)} exact={money(t.budget)}/>
      <StatTile label="Đã chốt nhà cung cấp" value={compactMoney(t.committed)} exact={money(t.committed)}/>
      <StatTile label="Dự báo chi theo các đề xuất" value={compactMoney(t.forecast)} exact={money(t.forecast)}/>
    </TileGrid>
    <TileGrid label="Sai lệch cần theo dõi" min={170}>
      <StatTile minor label="Quá hạn giao, chưa về" value={count(t.overdue)} tone={flag(t.overdue, 'danger')}/>
      <StatTile minor label="Tổng giá vượt định mức" value={compactMoney(t.overPrice)} exact={money(t.overPrice)} tone={flag(t.overPrice, 'danger')}/>
      <StatTile minor label="Vượt khối lượng / ngoài ĐM" value={`${t.overQuantity} / ${t.outside}`} tone={flag(t.overQuantity || t.outside, 'danger')}/>
      <StatTile minor label="Thiếu chứng từ" value={count(t.missingDocuments)} tone={flag(t.missingDocuments, 'warning')}/>
    </TileGrid>
    <Box sx={{ display: 'grid', gridTemplateColumns: { xs: 'minmax(0,1fr)', md: 'repeat(2,minmax(0,1fr))', xl: '1fr 1.35fr 1fr' }, gap: 1.5 }}>
      <Section title="Cảnh báo cần xử lý"><WarningChart value={value}/></Section>
      <Section title="Lũy kế đơn trong tháng"><MonthlyChart value={value} month={month} changeMonth={changeMonth}/></Section>
      <Section title="Tình trạng đơn hàng"><Distribution value={value}/></Section>
    </Box>
    <Section title="Theo nhân viên mua hàng">
      <Register sortable title="Theo nhân viên mua hàng" rows={value.buyers} rowKey={row => row.id}
        headings={['Nhân viên', 'Đề xuất', 'Dòng', 'Đã đặt', 'Đã giao', 'Trễ', 'Vượt giá', 'Thiếu CT']}
        render={row => [row.id === '00000000-0000-0000-0000-000000000000' ? row.name :
          <Chip key="buyer" data-record-detail label={row.name} size="small" onClick={() => changeBuyer(row.id)}/>,
        row.proposals, row.lines, row.ordered, row.delivered, row.late, row.overPrice, row.missingDocuments]}/>
    </Section>
    {children}
    <Section title="Tổng hợp theo dự án">
      <Register sortable title="Tổng hợp theo dự án" rows={value.projects} rowKey={row => row.id}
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
  const rows = value.warnings.filter(row => row.count > 0 && row.key in warnings).sort((a, b) => b.count - a.count);
  const max = Math.max(1, ...rows.map(row => row.count));
  if (!rows.length) return <Typography color="text.secondary" variant="body2">Không có cảnh báo trong phạm vi đang xem.</Typography>;
  return <Stack gap={1.1}>
    <Typography variant="body2" color="text.secondary">{value.warningLines} dòng vật tư có cảnh báo. Một dòng có thể thuộc nhiều loại.</Typography>
    <Stack component="ul" gap={.9} sx={{ listStyle: 'none', m: 0, p: 0 }}>
      {rows.map(row => <Box component="li" key={row.key} sx={{ display: 'grid', gridTemplateColumns: 'minmax(0,170px) minmax(40px,1fr) 34px', gap: 1.25, alignItems: 'center' }}>
        <Typography variant="body2">{warnings[row.key]}</Typography>
        <Box aria-hidden sx={{ height: 8, borderRadius: 1, bgcolor: 'action.hover' }}><Box sx={{ height: '100%', width: row.count / max * 100 + '%', bgcolor: row.key === 'late' ? colors.late : 'primary.main', borderRadius: 1 }}/></Box>
        <Typography variant="body2" fontWeight={600} textAlign="right" sx={{ fontVariantNumeric: 'tabular-nums' }}>{row.count}</Typography>
      </Box>)}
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
      <Button size="small" variant="outlined" sx={{ minWidth: 28 }} aria-label="Tháng trước" title="Tháng trước" onClick={() => stepMonth(-1)} disabled={activeMonth <= '1901-01'}>‹</Button>
      <Typography variant="body2" fontWeight={700} aria-live="polite">{String(monthNumber).padStart(2, '0')}/{year}</Typography>
      <Button size="small" variant="outlined" sx={{ minWidth: 28 }} aria-label="Tháng sau" title="Tháng sau" onClick={() => stepMonth(1)} disabled={activeMonth >= '9998-12'}>›</Button>
    </Stack>
    <Box role="img" aria-label={`Lũy kế đơn trong tháng. Đúng hạn ${final?.ok ?? 0}, nguy cơ ${final?.risk ?? 0}, chậm ${final?.late ?? 0}`}
      sx={{ display: 'grid', gridTemplateColumns: `repeat(${value.daily.length},minmax(0,1fr))`, minHeight: 104, gap: '2px' }}>
      {value.daily.map(row => <Stack key={row.day} justifyContent="flex-end" alignItems="center" sx={{ minWidth: 0 }}
        title={`Ngày ${row.day} · ${row.ok} đúng hạn, ${row.risk} nguy cơ, ${row.late} chậm`}>
        <Stack justifyContent="flex-end" gap="1px" sx={{ width: '100%', height: 112, borderBottom: 1, borderColor: 'divider' }}>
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
