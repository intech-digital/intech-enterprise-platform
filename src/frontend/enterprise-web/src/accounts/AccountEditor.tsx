import { useEffect, useState, type ReactNode } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, Autocomplete, Box, Button, Chip, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel, MenuItem,
  Radio, RadioGroup, Stack, Switch, Tab, Tabs, TextField, Typography } from '@mui/material';
import { coreApi, type Company, type Grant, type Unit, type User } from '../core-api';
import LoadingState from '../LoadingState';
import { DetailDrawer, FormGrid, RecordFacts, Register } from '../procurement/shared';
import { normalizeVietnamese } from '../sales/liveFilters';
import { AccountPurchaseAccess } from './AccountPurchaseAccess';
import { AccountAffiliations } from './OrganizationDirectory';
import { AccountProcurementRoles } from './ScopedRoles';
import { useSession } from '../session';
import { emptyProfile, emptySales, errorText, legacyState, loginState, moduleEditorTabs, moduleRoleLabel, roleLabel, sameScopes, scopeKey, stateLabels, userModules,
  type AccountDetails, type AccountOptions, type DirectoryUser, type Profile } from './model';

const baseSections = [{ id: 'summary', name: 'Tổng quan' }, { id: 'profile', name: 'Thông tin cá nhân' },
  { id: 'organization', name: 'Công ty và tổ chức' }, { id: 'core', name: 'Quyền ERP' }] as const;
const tailSections = [{ id: 'security', name: 'Bảo mật' }, { id: 'legacy', name: 'Liên kết Legacy' }, { id: 'history', name: 'Lịch sử thay đổi' }] as const;
export type EditorSection = typeof baseSections[number]['id'] | typeof moduleEditorTabs[number]['id'] | typeof tailSections[number]['id'];
type Draft = Pick<User, 'username' | 'displayName' | 'role' | 'active'> & { profile: Profile; memberships: Grant[] };
type Props = { id: string; initialSection: EditorSection; actorId?: string; row?: DirectoryUser; companies: Company[]; units: Unit[];
  wholeCompany: (companyId: string) => boolean; options?: AccountOptions; optionsError: Error | null;
  retryOptions: () => void; onClose: () => void; onMessage: (message: string) => void };
type Confirm = 'leave' | 'save' | 'password' | 'sessions' | 'lock' | 'unlock';

const profileFields = [{ key: 'employeeCode', label: 'Mã nhân viên', max: 64 }, { key: 'email', label: 'Email', max: 254 },
  { key: 'phone', label: 'Số điện thoại', max: 40 }, { key: 'position', label: 'Chức vụ', max: 120 }] as const;
const emptyDraft: Draft = { username: '', displayName: '', role: 'viewer', active: true, profile: emptyProfile, memberships: [] };
const draftFrom = (account?: AccountDetails): Draft => account ? { username: account.user.username, displayName: account.user.displayName,
  role: account.user.role, active: account.user.active, profile: account.profile ?? emptyProfile, memberships: account.memberships } : emptyDraft;
const profileValue = (value: string | null) => value?.trim() || null;
const acceptablePassword = (value: string) => value.length >= 12 && value.length <= 128 && value.trim().length > 0;
const liveScope = (value: { active: boolean }) => value.active;

export function AccountEditor(props: Props) {
  const newAccount = props.id === 'new';
  const details = useQuery({ queryKey: ['account-details', props.actorId, props.id], enabled: !newAccount,
    queryFn: ({ signal }) => coreApi<AccountDetails>('/api/core/users/' + props.id + '/account-details', 'GET', undefined, undefined, undefined, signal) });
  if (newAccount || details.data) return <EditorForm {...props} initialAccount={details.data}/>;
  return <DetailDrawer open close={props.onClose} title={props.row?.displayName ?? 'Tài khoản ERP'} subtitle={props.row?.username} wide>
    {details.isPending ? <LoadingState label="Đang tải chi tiết tài khoản"/> : <Alert severity="error"
      action={<Button color="inherit" onClick={() => void details.refetch()}>Tải lại</Button>}>{errorText(details.error)}</Alert>}
  </DetailDrawer>;
}

function EditorForm({ id, initialAccount, row, actorId, initialSection, companies, units, wholeCompany, options, optionsError, retryOptions, onClose, onMessage }:
  Props & { initialAccount?: AccountDetails }) {
  const cache = useQueryClient();
  const procurementEnabled = useSession().data?.moduleAccess?.procurement === true;
  const [account, setAccount] = useState(initialAccount);
  const [draft, setDraft] = useState(() => draftFrom(initialAccount));
  const [sales, setSales] = useState(initialAccount?.sales ?? emptySales);
  const [section, setSection] = useState(initialSection);
  const [password, setPassword] = useState('');
  const [confirm, setConfirm] = useState<Confirm>();
  const [submitted, setSubmitted] = useState(false);
  const [purchaseDirty, setPurchaseDirty] = useState(false);
  const [purchaseBusy, setPurchaseBusy] = useState(false);
  const [notice, setNotice] = useState('');
  const [error, setError] = useState('');
  const [reloadNeeded, setReloadNeeded] = useState(false);
  const isNew = id === 'new';
  const mayEdit = isNew || account?.canEdit === true;
  const mayEditSales = account?.canManageSales === true && !account.redactSales;
  const before = draftFrom(account);
  const salesBefore = account?.sales ?? emptySales;
  const profileChanged = profileFields.some(({ key }) => profileValue(draft.profile[key]) !== profileValue(before.profile[key]));
  const scopeChanged = !sameScopes(before.memberships, draft.memberships);
  const coreChanged = before.role !== draft.role || before.active !== draft.active || scopeChanged;
  const accountChanged = mayEdit && (isNew || coreChanged || profileChanged || before.username !== draft.username.trim() || before.displayName !== draft.displayName.trim());
  const salesChanged = mayEditSales && (sales.enabled !== salesBefore.enabled || sales.role !== salesBefore.role || !sameScopes(sales.scopes, salesBefore.scopes));
  const dirty = accountChanged && !isNew || isNew && (Boolean(draft.username || draft.displayName) || coreChanged || profileChanged)
    || salesChanged || Boolean(password) || purchaseDirty;
  const sections = [...baseSections, ...(isNew ? [] : moduleEditorTabs.map(module => ({ id: module.id, name: module.label }))),
    ...tailSections.filter(item => !isNew || item.id === 'security')];
  const current = sections.find(item => item.id === section) ?? sections[0];
  const usernameError = !/^[a-zA-Z0-9_.-]{3,80}$/.test(draft.username.trim()) ? 'Dùng 3–80 ký tự gồm chữ, số, dấu chấm, gạch dưới hoặc gạch nối.' : '';
  const displayNameError = !draft.displayName.trim() || draft.displayName.trim().length > 120 ? 'Nhập họ tên từ 1 đến 120 ký tự.' : '';
  const emailError = draft.profile.email?.trim() && !/^[^\s@]+@[^\s@]+$/.test(draft.profile.email.trim()) ? 'Nhập địa chỉ email hợp lệ.' : '';
  const scopeError = draft.role !== 'director' && !draft.memberships.length ? 'Chọn ít nhất một phạm vi tổ chức.' : '';
  const passwordError = (isNew || password) && !acceptablePassword(password) ? 'Nhập mật khẩu từ 12 đến 128 ký tự.' : '';
  const endpoint = '/api/core/users' + (isNew ? '' : '/' + id);

  useEffect(() => {
    if (!dirty) return;
    const stop = (event: BeforeUnloadEvent) => { event.preventDefault(); };
    window.addEventListener('beforeunload', stop);
    return () => window.removeEventListener('beforeunload', stop);
  }, [dirty]);

  const refreshLists = async () => {
    await Promise.all([cache.invalidateQueries({ queryKey: ['account-directory', actorId] }), cache.invalidateQueries({ queryKey: ['procurement'] })]);
  };
  const reload = async () => {
    const latest = await coreApi<AccountDetails>(endpoint + '/account-details');
    cache.setQueryData(['account-details', actorId, id], latest);
    setAccount(latest);
    setReloadNeeded(false);
    return latest;
  };
  const save = useMutation({ mutationFn: async (action: Exclude<Confirm, 'leave'>) => {
    setError(''); setNotice('');
    let version = account?.user.version;
    if (action === 'save') {
      if (accountChanged) {
        const payload = { ...draft, username: draft.username.trim(), displayName: draft.displayName.trim(),
          initialPassword: isNew ? password : null };
        const updated = await coreApi<User>(endpoint, isNew ? 'POST' : 'PUT', payload, version);
        if (isNew) return 'Đã tạo tài khoản.';
        version = updated.version;
        setAccount(previous => previous && ({ ...previous, user: updated, profile: draft.profile, memberships: draft.memberships }));
        setNotice('Đã lưu thông tin tài khoản.');
        await refreshLists();
      }
      if (salesChanged) await coreApi(endpoint + '/sales-access', 'PUT', sales, version);
    } else {
      const path = action === 'password' ? '/reset-password' : action === 'sessions' ? '/revoke-sessions' : '/login-lock';
      const input = action === 'password' ? { password } : action === 'sessions' ? undefined : { locked: action === 'lock' };
      await coreApi(endpoint + path, 'POST', input, version);
      setPassword('');
    }
    try {
      const latest = await reload();
      if (action === 'save') { setDraft(draftFrom(latest)); setSales(latest.sales ?? emptySales); }
    } catch {
      setReloadNeeded(true);
    }
    return action === 'password' ? 'Đã đặt lại mật khẩu và thu hồi các phiên đăng nhập.'
      : action === 'sessions' ? 'Đã thu hồi các phiên đăng nhập hiện tại.' : action === 'lock' ? 'Đã khóa đăng nhập.'
        : action === 'unlock' ? 'Đã mở khóa đăng nhập.' : 'Đã lưu thay đổi.';
  }, onSuccess: async message => {
    await refreshLists();
    if (isNew) { onMessage(message); onClose(); }
    else setNotice(message);
  }, onError: failure => setError(errorText(failure)) });

  const busy = save.isPending || purchaseBusy;
  const close = () => { if (!busy) { if (dirty) setConfirm('leave'); else onClose(); } };
  const update = <K extends keyof Draft>(key: K, value: Draft[K]) => setDraft(previous => ({ ...previous, [key]: value }));
  const displayScope = (scope: Grant) => (companies.find(item => item.id === scope.companyId)?.name ?? 'Công ty ngoài phạm vi hiển thị')
    + ' · ' + (scope.businessUnitId ? units.find(item => item.id === scope.businessUnitId)?.name ?? 'Đơn vị ngoài phạm vi hiển thị' : 'Toàn công ty');
  const describeScopeChange = (oldScopes: Grant[], scopes: Grant[]) => <Stack component="ul" sx={{ my: 0, pl: 2.5 }}>
    {scopes.filter(scope => !oldScopes.some(old => scopeKey(old) === scopeKey(scope))).map(scope => <li key={scopeKey(scope)}>Thêm {displayScope(scope)}</li>)}
    {oldScopes.filter(scope => !scopes.some(value => scopeKey(value) === scopeKey(scope))).map(scope => <li key={scopeKey(scope)}>Gỡ {displayScope(scope)}</li>)}
  </Stack>;
  const requestSave = () => {
    setSubmitted(true);
    if (accountChanged) {
      if (usernameError || displayNameError || emailError) { setSection('profile'); return; }
      if (scopeError) { setSection('organization'); return; }
      if (isNew && passwordError) { setSection('security'); return; }
    }
    if (salesChanged && sales.enabled && !sales.scopes.length) { setSection('sales'); return; }
    if (salesChanged || coreChanged && !isNew || isNew && draft.role !== emptyDraft.role) setConfirm('save');
    else save.mutate('save');
  };
  const changePassword = <TextField label={isNew ? 'Mật khẩu ban đầu' : 'Mật khẩu đặt lại'} type="password" autoComplete="new-password"
    value={password} onChange={event => setPassword(event.target.value)} disabled={busy || reloadNeeded}
    error={Boolean(passwordError && (password || submitted))} slotProps={{ htmlInput: { maxLength: 128 } }}
    helperText={passwordError && (password || submitted) ? passwordError : 'Người dùng cần đổi mật khẩu sau khi đăng nhập.'}/>;
  const status = account ? loginState({ ...account.user, locked: account.locked, hasCredential: row?.hasCredential ?? true }) : undefined;
  const nav = <Box component="nav" aria-label="Nhóm thông tin tài khoản">
    <Box sx={{ display: { xs: 'block', md: 'none' } }}>
      <Tabs value={current.id} onChange={(_, value: EditorSection) => setSection(value)} variant="scrollable" scrollButtons="auto" aria-label="Nhóm thông tin">
        {sections.map(item => <Tab key={item.id} value={item.id} label={item.name}/>)}</Tabs>
    </Box>
    <Stack gap={.5} p={1.25} sx={{ display: { xs: 'none', md: 'flex' } }}>
      {sections.map(item => <Button key={item.id} aria-current={current.id === item.id ? 'true' : undefined} onClick={() => setSection(item.id)}
        sx={{ justifyContent: 'flex-start', textAlign: 'left', bgcolor: current.id === item.id ? 'action.selected' : undefined,
          fontWeight: current.id === item.id ? 750 : 500, color: current.id === item.id ? 'primary.main' : 'text.primary' }}>{item.name}</Button>)}
    </Stack>
  </Box>;
  const name = isNew ? 'Tạo tài khoản' : account?.user.displayName ?? row?.displayName ?? 'Tài khoản ERP';
  const viewScopes = (scopes: Grant[]) => scopes.length ? <Stack gap={.75}>{scopes.map(scope => <Typography key={scopeKey(scope)} variant="body2">{displayScope(scope)}</Typography>)}</Stack>
    : <Typography variant="body2" color="text.secondary">Chưa cấp phạm vi.</Typography>;

  return <>
    <DetailDrawer title={name} subtitle={account?.user.username} badge={status && <Chip size="small" variant="outlined"
      color={status === 'active' ? 'success' : 'default'} label={stateLabels[status]}/>} open close={close} navigation={nav}
      footer={<><Button disabled={busy} onClick={close}>{mayEdit || mayEditSales ? 'Hủy' : 'Đóng'}</Button>
        {(mayEdit || mayEditSales) && <Button variant="contained" loading={save.isPending} disabled={busy || reloadNeeded || (!accountChanged && !salesChanged)
          || (isNew && !(draft.username.trim() && draft.displayName.trim()))} onClick={requestSave}>{isNew ? 'Tạo tài khoản' : 'Lưu thay đổi'}</Button>}</>}>
      <Typography component="h3" variant="h6">{current.name}</Typography>
      {notice && <Alert severity="success" onClose={() => setNotice('')}>{notice}</Alert>}
      {error && <Alert severity="error">{error}</Alert>}
      {reloadNeeded && <Alert severity="warning" action={<Button color="inherit" onClick={() => void reload().then(latest => {
        setDraft(draftFrom(latest)); setSales(latest.sales ?? emptySales);
      }).catch(failure => setError(errorText(failure)))}>Tải bản đã lưu</Button>}>Đã ghi thay đổi. Cần tải phiên bản mới để tiếp tục.</Alert>}
      {optionsError && ['organization', 'core', 'sales'].includes(current.id) && <Alert severity="warning"
        action={<Button color="inherit" onClick={retryOptions}>Tải lại</Button>}>Chưa tải đủ danh mục cấp quyền.</Alert>}
      {current.id === 'summary' && <>
        <RecordFacts fields={[
          ['Vai trò ERP', roleLabel(before.role)], ['Mã nhân viên', before.profile.employeeCode || 'Chưa cập nhật'],
          ['Chức vụ', before.profile.position || 'Chưa cập nhật'], ['Trạng thái', status ? stateLabels[status] : 'Chưa tạo tài khoản'],
          ...Object.entries(row ? userModules(row) : {}).map(([code, grant]) => [
            moduleEditorTabs.find(module => module.id === code)?.label ?? code,
            grant.role ? moduleRoleLabel(code, grant.role) : 'Xem quyền đã cấp',
          ] as [string, ReactNode]),
        ]}/>
        {viewScopes(before.memberships)}
        {mayEdit && <Button variant="outlined" onClick={() => setSection('profile')} sx={{ alignSelf: 'start' }}>Chỉnh sửa thông tin</Button>}
      </>}
      {current.id === 'profile' && <FormGrid>
        <TextField label="Tên đăng nhập" required value={draft.username} disabled={!mayEdit || busy} onChange={event => update('username', event.target.value)}
          error={Boolean(usernameError && (submitted || draft.username))} helperText={submitted || draft.username ? usernameError : undefined} slotProps={{ htmlInput: { maxLength: 80 } }}/>
        <TextField label="Họ tên hiển thị" required value={draft.displayName} disabled={!mayEdit || busy} onChange={event => update('displayName', event.target.value)}
          error={Boolean(displayNameError && submitted)} helperText={submitted ? displayNameError : undefined} slotProps={{ htmlInput: { maxLength: 120 } }}/>
        {profileFields.map(field => <TextField key={field.key} label={field.label} disabled={!mayEdit || busy} value={draft.profile[field.key] ?? ''}
          type={field.key === 'email' ? 'email' : field.key === 'phone' ? 'tel' : 'text'} error={field.key === 'email' && Boolean(emailError)}
          helperText={field.key === 'email' ? emailError : undefined} slotProps={{ htmlInput: { maxLength: field.max } }}
          onChange={event => update('profile', { ...draft.profile, [field.key]: event.target.value })}/>)}
      </FormGrid>}
      {current.id === 'organization' && <>
        <ScopeEditor label="Phạm vi tổ chức ERP" grants={draft.memberships} onChange={values => update('memberships', values)}
          companies={companies} units={units} wholeCompany={wholeCompany} disabled={!mayEdit || busy} displayScope={displayScope}/>
        {scopeError && submitted && <Alert severity="error">{scopeError}</Alert>}
        {account && <AccountAffiliations id={id} companies={companies} wholeCompany={wholeCompany} onChanged={async () => {
          await Promise.all([reload(), refreshLists()]);
        }}/>}
      </>}
      {current.id === 'core' && <FormGrid>
        <TextField select label="Vai trò ERP" value={draft.role} onChange={event => update('role', event.target.value)} disabled={!mayEdit || !options || busy}>
          {[...new Set([...(options?.coreRoles ?? []), draft.role])].map(value => <MenuItem key={value} value={value}>{roleLabel(value)}</MenuItem>)}
        </TextField>
        <FormControlLabel label="Tài khoản hoạt động" control={<Switch checked={draft.active} disabled={!mayEdit || busy} onChange={event => update('active', event.target.checked)}/>}/>
      </FormGrid>}
      {current.id === 'sales' && account && <>
        {account.redactSales ? <Alert severity="info">Quyền Kinh doanh nằm ngoài phạm vi bạn được xem.</Alert> : <>
          <RecordFacts fields={[
            ['Truy cập hiện tại', account.salesSummary ? 'Được cấp' : account.sales?.enabled ? 'Chưa có hiệu lực đăng nhập' : 'Chưa cấp quyền'],
            ['Vai trò nghiệp vụ', account.salesSummary ? roleLabel(account.salesSummary.role, true) : 'Không áp dụng'],
            ['Nguồn quyền', account.salesSummary?.source === 'core' ? 'Kế thừa ERP' : account.sales ? 'Cấu hình trực tiếp' : 'Chưa cấp quyền'],
            ['Khách hàng và cơ hội', account.salesSummary?.canWriteOthers ? 'Xem và cập nhật trong phạm vi' : account.salesSummary?.canWriteOwned
              ? 'Xem trong phạm vi, cập nhật hồ sơ phụ trách' : account.salesSummary ? 'Xem trong phạm vi' : 'Không áp dụng'],
            ['Ký duyệt', 'Không áp dụng'],
          ]}/>
          {account.salesSummary?.source === 'core' && (account.salesSummary.companyWide ? <Typography variant="body2">Phạm vi kế thừa toàn hệ thống.</Typography> : viewScopes(account.salesSummary.scope))}
          <ScopeEditor label="Phạm vi cấp trực tiếp" grants={sales.scopes} onChange={scopes => setSales({ ...sales, scopes })}
            companies={companies} units={units} wholeCompany={wholeCompany} disabled={!mayEditSales || busy} displayScope={displayScope}/>
          {mayEditSales && <Stack gap={1}>
            <FormControlLabel label="Cấp quyền Kinh doanh trực tiếp" control={<Switch checked={sales.enabled} disabled={busy}
              onChange={event => setSales({ ...sales, enabled: event.target.checked })}/>}/>
            {sales.enabled && <RadioGroup aria-label="Vai trò nghiệp vụ Kinh doanh" value={sales.role} onChange={event => setSales({ ...sales, role: event.target.value })}>
              {(options?.salesRoles ?? []).map(value => <FormControlLabel key={value} value={value} control={<Radio disabled={busy}/>} label={roleLabel(value, true)}/>)}
            </RadioGroup>}
            {submitted && sales.enabled && !sales.scopes.length && <Alert severity="error">Chọn ít nhất một phạm vi Kinh doanh.</Alert>}
          </Stack>}
        </>}
      </>}
      {account && <Box hidden={current.id !== 'procurement'}>
        <AccountPurchaseAccess accountId={id} role={account.procurementRole} enabled={current.id === 'procurement'} busy={save.isPending}
          onDirty={setPurchaseDirty} onBusy={setPurchaseBusy}/>
        {procurementEnabled && current.id === 'procurement' && <AccountProcurementRoles accountId={id} onChanged={async () => {
          await Promise.all([reload(), refreshLists()]);
        }}/>}
      </Box>}
      {current.id === 'security' && <>
        {account && <RecordFacts fields={[[ 'Trạng thái đăng nhập', status ? stateLabels[status] : null ], [ 'Xác thực ERP', row?.hasCredential === false ? 'Chưa có mật khẩu ERP' : 'Đã thiết lập' ]]}/>}
        {mayEdit && changePassword}
        {account?.canEdit && <Stack direction="row" gap={1} flexWrap="wrap">
          <Button variant="outlined" disabled={!acceptablePassword(password) || busy || reloadNeeded} onClick={() => setConfirm('password')}>Đặt lại mật khẩu</Button>
          <Button variant="outlined" color="warning" disabled={busy || reloadNeeded} onClick={() => setConfirm('sessions')}>Thu hồi phiên đăng nhập</Button>
          {account.user.active && <Button variant="outlined" color="warning" disabled={busy || reloadNeeded}
            onClick={() => setConfirm(account.locked ? 'unlock' : 'lock')}>{account.locked ? 'Mở khóa đăng nhập' : 'Khóa đăng nhập'}</Button>}
        </Stack>}
      </>}
      {current.id === 'legacy' && account && <>
        {row && <RecordFacts fields={[[ 'Trạng thái đối soát', legacyState(row) === 'none' ? 'Chưa ghi nhận đối soát' : legacyState(row) === 'both' ? 'Đã liên kết hai nguồn' : 'Đã liên kết một nguồn' ]]}/>}
        {account.links.length ? <Register title="Tên đăng nhập Legacy" rows={account.links} rowKey={link => link.source + link.normalizedUsername}
          headings={['Nguồn', 'Tên đăng nhập liên kết']} render={link => [moduleEditorTabs.find(module => module.id === link.source)?.label ?? link.source, link.normalizedUsername]}/>
          : <Typography color="text.secondary">Chưa có tên đăng nhập Legacy được lưu riêng.</Typography>}
      </>}
      {current.id === 'history' && account && <Register title="Lịch sử quản trị" rows={account.events} rowKey={event => event.at + event.action}
        headings={['Thời gian', 'Người thực hiện', 'Thay đổi']} render={event => [new Date(event.at).toLocaleString('vi-VN'), event.actor ?? 'Hệ thống', ({
          user_created: 'Tạo tài khoản', user_updated: 'Cập nhật tài khoản', password_reset: 'Đặt lại mật khẩu', password_changed: 'Đổi mật khẩu',
          sessions_revoked: 'Thu hồi phiên', 'identity.sales_access_updated': 'Đổi quyền Kinh doanh',
          'identity.login_locked': 'Khóa đăng nhập', 'identity.login_unlocked': 'Mở khóa đăng nhập',
          'organization.affiliation_added': 'Thêm quan hệ tổ chức', 'organization.affiliation_removed': 'Gỡ quan hệ tổ chức',
          'identity.scoped_role_assigned': 'Cấp vai trò theo dự án', 'identity.scoped_role_revoked': 'Thu hồi vai trò theo dự án',
        } as Record<string, string>)[event.action] ?? event.action]}/>}
    </DetailDrawer>
    <Dialog open={Boolean(confirm)} onClose={() => setConfirm(undefined)} aria-labelledby="confirm-account-title" fullWidth maxWidth="sm">
      <DialogTitle id="confirm-account-title">{confirm === 'leave' ? 'Bỏ thay đổi chưa lưu?' : confirm === 'password' ? 'Xác nhận đặt lại mật khẩu'
        : confirm === 'sessions' ? 'Xác nhận thu hồi phiên' : confirm === 'lock' ? 'Xác nhận khóa đăng nhập'
          : confirm === 'unlock' ? 'Xác nhận mở khóa đăng nhập' : 'Xác nhận thay đổi quyền'}</DialogTitle>
      <DialogContent><Stack gap={1}>
        {confirm === 'leave' && <Typography>Thay đổi đang nhập sẽ bị bỏ khi đóng.</Typography>}
        {(confirm === 'password' || confirm === 'sessions') && <Typography>{name} sẽ cần đăng nhập lại trên các thiết bị đang dùng.</Typography>}
        {confirm === 'lock' && <Typography>Các phiên của {name} sẽ bị thu hồi. Tài khoản cần được mở khóa để đăng nhập lại.</Typography>}
        {confirm === 'unlock' && <Typography>Mở khóa đăng nhập cho {name}.</Typography>}
        {confirm === 'save' && <>
          {draft.role !== before.role && <Typography>Vai trò ERP từ {roleLabel(before.role)} sang {roleLabel(draft.role)}.</Typography>}
          {draft.active !== before.active && <Typography>{draft.active ? 'Kích hoạt' : 'Ngừng hoạt động'} tài khoản.</Typography>}
          {scopeChanged && <><Typography fontWeight={650}>Phạm vi tổ chức ERP</Typography>{describeScopeChange(before.memberships, draft.memberships)}</>}
          {salesChanged && <><Typography fontWeight={650}>Quyền Kinh doanh</Typography>
            <Typography>{account?.salesSummary?.source === 'core' ? 'Kế thừa ERP' : salesBefore.enabled ? roleLabel(salesBefore.role, true) : 'Chưa cấp quyền'} → {sales.enabled ? roleLabel(sales.role, true) : 'Thu hồi quyền'}</Typography>
            {describeScopeChange(salesBefore.scopes, sales.scopes)}</>}
          {!isNew && <Typography color="text.secondary">Các phiên đăng nhập hiện tại sẽ được thu hồi.</Typography>}
        </>}
      </Stack></DialogContent>
      <DialogActions><Button onClick={() => setConfirm(undefined)}>Quay lại</Button><Button variant="contained" color={confirm === 'leave' ? 'error' : 'primary'}
        onClick={() => { const action = confirm; setConfirm(undefined); if (action === 'leave') onClose(); else if (action) save.mutate(action); }}>
        {confirm === 'leave' ? 'Bỏ thay đổi' : 'Xác nhận'}
      </Button></DialogActions>
    </Dialog>
  </>;
}

function ScopeEditor({ label, grants, onChange, companies, units, wholeCompany, disabled, displayScope }: { label: string; grants: Grant[];
  onChange: (grants: Grant[]) => void; companies: Company[]; units: Unit[]; wholeCompany: (companyId: string) => boolean;
  disabled: boolean; displayScope: (scope: Grant) => string }) {
  const [company, setCompany] = useState<Company | null>(null);
  const [unit, setUnit] = useState<Unit | null>(null);
  const allUnits = company && wholeCompany(company.id);
  const candidate = company && (unit || allUnits) ? { companyId: company.id, businessUnitId: unit?.id ?? null } : undefined;
  const filterOptions = <T extends Company>(rows: T[], { inputValue }: { inputValue: string }) => rows.filter(row =>
    normalizeVietnamese(row.code + ' ' + row.name).includes(normalizeVietnamese(inputValue.trim())));
  return <Stack gap={1.25}>
    <Typography variant="subtitle2">{label} · {grants.length}</Typography>
    {grants.map(grant => <Stack key={scopeKey(grant)} direction="row" justifyContent="space-between" alignItems="center" gap={1}>
      <Typography variant="body2">{displayScope(grant)}</Typography>
      {!disabled && <Button size="small" aria-label={'Gỡ ' + displayScope(grant)} onClick={() => onChange(grants.filter(item => item !== grant))}>Gỡ</Button>}
    </Stack>)}
    {!grants.length && <Typography variant="body2" color="text.secondary">Chưa cấp phạm vi.</Typography>}
    {!disabled && <>
      <FormGrid>
        <Autocomplete options={companies.filter(liveScope)} value={company} onChange={(_, value) => { setCompany(value); setUnit(null); }}
          getOptionLabel={row => row.code + ' · ' + row.name} isOptionEqualToValue={(a, b) => a.id === b.id} filterOptions={filterOptions}
          renderInput={params => <TextField {...params} label="Công ty cấp quyền"/>}/>
        <Autocomplete options={units.filter(row => row.active && row.companyId === company?.id)} value={unit} disabled={!company}
          onChange={(_, value) => setUnit(value)} getOptionLabel={row => row.code + ' · ' + row.name} isOptionEqualToValue={(a, b) => a.id === b.id}
          filterOptions={filterOptions} renderInput={params => <TextField {...params} label="Đơn vị cấp quyền" placeholder={allUnits ? 'Toàn công ty' : 'Chọn đơn vị'}/>}/>
      </FormGrid>
      <Button size="small" variant="outlined" sx={{ alignSelf: 'start' }} disabled={!candidate || grants.length >= 50 || grants.some(item => candidate && scopeKey(item) === scopeKey(candidate))}
        onClick={() => { if (candidate) { onChange([...grants, candidate]); setUnit(null); } }}>Thêm phạm vi</Button>
    </>}
  </Stack>;
}
