import { useEffect, useRef } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Checkbox, FormControlLabel } from '@mui/material';
import { DashboardFilterBar, recall, remember, type AppliedFilter } from '../../ui';
import { useLookups } from '../api';
import { vietnamToday } from '../money';
import SalesScope from '../SalesScope';
import { useNames } from '../shared';
import PeriodPicker from './PeriodPicker';
import { UnitField } from './ReportFilters';

const periodKeys = ['year', 'month'] as const;
const scopeKeys = ['companyId', 'businessUnitId', 'ownerId'] as const;
const periodMemory = 'sales.dashboard.period';

/** The address holds the filters, so a reload, a shared link and the Back button keep them. The period also survives a visit to another page. */
export default function DashboardFilters() {
  const [params, setParams] = useSearchParams();
  const names = useNames();
  const me = useLookups().data?.currentUser.id;
  const people = names.lookup.data?.people;
  const first = useRef(true);
  const year = params.get('year') ?? '';
  const month = params.get('month') ?? '';
  useEffect(() => {
    const kept = recall(periodMemory, { year: '', month: '' });
    if (first.current && !year && !month && (kept.year || kept.month)) {
      first.current = false;
      setParams(previous => { for (const key of periodKeys) if (kept[key]) previous.set(key, kept[key]); return previous; }, { replace: true });
      return;
    }
    first.current = false;
    remember(periodMemory, { year, month });
  }, [year, month, setParams]);

  const drop = (...keys: string[]) => { const next = new URLSearchParams(params); for (const key of keys) next.delete(key); setParams(next); };
  const today = vietnamToday();
  const period = [Number(month || today.slice(5, 7)), Number(year || today.slice(0, 4))];
  const [company, unit, owner] = scopeKeys.map(key => params.get(key));
  const applied: AppliedFilter[] = [
    ...(period.join('/') !== [Number(today.slice(5, 7)), Number(today.slice(0, 4))].join('/') ? [{ key: 'period', label: 'Kỳ kết quả: ' + period.join('/'), remove: () => drop(...periodKeys) }] : []),
    ...(company ? [{ key: 'company', label: 'Công ty: ' + names.company(company), remove: () => drop('companyId', 'businessUnitId') }] : []),
    ...(unit ? [{ key: 'unit', label: 'Đơn vị: ' + names.unit(unit), remove: () => drop('businessUnitId') }] : []),
    ...(owner ? [{ key: 'owner', label: 'Phụ trách: ' + names.person(owner), remove: () => drop('ownerId') }] : []),
  ];
  return <DashboardFilterBar applied={applied} reset={() => drop(...periodKeys, ...scopeKeys)} advanced={<UnitField/>}>
    <PeriodPicker/>
    <SalesScope/>
    {me && people?.some(person => person.id === me) && <FormControlLabel label="Liên quan đến tôi" sx={{ mx: 0 }} control={<Checkbox size="small" checked={owner === me} onChange={event => {
      const next = new URLSearchParams(params);
      if (event.target.checked) next.set('ownerId', me); else next.delete('ownerId');
      setParams(next);
    }}/>}/>}
  </DashboardFilterBar>;
}
