import { useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Link as RouterLink } from 'react-router-dom';
import { Alert, Box, Button, MenuItem, Stack, TextField, Typography } from '@mui/material';
import { useSession } from '../../session';
import { queryString, salesApi, useCapabilities, useLookups, useSalesQuery } from '../api';
import { Heading, Panel, QueryState, useCommand } from '../shared';

type Destination = readonly [url: string, label: string, description: string];

function SettingsGroup({ title, destinations }: { title: string; destinations: readonly Destination[] }) {
  return <Panel title={title}>
    <Stack divider={<Box sx={{ borderTop: '1px solid', borderColor: 'divider' }}/>}>
      {destinations.map(([url, label, description]) => <Stack key={url} direction={{ xs: 'column', sm: 'row' }} alignItems={{ xs: 'start', sm: 'center' }} justifyContent="space-between" gap={1} py={1.25}>
        <Box><Typography component="h3" variant="body2" fontWeight={700}>{label}</Typography><Typography variant="caption" color="text.secondary">{description}</Typography></Box>
        <Button component={RouterLink} to={url} variant="outlined" aria-label={'Mở ' + label}>Mở</Button>
      </Stack>)}
    </Stack>
  </Panel>;
}

export default function SalesSettings() {
  const session = useSession();
  const caps = useCapabilities();
  const admin = ['director', 'admin'].includes(session.data?.user.role ?? '');
  const automation: Destination[] = [['/sales/catalogs', 'Danh mục kinh doanh', 'Tra cứu loại dịch vụ, lĩnh vực và nguồn cơ hội.']];
  if (caps.data?.canManageTargets) automation.unshift(
    ['/sales/settings/alerts', 'Ngưỡng cảnh báo', 'Chọn thời gian sắp đến hạn, chậm cập nhật và đứng giai đoạn.'],
    ['/sales/reports', 'Báo cáo định kỳ', 'Cấu hình lịch, người nhận và mẫu báo cáo.'],
  );
  return <Stack gap={2}>
    <Heading title="Cài đặt"/>
    <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', lg: 'repeat(2,minmax(0,1fr))' }, gap: 2, alignItems: 'start' }}>
      <SettingsGroup title="Tài khoản của tôi" destinations={[
        ['/profile', 'Hồ sơ cá nhân', 'Xem thông tin tài khoản và vai trò.'],
        ['/password', 'Đổi mật khẩu', 'Đổi mật khẩu của tài khoản đang đăng nhập.'],
        ['/notifications/settings', 'Thông báo cá nhân', 'Chọn cách nhận thông báo và quản lý thiết bị.'],
      ]}/>
      <SettingsGroup title="Kinh doanh" destinations={automation}/>
      {admin && <>
        <SettingsGroup title="Tài khoản & tổ chức" destinations={[
          ['/users', 'Quản lý tài khoản', 'Tạo, khóa, đặt lại mật khẩu và phân quyền theo phạm vi.'],
          ['/organization', 'Công ty & đơn vị', 'Quản lý cơ cấu và đơn vị kinh doanh.'],
          ['/audit', 'Nhật ký kiểm toán', 'Tra cứu các thay đổi đã ghi nhận.'],
        ]}/>
        <SettingsGroup title="Dữ liệu & tệp" destinations={[
          ['/sales/transfer', 'Sao lưu & nhập dữ liệu', 'Xuất dữ liệu trong phạm vi và xem trước tệp nhập mẫu.'],
          ['/settings', 'Chính sách tệp', 'Chọn loại và dung lượng tệp được phép tải lên.'],
          ['/files', 'Tệp quản trị', 'Xem các tệp được cấp quyền.'],
        ]}/>
      </>}
    </Box>
  </Stack>;
}

interface Thresholds { dueDays: number; slowHours: number; staleDays: number }
const thresholds = [
  { key: 'dueDays', label: 'Sắp đến hạn trước (ngày)', min: 0, max: 30 },
  { key: 'slowHours', label: 'Chậm cập nhật sau (giờ)', min: 1, max: 720 },
  { key: 'staleDays', label: 'Đứng giai đoạn sau (ngày)', min: 1, max: 365 },
] as const;

function ThresholdEditor({ company, unit, rule }: { company: string; unit: string; rule: { version: number; rules: Thresholds } }) {
  const [values, setValues] = useState(() => Object.fromEntries(thresholds.map(({ key }) => [key, String(rule.rules[key])])));
  const [version, setVersion] = useState(rule.version);
  const [saved, setSaved] = useState(false);
  const cache = useQueryClient();
  const command = useMutation({
    mutationFn: () => salesApi<{ version: number }>('/alerts/rules', 'PUT', {
      companyId: company, businessUnitId: unit || null, ...Object.fromEntries(thresholds.map(({ key }) => [key, Number(values[key])])),
    }, version),
    onSuccess: async result => { setVersion(result.version); setSaved(true); await cache.invalidateQueries({ queryKey: ['sales'] }); },
  });
  const scan = useCommand();
  return <Panel title="Thời hạn nhắc việc">
    <Stack component="form" gap={1.5} onSubmit={event => {
      event.preventDefault();
      setSaved(false);
      command.mutate();
    }}>
      <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', md: 'repeat(3,minmax(0,1fr))' }, gap: 1.5 }}>
        {thresholds.map(({ key, label, min, max }) => <TextField key={key} required type="number" label={label} value={values[key]} slotProps={{ htmlInput: { min, max, step: 1 } }} onChange={event => { setValues(old => ({ ...old, [key]: event.target.value })); setSaved(false); }} helperText={`${min}–${max}`} disabled={command.isPending}/>) }
      </Box>
      <Stack direction="row" gap={1} flexWrap="wrap">
        <Button type="submit" variant="contained" color="success" disabled={command.isPending}>Lưu ngưỡng cảnh báo</Button>
        <Button variant="outlined" disabled={scan.isPending || command.isPending} onClick={() => scan.mutate({ path: '/alerts/scan', method: 'POST', body: { companyId: company, businessUnitId: unit || null, ...rule.rules } })}>Đối soát cảnh báo</Button>
      </Stack>
      <QueryState error={command.error || scan.error}/>
      {saved && <Alert severity="success">Đã lưu ngưỡng cảnh báo.</Alert>}
      {scan.isSuccess && <Alert severity="success">Đã đối soát theo ngưỡng đã lưu.</Alert>}
    </Stack>
  </Panel>;
}

export function AlertSettings() {
  const lookup = useLookups();
  const caps = useCapabilities();
  const session = useSession();
  const [selection, setSelection] = useState<string | null>(null);
  const [unit, setUnit] = useState('');
  const companies = lookup.data?.companies ?? [];
  const company = selection ?? (companies.length === 1 ? companies[0].id : '');
  const grants = session.data?.memberships ?? [];
  const wide = session.data?.user.role === 'director' || grants.some(grant => grant.companyId === company && grant.businessUnitId === null);
  const units = lookup.data?.units.filter(row => row.companyId === company && (wide || grants.some(grant => grant.businessUnitId === row.id)));
  const rules = useSalesQuery<{ version: number; rules: Thresholds }>(['alert-rules', company, unit],
    '/alerts/rules' + queryString({ companyId: company, businessUnitId: unit }), !!caps.data?.canManageTargets && !!company && (wide || !!unit));
  if (caps.data && !caps.data.canManageTargets) return <Alert severity="error">Bạn không có quyền cài đặt ngưỡng cảnh báo.</Alert>;
  return <Stack gap={2}>
    <Heading title="Ngưỡng cảnh báo" actions={<Button component={RouterLink} to="/sales/settings">Về Cài đặt</Button>}/>
    <QueryState pending={lookup.isPending || caps.isPending} error={lookup.error || caps.error}/>
    <Panel title="Phạm vi áp dụng"><Stack direction="row" gap={1} flexWrap="wrap">
      <TextField select label="Công ty" value={company} sx={{ minWidth: 180 }} onChange={event => { setSelection(event.target.value); setUnit(''); }}><MenuItem value="">Chọn công ty</MenuItem>{companies.map(row => <MenuItem key={row.id} value={row.id}>{row.code}</MenuItem>)}</TextField>
      {company && <TextField select label="Đơn vị kinh doanh" value={unit} sx={{ minWidth: 200 }} onChange={event => setUnit(event.target.value)}><MenuItem value="">{wide ? 'Toàn công ty' : 'Chọn đơn vị'}</MenuItem>{units?.map(row => <MenuItem key={row.id} value={row.id}>{row.name}</MenuItem>)}</TextField>}
    </Stack></Panel>
    <QueryState pending={rules.isFetching && !rules.data} error={rules.error} retry={rules.refetch}/>
    {rules.data && <ThresholdEditor key={company + ':' + unit} company={company} unit={unit} rule={rules.data}/>}
  </Stack>;
}
