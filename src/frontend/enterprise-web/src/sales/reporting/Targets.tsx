import { TargetEditor, TargetMatrix, type TargetSnapshot } from './TargetMatrix';
import { useSearchParams } from 'react-router-dom';
import { useState } from 'react';
import { Alert, Box, Button, MenuItem, Stack, TextField, Typography } from '@mui/material';
import { useCapabilities, useLookups, useSalesQuery, queryString } from '../api';
import type { Group, Page, Target } from '../contracts';
import { DataTable, Heading, Panel, QueryState, useNames } from '../shared';
import { money, vietnamToday } from '../money';
import { useDashboard } from './Dashboard';

export default function Targets() {
  const [params, setParams] = useSearchParams();
  const year = params.get('year') ?? vietnamToday().slice(0, 4);
  const owner = params.get('ownerId') ?? '';
  const company = params.get('companyId') ?? '';
  const unit = params.get('businessUnitId') ?? '';
  const [snapshot, setSnapshot] = useState<TargetSnapshot | null>(null);
  const apply = (key: string, value: string) => {
    const next = new URLSearchParams(params);
    if (value) next.set(key, value); else next.delete(key);
    if (key === 'companyId') { next.delete('businessUnitId'); next.delete('ownerId'); }
    setSnapshot(null);
    setParams(next);
  };
  const editing = snapshot?.company === company && snapshot.unit === unit && snapshot.owner === owner && snapshot.year === year ? snapshot : null;
  const lookup = useLookups(); const caps = useCapabilities(); const names = useNames(); const dashboard = useDashboard();
  const people = [...new Map((lookup.data?.people || []).filter(p => p.role === 'sale' && (!company || p.companyId === company)).map(p => [p.id, p])).values()];
  const targets = useSalesQuery<Page<Target>>(['targets', year, owner, company, unit], '/targets' + queryString({ year, ownerId: owner, companyId: company, businessUnitId: unit, size: 12, exactUnit: true }), !!owner && !!company);
  const actuals = useSalesQuery<Group[]>(['target-actuals', year, owner, company, unit], '/targets/actuals' + queryString({ year, ownerId: owner, companyId: company, businessUnitId: unit }), !!owner && !!company);
  const rows = targets.data?.items.filter(t => t.companyId === company && t.businessUnitId === (unit || null)) || [];
  return <Stack gap={2}><Heading title="Chỉ tiêu doanh số" description="Chỉ tiêu tháng và năm theo nhân viên. Giá trị lũy kế được tính trên máy chủ."/><Panel><Stack direction="row" flexWrap="wrap" gap={1}><TextField label="Năm chỉ tiêu" type="number" value={year} onChange={e => apply('year', e.target.value)} slotProps={{ htmlInput: { min: 2000, max: 2200 } }} sx={{ width: 130 }}/><TextField select label="Công ty" value={company} sx={{ minWidth: 150 }} onChange={e => apply('companyId', e.target.value)}><MenuItem value="">Chọn công ty</MenuItem>{lookup.data?.companies.map(c => <MenuItem key={c.id} value={c.id}>{c.code}</MenuItem>)}</TextField><TextField select label="Đơn vị kinh doanh" value={unit} sx={{ minWidth: 180 }} onChange={e => apply('businessUnitId', e.target.value)}><MenuItem value="">Toàn công ty</MenuItem>{lookup.data?.units.filter(u => u.companyId === company).map(u => <MenuItem key={u.id} value={u.id}>{u.name}</MenuItem>)}</TextField><TextField select label="Nhân viên kinh doanh" value={owner} sx={{ minWidth: 220 }} onChange={e => apply('ownerId', e.target.value)}><MenuItem value="">Chọn nhân viên</MenuItem>{people.map(p => <MenuItem key={p.id} value={p.id}>{p.displayName}</MenuItem>)}</TextField></Stack></Panel>
    {owner && company && <Panel title={'Chỉ tiêu ' + names.person(owner)} action={caps.data?.canManageTargets && targets.data && !editing && <Button variant="contained" onClick={() => setSnapshot({ values: Object.fromEntries(Array.from({ length: 12 }, (_, i) => ['m' + (i + 1), rows.find(r => r.month === i + 1)?.amount || '0'])), versions: Array.from({ length: 12 }, (_, i) => rows.find(r => r.month === i + 1)?.version || 0), company, unit, owner, year })}>Sửa chỉ tiêu năm</Button>}><QueryState pending={targets.isPending} error={targets.error}/>{editing ? <><TargetEditor snapshot={editing} onSaved={() => setSnapshot(null)}/><Button onClick={() => setSnapshot(null)}>Đóng biểu mẫu, tải chỉ tiêu mới</Button></> : <><QueryState pending={actuals.isPending} error={actuals.error}/>{targets.data && actuals.data && <TargetMatrix amounts={Array.from({ length: 12 }, (_, index) => rows.find(row => row.month === index + 1)?.amount ?? '0')} actual={Array.from({ length: 12 }, (_, index) => actuals.data.find(row => row.key === String(index + 1))?.value ?? '0')} month={year === vietnamToday().slice(0, 4) ? Number(vietnamToday().slice(5, 7)) : 12}/>}</>}</Panel>}
    {!owner && <Alert severity="info">Chọn công ty và nhân viên để xem hoặc giao chỉ tiêu. Người xem và sale không có thao tác ghi.</Alert>}
    <Panel title="Đối chiếu chỉ tiêu và kết quả hiện tại"><Typography color="text.secondary" variant="body2" mb={2}>Số liệu kỳ hiện tại từ API báo cáo. Mục này tổng hợp theo công ty và kỳ đang chọn.</Typography><QueryState pending={dashboard.isPending} error={dashboard.error}/>{dashboard.data && <DataTable rows={dashboard.data.salespeople.map(p => ({ ...p, id: p.ownerId }))} columns={[{ label: 'Nhân viên', render: p => names.person(p.ownerId) }, { label: 'Chỉ tiêu năm', render: p => money(p.yearTarget), right: true }, { label: 'Đạt cả năm', render: p => money(p.yearActual), right: true }, { label: 'Đạt lũy kế', render: p => money(p.ytdActual), right: true }]}/>}</Panel><Box/>
  </Stack>;
}
