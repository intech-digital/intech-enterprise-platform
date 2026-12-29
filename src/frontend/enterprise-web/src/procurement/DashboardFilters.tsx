import { Box, Checkbox, FormControlLabel, TextField } from '@mui/material';
import { useSession } from '../session';
import { DashboardFilterBar, vietnamToday, type AppliedFilter } from '../ui';
import type { Choice } from './api';
import { ProjectPicker, scopeFilters } from './scope';
import { choice, date, Pick } from './shared';
import { useProcurementContext } from './Workspace';

export interface PeriodFilter { fromDate: string; toDate: string; buyer: Choice | null }
export const noPeriod: PeriodFilter = { fromDate: '', toDate: '', buyer: null };

const periods = [choice('month', 'Tháng này'), choice('quarter', 'Quý này'), choice('year', 'Năm nay')];
export function periodDates(period: string, today: string) {
  const [year, month] = today.split('-').map(Number);
  const first = period === 'year' ? 1 : period === 'quarter' ? Math.floor((month - 1) / 3) * 3 + 1 : month;
  const last = period === 'year' ? 12 : period === 'quarter' ? first + 2 : month;
  const day = (value: Date) => value.toISOString().slice(0, 10);
  return { fromDate: day(new Date(Date.UTC(year, first - 1, 1))), toDate: day(new Date(Date.UTC(year, last, 0))) };
}

/** Project scope, period and buyer in one bar. The scope is shared with every Procurement page; the rest belongs to the dashboard and the report. */
export function DashboardFilters({ value, change, buyers, assigned }: { value: PeriodFilter; change: (value: PeriodFilter) => void; buyers: Choice[]; assigned?: number }) {
  const context = useProcurementContext();
  const user = useSession().data?.user;
  const today = vietnamToday();
  const scope = scopeFilters(context.availableProjects, context);
  const [company, ...others] = scope;
  const set = (part: Partial<PeriodFilter>) => change({ ...value, ...part });
  const custom = Boolean(value.fromDate || value.toDate);
  const period = periods.find(row => { const dates = periodDates(row.id, today); return dates.fromDate === value.fromDate && dates.toDate === value.toDate; });
  const mine = value.buyer?.id === user?.id;
  const people = value.buyer && !buyers.some(row => row.id === value.buyer?.id) ? [...buyers, value.buyer] : buyers;
  const dateLabel = period?.name ?? [value.fromDate && 'từ ' + date(value.fromDate), value.toDate && 'đến ' + date(value.toDate)].filter(Boolean).join(' ');
  const applied: AppliedFilter[] = [
    ...(context.project ? [{ key: 'project', label: 'Dự án: ' + (context.project.code || context.project.name), remove: () => context.setScope('project', '') }] : []),
    ...scope.filter(row => row.value).map(row => ({ key: row.key, label: row.label + ': ' + (row.choices.find(item => item.id === row.value)?.name ?? '—'), remove: () => context.setScope(row.key, '') })),
    ...(custom ? [{ key: 'period', label: 'Ngày đề xuất: ' + dateLabel, remove: () => set({ fromDate: '', toDate: '' }) }] : []),
    ...(value.buyer ? [{ key: 'buyer', label: mine ? 'Tôi phụ trách mua' : 'Người mua: ' + value.buyer.name, remove: () => set({ buyer: null }) }] : []),
  ];
  const pick = (row: typeof scope[number]) => <Pick key={row.key} label={row.label} value={row.choices.some(item => item.id === row.value) ? row.value : ''} set={id => context.setScope(row.key, id)} choices={row.choices} all={row.all}/>;
  const field = (key: 'fromDate' | 'toDate', label: string) => <TextField label={label} type="date" value={value[key]} error={Boolean(value.fromDate && value.toDate && value.fromDate > value.toDate)}
    onChange={event => set({ [key]: event.target.value })}/>;
  return <DashboardFilterBar applied={applied} reset={() => { change(noPeriod); context.clearScope(); }} advanced={<>
    {others.filter(row => row.choices.length).map(pick)}
    {field('fromDate', 'Ngày đề xuất từ')}{field('toDate', 'Ngày đề xuất đến')}
    <Pick label="Người mua" value={value.buyer?.id ?? ''} choices={people} all="Tất cả người mua" set={id => set({ buyer: people.find(row => row.id === id) ?? null })}/>
  </>}>
    <Box sx={{ flex: { xs: '1 1 100%', sm: '0 1 260px' }, minWidth: 0 }}><ProjectPicker projects={context.projects} selected={context.projectId} recent={context.recentProjects} choose={id => context.setScope('project', id)} all/></Box>
    {pick(company)}
    <Pick label="Kỳ, theo ngày đề xuất" value={period?.id ?? (custom ? 'custom' : '')} choices={custom && !period ? [...periods, choice('custom', 'Khoảng tự chọn')] : periods} all="Mọi thời gian"
      set={id => { if (id !== 'custom') set(id ? periodDates(id, today) : { fromDate: '', toDate: '' }); }}/>
    {user && <FormControlLabel label={assigned ? `Tôi phụ trách mua (${assigned})` : 'Tôi phụ trách mua'} sx={{ mx: 0 }}
      control={<Checkbox size="small" checked={mine} onChange={event => set({ buyer: event.target.checked ? choice(user.id, user.displayName) : null })}/>}/>}
  </DashboardFilterBar>;
}
