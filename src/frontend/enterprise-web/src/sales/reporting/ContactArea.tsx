import { AreaChart, series } from '../../ui';
import type { Dashboard } from '../contracts';
import { reached } from './monthly';

export const monthNames = Array.from({ length: 12 }, (_, index) => 'T' + (index + 1));

/** The server sends only months with records: a past month that is left out had none, a month to come has no value yet. */
export function contactMonths(data: Dashboard) {
  const pick = (rows: Dashboard['customerMonths']) => monthNames.map((_, index) => rows.find(row => row.key === String(index + 1))?.count ?? (reached(data.year, index) ? 0 : null));
  const customers = pick(data.customerMonths);
  const opportunities = pick(data.opportunityMonths);
  return { customers, opportunities, total: [...customers, ...opportunities].reduce<number>((sum, value) => sum + (value ?? 0), 0) };
}

export function ContactArea({ data, height }: { data: Dashboard; height?: number }) {
  const { customers, opportunities } = contactMonths(data);
  return <AreaChart label={`Khách hàng và cơ hội mới theo tháng, năm ${data.year}`} whole height={height} categories={monthNames} title={month => `Tháng ${month + 1}/${data.year}`} highlight={data.month - 1} series={[
    { key: 'opportunities', name: 'Cơ hội mới', color: series[2], values: opportunities }, { key: 'customers', name: 'Khách hàng mới', color: series[0], values: customers }]}/>;
}
