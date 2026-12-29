import { useState } from 'react';
import { Box, Table, TableBody, TableCell, TableHead, TableRow, TextField, Typography } from '@mui/material';
import { color } from '../../ui/tokens';
import { fromMoneyCents, money, moneyCents } from '../money';

export interface TargetRow {
  companyId: string;
  businessUnitId: string | null;
  ownerId: string;
  name: string;
  months: string[];
  versions: number[];
  actualMonths: string[];
  canEdit: boolean;
}

const months = Array.from({ length: 12 }, (_, index) => index + 1);
const millionInCents = 100_000_000n;
const decimalFormat = new Intl.NumberFormat('vi-VN');
const sum = (values: bigint[]) => values.reduce((total, value) => total + value, 0n);

function asMillions(value: bigint, edit = false) {
  const whole = value / millionInCents;
  const fraction = (value % millionInCents).toString().padStart(8, '0').replace(/0+$/, '');
  return (edit ? whole.toString() : decimalFormat.format(whole)) + (fraction ? ',' + fraction : '');
}

function fromTargetMillions(raw: string): bigint | null {
  const value = raw.trim();
  if (!value) return 0n;
  if (!/^\d{1,12}([,.]\d{1,8})?$/.test(value)) return null;
  const [whole, fraction = ''] = value.split(/[,.]/);
  return BigInt(whole) * millionInCents + BigInt(fraction.padEnd(8, '0'));
}

export const targetRowKey = (row: TargetRow) => `${row.companyId}/${row.businessUnitId ?? ''}/${row.ownerId}`;

interface Draft { values: string[] }

export function targetAmounts(draft: Draft) {
  return draft.values.map(value => {
    const cents = fromTargetMillions(value);
    return cents == null ? null : fromMoneyCents(cents);
  });
}

interface MatrixProps {
  rows: TargetRow[];
  month: number;
  editing: boolean;
  pending: boolean;
  drafts: Record<string, Draft>;
  scopeLabel: (row: TargetRow) => string;
  change: (row: TargetRow, values: string[]) => void;
}

export function TargetMatrix({ rows, month, editing, pending, drafts, scopeLabel, change }: MatrixProps) {
  return <Box role="region" aria-label="Bảng chỉ tiêu theo tháng" tabIndex={0} sx={{ overflowX: 'auto', maxWidth: '100%', pb: .5 }}>
    <Table size="small" aria-label="Chỉ tiêu doanh số từng sale" sx={{ minWidth: editing ? 1200 : 990, '& th, & td': { px: .75, verticalAlign: 'top' }, '& thead th': { whiteSpace: 'nowrap' } }}>
      <TableHead><TableRow>
        <TableCell scope="col" sx={{ position: 'sticky', left: 0, zIndex: 2, minWidth: 168 }}>Sale</TableCell>
        {editing && <TableCell scope="col" align="right">Cả năm</TableCell>}
        {months.map(value => <TableCell key={value} scope="col" align="right">T{value}</TableCell>)}
        <TableCell scope="col" align="right">Tổng năm</TableCell>
        <TableCell scope="col" align="right">Lũy kế T1–T{month}</TableCell>
      </TableRow></TableHead>
      <TableBody>{rows.map(row => <MatrixRow key={targetRowKey(row)} row={row} month={month} editing={editing} pending={pending}
        draft={drafts[targetRowKey(row)]} scope={scopeLabel(row)} onChange={values => change(row, values)}/>)}</TableBody>
    </Table>
  </Box>;
}

function MatrixRow({ row, month, editing, pending, draft, scope, onChange }: { row: TargetRow; month: number; editing: boolean; pending: boolean; draft?: Draft; scope: string; onChange: (values: string[]) => void }) {
  const [annual, setAnnual] = useState('');
  const annualAmount = fromTargetMillions(annual);
  const values = draft?.values ?? row.months.map(value => asMillions(moneyCents(value), true));
  const planned = values.map(fromTargetMillions);
  const actual = row.actualMonths.map(moneyCents);
  const valid = planned.every(value => value !== null);
  const yearTarget = sum(planned.map(value => value ?? 0n));
  const targetToDate = sum(planned.slice(0, month).map(value => value ?? 0n));
  const actualToDate = sum(actual.slice(0, month));
  const input = editing && row.canEdit;
  const suffix = `${row.name} · ${scope}`;

  return <TableRow hover>
    <TableCell component="th" scope="row" sx={{ position: 'sticky', left: 0, zIndex: 1, bgcolor: 'background.paper', borderInlineEnd: '1px solid ' + color.line }}>
      <Typography variant="body2" fontWeight={700}>{row.name}</Typography>
      <Typography variant="caption" display="block" color="text.secondary">{scope}</Typography>
    </TableCell>
    {editing && <TableCell align="right">{input && <TextField value={annual} size="small" placeholder="Cả năm" disabled={pending} error={annualAmount == null} sx={{ width: 84 }}
      onChange={event => setAnnual(event.target.value)}
      onBlur={() => {
        if (!annual.trim() || annualAmount == null || pending) return;
        // Legacy divides the annual target and rounds each month to 100,000 VND.
        const unit = 10_000_000n;
        const monthly = ((annualAmount + 6n * unit) / (12n * unit)) * unit;
        onChange(months.map(() => asMillions(monthly, true)));
        setAnnual('');
      }}
      onKeyDown={event => { if (event.key === 'Enter') { event.preventDefault(); event.currentTarget.querySelector('input')?.blur(); } }}
      slotProps={{ htmlInput: { 'aria-label': 'Cả năm ' + suffix, inputMode: 'decimal', maxLength: 21, style: { textAlign: 'right', paddingInline: 6 } } }}/>}</TableCell>}
    {months.map((number, index) => <TableCell key={number} align="right">
      {input ? <TextField size="small" value={values[index]} disabled={pending} error={planned[index] == null} sx={{ width: 65 }}
        onChange={event => onChange(values.map((value, i) => i === index ? event.target.value : value))}
        slotProps={{ htmlInput: { 'aria-label': `Tháng ${number} ${suffix}`, inputMode: 'decimal', maxLength: 21, style: { textAlign: 'right', paddingInline: 6 } } }}/>
        : <Typography variant="body2" title={money(row.months[index])}>{planned[index] ? asMillions(planned[index]) : '—'}</Typography>}
      <Typography variant="caption" display="block" title={money(row.actualMonths[index])} color={actual[index] > 0n && actual[index] >= (planned[index] ?? 0n) ? 'success.dark' : 'text.secondary'}>
        {actual[index] === 0n ? '·' : asMillions(actual[index])}
      </Typography>
    </TableCell>)}
    <TableCell align="right">
      <Typography variant="body2" fontWeight={700}>{valid ? asMillions(yearTarget) : '—'}</Typography>
      <Typography variant="caption" color="text.secondary" display="block">{asMillions(sum(actual))}</Typography>
    </TableCell>
    <TableCell align="right" sx={{ minWidth: 100 }}>
      <Typography variant="body2" fontWeight={700} color={targetToDate > 0n ? actualToDate >= targetToDate ? 'success.dark' : 'error.dark' : 'text.secondary'}>
        {valid && targetToDate > 0n ? `${(actualToDate * 100n + targetToDate / 2n) / targetToDate}%` : '—'}
      </Typography>
      {valid && targetToDate > 0n && <Typography variant="caption" color="text.secondary" display="block">
        {actualToDate >= targetToDate ? 'Đạt' : 'Thiếu ' + asMillions(targetToDate - actualToDate)}
      </Typography>}
    </TableCell>
  </TableRow>;
}
