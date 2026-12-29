import { useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Box, Button, IconButton, Popover, Stack, Typography } from '@mui/material';
import { vietnamToday } from '../money';
import { WorkspaceIcon } from '../../WorkspaceIcon';
import { color } from '../../ui';

const years = { from: 2000, to: 2200 };

/** One button for the month and the year of the results. */
export default function PeriodPicker() {
  const [params, setParams] = useSearchParams();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const today = vietnamToday();
  const now = { year: Number(today.slice(0, 4)), month: Number(today.slice(5, 7)) };
  const year = Number(params.get('year')) || now.year;
  const month = Number(params.get('month')) || now.month;
  const [shown, setShown] = useState(year);
  const pick = (nextYear: number, nextMonth: number) => {
    const next = new URLSearchParams(params);
    next.set('year', String(nextYear)); next.set('month', String(nextMonth));
    setParams(next); setAnchor(null);
  };
  const previous = now.month === 1 ? { year: now.year - 1, month: 12 } : { year: now.year, month: now.month - 1 };
  return <>
    <Button variant="outlined" color="inherit" aria-haspopup="dialog" aria-expanded={Boolean(anchor)} aria-label={`Kỳ kết quả: Tháng ${month}/${year}`} startIcon={<WorkspaceIcon name="calendar" size={17}/>} sx={{ whiteSpace: 'nowrap', borderColor: color.lineStrong }}
      onClick={event => { setShown(year); setAnchor(event.currentTarget); }}>Tháng {month}/{year}</Button>
    <Popover open={Boolean(anchor)} anchorEl={anchor} onClose={() => setAnchor(null)} anchorOrigin={{ vertical: 'bottom', horizontal: 'left' }} transformOrigin={{ vertical: -6, horizontal: 'left' }} slotProps={{ paper: { role: 'dialog', 'aria-label': 'Chọn kỳ kết quả' } }}>
      <Stack gap={1} sx={{ p: 1.5, width: 268 }}>
        <Stack direction="row" alignItems="center" justifyContent="space-between">
          <IconButton size="small" aria-label="Năm trước" disabled={shown <= years.from} onClick={() => setShown(shown - 1)}><Box component="span" sx={{ display: 'flex', transform: 'rotate(180deg)' }}><WorkspaceIcon name="chevron" size={18}/></Box></IconButton>
          <Typography variant="h6" component="span" aria-live="polite">Năm {shown}</Typography>
          <IconButton size="small" aria-label="Năm sau" disabled={shown >= years.to} onClick={() => setShown(shown + 1)}><WorkspaceIcon name="chevron" size={18}/></IconButton>
        </Stack>
        <Box sx={{ display: 'grid', gridTemplateColumns: 'repeat(4,1fr)', gap: .5 }}>{Array.from({ length: 12 }, (_, index) => index + 1).map(value => {
          const chosen = shown === year && value === month;
          return <Button key={value} size="small" variant={chosen ? 'contained' : 'text'} color={chosen ? 'primary' : 'inherit'} aria-pressed={chosen} aria-label={`Tháng ${value}/${shown}`} sx={{ minWidth: 0 }} onClick={() => pick(shown, value)}>T{value}</Button>;
        })}</Box>
        <Stack direction="row" gap={.5}><Button size="small" fullWidth variant="outlined" onClick={() => pick(now.year, now.month)}>Tháng này</Button><Button size="small" fullWidth variant="outlined" onClick={() => pick(previous.year, previous.month)}>Tháng trước</Button></Stack>
      </Stack>
    </Popover>
  </>;
}
