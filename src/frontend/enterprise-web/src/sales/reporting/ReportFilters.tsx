import { MenuItem, Stack, TextField } from '@mui/material';
import { useSearchParams } from 'react-router-dom';
import { useLookups } from '../api';
import { vietnamToday } from '../money';
import { useUrlFilter } from '../liveFilters';

const validYear = (value: string) => /^[0-9]{4}$/.test(value) && Number(value) >= 2000 && Number(value) <= 2200 ? value : null;

function useParam() {
  const [params, setParams] = useSearchParams();
  const change = (key: string, value: string) => {
    const next = new URLSearchParams(params);
    if (value) next.set(key, value); else next.delete(key);
    setParams(next);
  };
  return [params, change] as const;
}

export function PeriodFields() {
  const [params, change] = useParam();
  const today = vietnamToday();
  const year = useUrlFilter('year', today.slice(0, 4), validYear);
  return <>
    <TextField select label="Tháng kết quả" value={String(Number(params.get('month') || today.slice(5, 7)))} sx={{ minWidth: 118 }} onChange={event => change('month', event.target.value)}>
      {Array.from({ length: 12 }, (_, i) => <MenuItem key={i + 1} value={String(i + 1)}>Tháng {i + 1}</MenuItem>)}
    </TextField>
    <TextField label="Năm kết quả" value={year.value} sx={{ width: 104 }} slotProps={{ htmlInput: { inputMode: 'numeric', maxLength: 4 } }}
      onChange={event => year.setValue(event.target.value)} error={validYear(year.value) === null}/>
  </>;
}

export function UnitField() {
  const [params, change] = useParam();
  const units = useLookups().data?.units;
  const company = params.get('companyId');
  return <TextField select label="Đơn vị kinh doanh" value={units ? params.get('businessUnitId') || '' : ''} sx={{ minWidth: 175 }} onChange={event => change('businessUnitId', event.target.value)}>
    <MenuItem value="">Tất cả đơn vị</MenuItem>{units?.filter(row => !company || row.companyId === company).map(row => <MenuItem key={row.id} value={row.id}>{row.name}</MenuItem>)}
  </TextField>;
}

export default function ReportFilters() {
  return <Stack direction="row" gap={1} flexWrap="wrap" alignItems="center"><PeriodFields/><UnitField/></Stack>;
}
