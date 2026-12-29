import { Link as RouterLink, useSearchParams } from 'react-router-dom';
import { Alert, Link, Paper, Stack, Typography } from '@mui/material';
import { normalizeVietnamese } from '../sales/liveFilters';
import LoadingState from '../LoadingState';
import { useSession } from '../session';
import { DataTable, EmptyState, ErrorState, FilterBar, PageHeader, RouteTabs, StatTile, StatusIndicator, TileGrid, type Tone } from '../ui';
import { legacyRules, ruleResults } from './legacy-rules';
import { accountUrl, errorText, roleLabel, userModules, type DirectoryUser } from './model';
import { blockedLabels, groupPermissions, salesRights } from './permissions';
import { useAccountDirectory, useProjectAccess, type ProjectAccess } from './queries';

type Finding = 'ok' | 'inactive' | 'no_access' | 'read_only' | 'blocked' | 'compare';
const findings: Record<Finding, { label: string; detail: string; tone: Tone }> = {
  ok: { label: 'Đã có quyền', detail: 'Có quyền làm việc trên ERP.', tone: 'success' },
  inactive: { label: 'Ngừng hoạt động', detail: 'Giữ nguyên trạng thái, không tự kích hoạt.', tone: 'neutral' },
  no_access: { label: 'Chưa có quyền', detail: 'Có liên kết Legacy nhưng chưa vào được phân hệ.', tone: 'danger' },
  read_only: { label: 'Chỉ có quyền xem', detail: 'Mới có quyền xem chuyển từ Legacy. Cần cấp vai trò dự án nếu còn làm nghiệp vụ.', tone: 'warning' },
  blocked: { label: 'Quyền chưa hiệu lực', detail: 'Đã cấp nhưng tài khoản hoặc dự án chưa đủ điều kiện.', tone: 'warning' },
  compare: { label: 'Cần người phụ trách xác nhận', detail: 'ERP chưa lưu vai trò cũ nên không tự kết luận.', tone: 'info' },
};
type Row = { id: string; user: DirectoryUser; module: 'sales' | 'procurement'; legacyRole: string | null; erpRole: string; scope: string; legacyRights: string; erpRights: string; finding: Finding; note?: string };

function rows(users: DirectoryUser[], access?: ProjectAccess): Row[] {
  const names = new Map(access?.permissions.map(row => [row.key, row.meaning]));
  return users.flatMap(user => {
    const result: Row[] = [];
    const modules = userModules(user);
    if (user.linkedSales) {
      const role = modules.sales?.role;
      result.push({ id: user.id + 's', user, module: 'sales', legacyRole: null, erpRole: role ? roleLabel(role, true) : 'Chưa cấp', scope: user.memberships.map(row => [row.company, row.unit].filter(Boolean).join(' · ')).join('; ') || (role === 'director' ? 'Mọi công ty' : '—'),
        legacyRights: 'Chưa lưu trong ERP', erpRights: role ? salesRights.filter(right => right.roles.includes(role)).map(right => right.name).join('; ') : 'Không có', finding: !user.active ? 'inactive' : !role ? 'no_access' : 'compare' });
    }
    if (user.linkedProcurement || user.procurementRole) {
      const grants = (access?.projects ?? []).flatMap(project => project.people.filter(person => person.id === user.id).map(person => ({ project, person })));
      const keys = [...new Set(grants.flatMap(row => row.person.permissions))];
      const director = user.role === 'director';
      const blocked = grants.map(row => row.person.blocked).find(Boolean);
      const imported = [...new Set(grants.flatMap(row => row.person.direct.filter(grant => grant.source === 'legacy').map(grant => names.get(grant.key) ?? grant.key)))];
      result.push({ id: user.id + 'p', user, module: 'procurement', legacyRole: user.procurementRole, erpRole: director ? 'Giám đốc' : [...new Set(grants.flatMap(row => row.person.roles.map(role => role.name)))].join(', ') || (grants.length ? 'Quyền riêng' : 'Chưa cấp'),
        scope: director ? 'Mọi dự án' : grants.map(row => row.project.code).join(', ') || '—', legacyRights: imported.length ? 'Đã chuyển: ' + imported.join('; ') : 'Chưa chuyển quyền nào',
        erpRights: director ? 'Toàn quyền' : keys.length ? groupPermissions(keys.map(code => ({ code, name: '' }))).map(group => group.label).join(', ') : 'Không có',
        finding: !user.active ? 'inactive' : director ? 'ok' : keys.length ? keys.every(key => key.endsWith('.read')) ? 'read_only' : 'ok' : blocked ? 'blocked' : 'no_access', note: blocked ? blockedLabels[blocked] : undefined });
    }
    return result;
  });
}

export default function LegacyPage() {
  const [params, setParams] = useSearchParams();
  const session = useSession().data;
  const users = useAccountDirectory();
  const allowed = session?.administration?.procurementProjects === true;
  const access = useProjectAccess(allowed);
  const rules = params.get('view') === 'rules';
  const values = { module: params.get('module') ?? '', finding: params.get('finding') ?? '', result: params.get('result') ?? '' };
  const search = params.get('q') ?? '';
  const term = normalizeVietnamese(search.trim());
  const patch = (changes: Record<string, string>) => setParams(previous => { for (const [key, value] of Object.entries(changes)) if (value) previous.set(key, value); else previous.delete(key); return previous; }, { replace: true, preventScrollReset: true });
  const all = users.data && (access.data || !allowed) ? rows(users.data, access.data).filter(row => allowed || row.module === 'sales') : [];
  const visible = all.filter(row => (!values.module || row.module === values.module) && (!values.finding || row.finding === values.finding)
    && normalizeVietnamese([row.user.displayName, row.user.username, row.legacyRole, row.erpRole, row.scope].join(' ')).includes(term));
  const visibleRules = legacyRules.filter(row => (!values.module || row.module === values.module) && (!values.result || row.result === values.result) && normalizeVietnamese([row.topic, row.legacy, row.erp, row.basis].join(' ')).includes(term));
  const moduleFilter = { key: 'module', label: 'Phân hệ', options: [{ id: 'sales', label: 'Kinh doanh' }, { id: 'procurement', label: 'Mua hàng' }] };
  const error = users.error ?? access.error;
  return <Stack gap={2}>
    <PageHeader title="Đối soát Legacy">So quyền trên ERP với hai hệ thống cũ. Trang này chỉ đọc và không kết nối tới hệ thống cũ.</PageHeader>
    {error && <ErrorState message={errorText(error)} retry={() => { void users.refetch(); void access.refetch(); }}/>}
    <RouteTabs label="Nội dung đối soát" value={rules ? 'rules' : ''} items={[{ value: '', label: 'Theo tài khoản', to: '?' }, { value: 'rules', label: 'Quy tắc quyền', to: '?view=rules' }]}/>
    {rules ? <>
      <Alert severity="info">So từ mã nguồn của hai hệ thống cũ. Cấu hình riêng từng công ty trên hệ thống cũ chưa được đọc vì chưa có kết nối chỉ đọc.</Alert>
      <Paper variant="outlined" sx={{ borderRadius: 2 }}>
        <FilterBar search={{ label: 'Tìm quy tắc', value: search, onChange: value => patch({ q: value }) }} values={values} onChange={(key, value) => patch({ [key]: value })} onClear={() => patch({ q: '', module: '', result: '' })}
          filters={[moduleFilter, { key: 'result', label: 'Kết quả so sánh', options: Object.entries(ruleResults).map(([id, value]) => ({ id, label: value.label })) }]}/>
        <DataTable label="Quy tắc quyền" rows={visibleRules} rowKey={row => row.id} summary={visibleRules.length + ' quy tắc'} columns={[
          { id: 'topic', label: 'Nghiệp vụ', required: true, minWidth: 160, render: row => <><Typography fontWeight={600}>{row.topic}</Typography><Typography variant="caption" color="text.secondary">{row.module === 'sales' ? 'Kinh doanh' : 'Mua hàng'}</Typography></> },
          { id: 'legacy', label: 'Hệ thống cũ', minWidth: 190, render: row => row.legacy }, { id: 'erp', label: 'ERP', minWidth: 190, render: row => row.erp },
          { id: 'result', label: 'So sánh', render: row => <StatusIndicator tone={ruleResults[row.result].tone}>{ruleResults[row.result].label}</StatusIndicator> },
          { id: 'basis', label: 'Quyết định áp dụng', minWidth: 190, render: row => row.basis ?? '—' },
        ]}/>
      </Paper></> : <>
      {(users.isPending || allowed && access.isPending) && <LoadingState label="Đang đối soát tài khoản"/>}
      {all.length > 0 && <TileGrid label="Kết quả đối soát">{(Object.keys(findings) as Finding[]).filter(key => all.some(row => row.finding === key)).map(key => <StatTile key={key} label={findings[key].label} value={all.filter(row => row.finding === key).length}
        selected={values.finding === key} onClick={() => patch({ finding: values.finding === key ? '' : key })}/>)}</TileGrid>}
      {users.data && <Paper variant="outlined" sx={{ borderRadius: 2 }}>
        <FilterBar search={{ label: 'Tìm tài khoản', value: search, onChange: value => patch({ q: value }) }} values={values} onChange={(key, value) => patch({ [key]: value })} onClear={() => patch({ q: '', module: '', finding: '' })}
          filters={[moduleFilter, { key: 'finding', label: 'Kết quả', options: Object.entries(findings).map(([id, value]) => ({ id, label: value.label })) }]}/>
        <DataTable label="Đối soát tài khoản" storageKey="legacy" rows={visible} rowKey={row => row.id} summary={visible.length + ' dòng'} columns={[
          { id: 'user', label: 'Tài khoản', required: true, minWidth: 150, sort: row => row.user.displayName, render: row => <><Link data-record-detail component={RouterLink} to={accountUrl(row.user.id, 'access')} fontWeight={600}>{row.user.displayName}</Link><Typography variant="caption" color="text.secondary" display="block">{row.user.username}</Typography></> },
          { id: 'module', label: 'Phân hệ', sort: row => row.module, render: row => row.module === 'sales' ? 'Kinh doanh' : 'Mua hàng' },
          { id: 'legacyRole', label: 'Vai trò cũ', render: row => row.legacyRole ?? 'Chưa lưu' }, { id: 'erpRole', label: 'Vai trò ERP', render: row => row.erpRole }, { id: 'scope', label: 'Phạm vi ERP', minWidth: 130, render: row => row.scope },
          { id: 'legacyRights', label: 'Quyền cũ', minWidth: 160, render: row => row.legacyRights }, { id: 'erpRights', label: 'Quyền ERP hiệu lực', minWidth: 180, render: row => row.erpRights },
          { id: 'finding', label: 'Sai lệch', required: true, minWidth: 180, sort: row => findings[row.finding].label, render: row => <><StatusIndicator tone={findings[row.finding].tone}>{findings[row.finding].label}</StatusIndicator><Typography variant="caption" color="text.secondary" display="block">{row.note ?? findings[row.finding].detail}</Typography></> },
        ]} empty={<EmptyState title={all.length ? 'Không có dòng phù hợp' : 'Chưa có tài khoản nào liên kết hệ thống cũ'}/>}/>
      </Paper>}
    </>}
  </Stack>;
}
