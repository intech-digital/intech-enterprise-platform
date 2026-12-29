import { useSalesQuery, queryString } from '../api';
import type { Dashboard, Page } from '../contracts';
import { fromMoneyCents, moneyCents, vietnamToday } from '../money';
import type { TargetRow } from './TargetMatrix';

const months = Array.from({ length: 12 }, (_, index) => index);
const sum = (values: bigint[]) => values.reduce((total, value) => total + value, 0n);
const add = (rows: TargetRow[], field: 'months' | 'actualMonths') => months.map(month => sum(rows.map(row => moneyCents(row[field][month]))));

/** Won value and target of each month. A person with a company-wide row and unit rows has the unit results in the company-wide row already, so those count once. */
export function monthlyTotals(rows: TargetRow[]) {
  const whole = new Set(rows.filter(row => !row.businessUnitId).map(row => row.companyId + row.ownerId));
  return { actual: add(rows.filter(row => !row.businessUnitId || !whole.has(row.companyId + row.ownerId)), 'actualMonths'), target: add(rows, 'months') };
}

/** Months after today have no value yet; that is not the same as zero. */
export const reached = (year: number, month: number, today = vietnamToday()) => `${year}-${String(month + 1).padStart(2, '0')}` <= today.slice(0, 7);

const size = 100;
export function useMonthly(data: Dashboard | undefined, scope: { companyId: string | null; businessUnitId: string | null; ownerId: string | null }) {
  const query = useSalesQuery<Page<TargetRow>>(['dashboard-months', data?.year, scope], '/targets/matrix' + queryString({ ...scope, year: data?.year, size }), Boolean(data));
  if (!data || !query.data) return { query };
  if (query.data.total > query.data.items.length) return { query, partial: true };
  const { actual, target } = monthlyTotals(query.data.items);
  const difference = sum(data.salespeople.map(row => moneyCents(row.yearActual))) - sum(actual);
  return { query, actual, target, hasTarget: target.some(value => value > 0n),
    /** What the yearly figure holds but the monthly rows do not, such as deals of a person without a sales seat. */
    missing: difference === 0n ? undefined : fromMoneyCents(difference < 0n ? -difference : difference) };
}
