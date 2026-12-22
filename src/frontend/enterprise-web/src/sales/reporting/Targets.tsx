import { useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Alert, Button, MenuItem, Stack, TextField, Typography } from '@mui/material';
import { useLookups, useSalesQuery, queryString } from '../api';
import type { Page } from '../contracts';
import { moneyCents, vietnamToday } from '../money';
import { Heading, Pager, Panel, QueryState, useCommand } from '../shared';
import { TargetMatrix, targetAmounts, targetRowKey, type TargetRow } from './TargetMatrix';

interface Edit { year: string; row: TargetRow; values: string[] }
const pageSize = 15;
const batchLimit = 50;
const years = Array.from({ length: 201 }, (_, index) => String(2000 + index));

export default function Targets() {
  const [params, setParams] = useSearchParams();
  const today = vietnamToday();
  const year = params.get('year') || today.slice(0, 4);
  const company = params.get('companyId');
  const unit = params.get('businessUnitId');
  const owner = params.get('ownerId');
  const page = Math.max(1, Number(params.get('page')) || 1);
  const month = year === today.slice(0, 4) ? Number(today.slice(5, 7)) : 12;
  const [editing, setEditing] = useState(false);
  const [drafts, setDrafts] = useState<Record<string, Edit>>({});
  const [saved, setSaved] = useState(0);
  const lookup = useLookups();
  const filters = { year, companyId: company, businessUnitId: unit, ownerId: owner, page, size: pageSize };
  const query = useSalesQuery<Page<TargetRow>>(['target-matrix', filters], '/targets/matrix' + queryString(filters));
  const pendingEdits = Object.entries(drafts).filter(([, edit]) => edit.year === year);
  const payload = pendingEdits.map(([key, edit]) => ({ key, edit, months: targetAmounts(edit) }));
  const scopeLabel = (row: TargetRow) => {
    const code = lookup.data?.companies.find(item => item.id === row.companyId)?.code || 'Công ty';
    const squad = lookup.data?.units.find(item => item.id === row.businessUnitId)?.name;
    return `${code} · ${squad || 'Toàn công ty'}`;
  };
  const command = useCommand();
  const valid = payload.every(item => item.months.every(amount => amount !== null));
  const updating = command.isPending;

  const filter = (field: string, value: string) => {
    const next = new URLSearchParams(params);
    if (value) next.set(field, value); else next.delete(field);
    if (field !== 'page') next.delete('page');
    setSaved(0);
    setParams(next);
  };
  const change = (row: TargetRow, values: string[]) => {
    const key = `${year}/${targetRowKey(row)}`;
    setSaved(0);
    setDrafts(current => {
      const edit = { year, row: current[key]?.row ?? row, values };
      const next = { ...current };
      const amounts = targetAmounts(edit);
      if (amounts.every((amount, index) => amount !== null && moneyCents(amount) === moneyCents(edit.row.months[index]))) delete next[key];
      else next[key] = edit;
      return next;
    });
  };

  return <Stack gap={2}>
    <Panel>
      <Stack gap={1.5}>
        <Heading title="Chỉ tiêu doanh số" actions={<>
          <TextField select label="Năm chỉ tiêu" value={year} disabled={updating} sx={{ width: 130 }} onChange={event => filter('year', event.target.value)}>
            {!years.includes(year) && <MenuItem value={year} disabled>{year}</MenuItem>}
            {years.map(value => <MenuItem key={value} value={value}>{value}</MenuItem>)}
          </TextField>
          {!!lookup.data?.units.some(item => !company || item.companyId === company) && <TextField select label="Đơn vị kinh doanh" value={unit ?? ''} disabled={updating} sx={{ minWidth: 170 }} onChange={event => filter('businessUnitId', event.target.value)}>
            <MenuItem value="">Tất cả đơn vị</MenuItem>{lookup.data.units.filter(item => !company || item.companyId === company).map(item => <MenuItem key={item.id} value={item.id}>{item.name}</MenuItem>)}
          </TextField>}
          {!editing && query.data?.items.some(row => row.canEdit) && <Button variant="outlined" onClick={() => setEditing(true)}>Sửa chỉ tiêu năm</Button>}
        </>}/>
        <Typography variant="body2" color="text.secondary"><strong>Đơn vị triệu đồng.</strong> Dòng dưới mỗi tháng là doanh số đã đạt.</Typography>
        <QueryState pending={query.isPending} error={query.error || lookup.error} retry={query.refetch}/>
        {query.data?.total === 0 && <Typography color="text.secondary" py={2}>Không có nhân viên kinh doanh trong phạm vi đang chọn.</Typography>}
        {!!query.data?.items.length && <TargetMatrix key={year} rows={query.data.items} month={month} editing={editing} pending={updating}
          drafts={Object.fromEntries(pendingEdits.map(([, edit]) => [targetRowKey(edit.row), edit]))}
          scopeLabel={scopeLabel} change={change}/>}
        {query.data && query.data.total > pageSize && <Pager page={page} size={pageSize} total={query.data.total} onPage={value => filter('page', String(value))}/>}
        {editing && <>
          <Stack direction="row" alignItems="center" flexWrap="wrap" gap={1}>
            <Button variant="contained" color="success" disabled={updating || !payload.length || !valid || payload.length > batchLimit} onClick={async () => {
              try {
                await command.mutateAsync({ path: '/targets/batch', body: payload.map(({ edit, months }) => ({
                  target: { companyId: edit.row.companyId, businessUnitId: edit.row.businessUnitId, ownerId: edit.row.ownerId, year: Number(edit.year), months },
                  versions: edit.row.versions,
                })) });
                setDrafts(current => {
                  const next = { ...current };
                  for (const { key } of payload) delete next[key];
                  return next;
                });
                setSaved(payload.length);
              } catch { /* The form retains the edits and displays the server error below. */ }
            }}>{updating ? 'Đang lưu…' : `Lưu chỉ tiêu ${year}`}</Button>
            <Button disabled={updating} onClick={() => {
              if (Object.keys(drafts).length && !window.confirm('Bỏ các thay đổi chỉ tiêu chưa lưu?')) return;
              setDrafts({}); setEditing(false); setSaved(0); command.reset();
            }}>Đóng chỉnh sửa</Button>
            <Typography variant="caption" color="text.secondary">{payload.length ? `${payload.length} dòng chưa lưu trong năm ${year}.` : 'Nhập ô Cả năm rồi bấm Tab để chia đều 12 tháng, hoặc sửa từng tháng.'}</Typography>
          </Stack>
          {!valid && <Alert severity="error">Nhập số tiền hợp lệ ở các ô được đánh dấu.</Alert>}
          {payload.length > batchLimit && <Alert severity="error">Một lượt lưu hỗ trợ tối đa {batchLimit} dòng.</Alert>}
          <QueryState error={command.error}/>
        </>}
        {saved > 0 && <Alert severity="success">Đã lưu chỉ tiêu của {saved} dòng.</Alert>}
      </Stack>
    </Panel>
  </Stack>;
}
