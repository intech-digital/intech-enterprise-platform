import { MenuItem, Stack, TextField } from '@mui/material';
import { useSearchParams } from 'react-router-dom';
import { useLookups } from '../api';
import { vietnamToday } from '../money';

export default function ReportFilters() {
  const [params, setParams] = useSearchParams();
  const lookup = useLookups();
  const today = vietnamToday();
  const company = params.get('companyId');
  const change = (key: string, value: string) => {
    const next = new URLSearchParams(params);
    if (value) next.set(key, value); else next.delete(key);
    setParams(next);
  };
  return <Stack direction="row" gap={1} flexWrap="wrap" alignItems="center">
    <TextField select label="Tháng kết quả" value={String(Number(params.get('month') || today.slice(5, 7)))} sx={{ minWidth: 140 }} onChange={event => change('month', event.target.value)}>
      {Array.from({ length: 12 }, (_, i) => <MenuItem key={i + 1} value={String(i + 1)}>Tháng {i + 1}</MenuItem>)}
    </TextField>
    <TextField label="Năm kết quả" type="number" defaultValue={params.get('year') || today.slice(0, 4)} key={params.get('year') || today.slice(0, 4)} sx={{ width: 125 }} slotProps={{ htmlInput: { min: 2000, max: 2200 } }}
      onBlur={event => {
        const year = Number(event.target.value);
        if (Number.isInteger(year) && year >= 2000 && year <= 2200) change('year', String(year));
        else event.target.value = params.get('year') || today.slice(0, 4);
      }}/>
    <TextField select label="Đơn vị kinh doanh" value={params.get('businessUnitId') || ''} sx={{ minWidth: 175 }} onChange={event => change('businessUnitId', event.target.value)}>
      <MenuItem value="">Tất cả đơn vị</MenuItem>{lookup.data?.units.filter(row => !company || row.companyId === company).map(row => <MenuItem key={row.id} value={row.id}>{row.name}</MenuItem>)}
    </TextField>
  </Stack>;
}
