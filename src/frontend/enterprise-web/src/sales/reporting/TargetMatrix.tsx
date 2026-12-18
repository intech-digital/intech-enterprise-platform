import { useState } from 'react';
import { Box, Button, Stack, TextField, Typography } from '@mui/material';
import { fromMoneyCents, money, moneyCents, validMoney } from '../money';
import { useCommand, QueryState } from '../shared';

export type TargetSnapshot = { values: Record<string, string>; versions: number[]; company: string; unit: string; owner: string; year: string };
const months = Array.from({ length: 12 }, (_, index) => index + 1);

export function TargetMatrix({ amounts, actual, month }: { amounts: string[]; actual: string[]; month: number }) {
  const annual = amounts.reduce((total, value) => total + moneyCents(value), 0n);
  const achieved = actual.reduce((total, value) => total + moneyCents(value), 0n);
  const planned = amounts.slice(0, month).reduce((total, value) => total + moneyCents(value), 0n);
  const ytd = actual.slice(0, month).reduce((total, value) => total + moneyCents(value), 0n);
  const gap = annual > achieved ? annual - achieved : 0n;
  const percent = annual > 0n ? `${(100n * achieved + annual / 2n) / annual}%` : '—';
  return <Stack gap={1.25}>
    <Box role="region" aria-label="Bảng chỉ tiêu theo tháng" tabIndex={0} sx={{ overflowX: 'auto' }}>
      <Box component="table" sx={{ minWidth: 940, width: '100%', borderCollapse: 'collapse', '& th, & td': { textAlign: 'right', p: .75, whiteSpace: 'nowrap', borderBottom: '1px solid', borderColor: 'divider' }, '& th:first-of-type': { textAlign: 'left' } }}>
        <thead><tr><th scope="col">Cả năm</th>{months.map(value => <th key={value} scope="col">T{value}</th>)}<th scope="col">Tổng</th></tr></thead>
        <tbody>
          <tr><th scope="row">Chỉ tiêu</th>{amounts.map((value, index) => <td key={index}>{money(value)}</td>)}<td>{money(fromMoneyCents(annual))}</td></tr>
          <tr><th scope="row">Thực đạt</th>{actual.map((value, index) => <td key={index}>{money(value)}</td>)}<td>{money(fromMoneyCents(achieved))}</td></tr>
        </tbody>
      </Box>
    </Box>
    <Typography variant="body2">Lũy kế {money(fromMoneyCents(ytd))} / {money(fromMoneyCents(planned))} · Đạt năm {percent} · Còn thiếu {money(fromMoneyCents(gap))}</Typography>
  </Stack>;
}

export function TargetEditor({ snapshot, onSaved }: { snapshot: TargetSnapshot; onSaved: () => void }) {
  const [values, setValues] = useState(() => months.map(value => snapshot.values['m' + value]));
  const [annual, setAnnual] = useState('');
  const command = useCommand(onSaved);
  const allocate = () => {
    // Legacy rounds annual / 12 to the nearest tenth of a million VND per month.
    const annualCents = moneyCents(annual);
    const roundingUnit = 10_000_000n;
    const denominator = 12n * roundingUnit;
    const monthly = ((annualCents + denominator / 2n) / denominator) * roundingUnit;
    setValues(months.map(() => fromMoneyCents(monthly)));
  };
  return <Stack component="form" gap={1.5} onSubmit={event => {
    event.preventDefault();
    if (command.isPending || !values.every(validMoney)) return;
    command.mutate({ path: '/targets', body: { target: { companyId: snapshot.company, businessUnitId: snapshot.unit || null, ownerId: snapshot.owner, year: Number(snapshot.year), months: values }, versions: snapshot.versions } });
  }}>
    <Stack direction="row" gap={1} flexWrap="wrap">
      <TextField size="small" label="Chỉ tiêu cả năm (VND)" value={annual} onChange={event => setAnnual(event.target.value)}/>
      <Button type="button" disabled={!validMoney(annual) || command.isPending} onClick={allocate}>Chia cho 12 tháng</Button>
    </Stack>
    <Typography variant="caption" color="text.secondary">Mỗi tháng làm tròn đến 100.000 đồng theo Legacy. Bạn có thể chỉnh lại từng tháng trước khi lưu.</Typography>
    <Box sx={{ display: 'grid', gridTemplateColumns: { xs: 'repeat(2,minmax(0,1fr))', sm: 'repeat(4,minmax(0,1fr))', lg: 'repeat(6,minmax(0,1fr))' }, gap: 1 }}>
      {months.map((month, index) => <TextField key={month} size="small" required label={`Tháng ${month}`} value={values[index]}
        disabled={command.isPending} onChange={event => setValues(old => old.map((value, i) => i === index ? event.target.value : value))}
        slotProps={{ htmlInput: { inputMode: 'decimal', maxLength: 21 } }}/>) }
    </Box>
    <QueryState error={command.error}/>
    <Button type="submit" variant="contained" disabled={command.isPending || !values.every(validMoney)} sx={{ alignSelf: 'flex-start' }}>Lưu 12 tháng chỉ tiêu</Button>
  </Stack>;
}
