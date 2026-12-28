import { useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Link as RouterLink } from 'react-router-dom';
import { Alert, Box, Button, ButtonBase, MenuItem, Paper, Stack, TextField, Typography } from '@mui/material';
import { useSession } from '../../session';
import { WorkspaceIcon } from '../../WorkspaceIcon';
import { queryString, salesApi, useCapabilities, useLookups, useSalesQuery } from '../api';
import { normalizeVietnamese } from '../liveFilters';
import { Heading, Panel, QueryState, useCommand } from '../shared';

type Destination = readonly [url: string, label: string, description: string];
type SettingsSection = {
  title: string;
  icon: 'account' | 'sales' | 'organization' | 'data';
  destinations: readonly Destination[];
};

function SettingsGroup({ title, icon, destinations }: SettingsSection) {
  return <Paper component="section" variant="outlined" sx={{ borderRadius: 2, overflow: 'hidden', height: '100%' }}>
    <Stack direction="row" alignItems="center" gap={1.25} sx={{ px: 2, py: 1.5, bgcolor: '#f4f8f7', borderBottom: '1px solid', borderColor: 'divider' }}>
      <Box sx={{ display: 'flex', p: 1, borderRadius: 1.25, color: 'primary.dark', bgcolor: 'primary.light' }}><WorkspaceIcon name={icon}/></Box>
      <Typography component="h2" variant="h6">{title}</Typography>
    </Stack>
    <Box component="ul" sx={{ listStyle: 'none', p: .75, m: 0 }}>
      {destinations.map(([url, label, description]) => <Box component="li" key={url}>
        <ButtonBase component={RouterLink} to={url} aria-label={'Mở ' + label} sx={{
          display: 'flex', width: '100%', justifyContent: 'space-between', textAlign: 'left', py: 1.4, px: 1.25, gap: 1,
          borderRadius: 1.25, '&:hover': { bgcolor: 'action.hover' },
          '&.Mui-focusVisible': { outline: '2px solid', outlineColor: 'primary.main', outlineOffset: -2 },
        }}>
          <Box component="span">
            <Typography component="span" variant="body2" fontWeight={700} display="block">{label}</Typography>
            <Typography component="span" variant="body2" color="text.secondary" display="block" mt={.35}>{description}</Typography>
          </Box>
          <Box component="span" sx={{ display: 'flex', color: 'primary.main' }}><WorkspaceIcon name="chevron"/></Box>
        </ButtonBase>
      </Box>)}
    </Box>
  </Paper>;
}

export default function SalesSettings() {
  const session = useSession();
  const caps = useCapabilities();
  const [search, setSearch] = useState('');
  const admin = ['director', 'admin'].includes(session.data?.salesRole ?? session.data?.user.role ?? '');
  const accountAdmin = ['director', 'admin'].includes(session.data?.user.role ?? '');
  const automation: Destination[] = [['/sales/catalogs', 'Danh mục kinh doanh', 'Tra cứu loại dịch vụ, lĩnh vực và nguồn cơ hội.']];
  if (caps.data?.canManageTargets) automation.unshift(
    ['/sales/settings/alerts', 'Ngưỡng cảnh báo', 'Chọn thời gian sắp đến hạn, chậm cập nhật và đứng giai đoạn.'],
    ['/sales/reports', 'Báo cáo định kỳ', 'Cấu hình lịch, người nhận và mẫu báo cáo.'],
  );
  const sections: SettingsSection[] = [
    { title: 'Tài khoản của tôi', icon: 'account', destinations: [
        ['/account', 'Hồ sơ cá nhân', 'Xem thông tin tài khoản và vai trò.'],
        ['/account/password', 'Đổi mật khẩu', 'Đổi mật khẩu của tài khoản đang đăng nhập.'],
        ['/notifications/settings', 'Thông báo cá nhân', 'Chọn cách nhận thông báo và quản lý thiết bị.'],
    ] },
    { title: 'Kinh doanh', icon: 'sales', destinations: automation },
  ];
  const access = session.data?.administration;
  const administration: Destination[] = [];
  if (access?.users) administration.push(['/admin/users?module=sales', 'Nhân viên Kinh doanh', 'Xem tài khoản và quyền Kinh doanh trong phạm vi quản lý.']);
  if (access?.organizations) administration.push(['/admin/organizations', 'Công ty & đơn vị', 'Quản lý cơ cấu và đơn vị kinh doanh.']);
  if (access?.audit) administration.push(['/admin/audit-logs', 'Nhật ký kiểm toán', 'Tra cứu các thay đổi đã ghi nhận.']);
  if (administration.length) sections.push({ title: 'Tài khoản & tổ chức', icon: 'organization', destinations: administration });
  if (admin && accountAdmin) sections.push(
    { title: 'Dữ liệu & tệp', icon: 'data', destinations: [
          ['/sales/transfer', 'Xuất & nhập dữ liệu', 'Xuất dữ liệu trong phạm vi và xem trước tệp nhập mẫu.'],
          ['/settings', 'Chính sách tệp', 'Chọn loại và dung lượng tệp được phép tải lên.'],
          ['/files', 'Tệp quản trị', 'Xem các tệp được cấp quyền.'],
    ] },
  );
  const filter = normalizeVietnamese(search);
  const visible = sections.map(section => ({
    ...section,
    destinations: section.destinations.filter(([, label, description]) => normalizeVietnamese(`${section.title} ${label} ${description}`).includes(filter)),
  })).filter(section => section.destinations.length);

  return <Stack gap={{ xs: 2, md: 2.5 }}>
    <Heading title="Cài đặt" actions={
      <TextField type="search" label="Tìm cài đặt" placeholder="Ví dụ: mật khẩu, cảnh báo" value={search}
        onChange={event => setSearch(event.target.value)} sx={{ width: { xs: '100%', sm: 310 }, bgcolor: 'background.paper' }}/>
    }/>
    <QueryState error={caps.error} retry={caps.refetch}/>
    {visible.length === 0 && <Alert severity="info" action={<Button onClick={() => setSearch('')}>Xóa tìm kiếm</Button>}>Không tìm thấy mục cài đặt phù hợp.</Alert>}
    <Box sx={{ display: 'grid', gridTemplateColumns: { xs: 'minmax(0,1fr)', md: 'repeat(2,minmax(0,1fr))' }, gap: 2 }}>
      {visible.map(section => <SettingsGroup key={section.title} {...section}/>)}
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
  const grants = session.data?.salesMemberships ?? session.data?.memberships ?? [];
  const wide = (session.data?.salesRole ?? session.data?.user.role) === 'director' || grants.some(grant => grant.companyId === company && grant.businessUnitId === null);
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
