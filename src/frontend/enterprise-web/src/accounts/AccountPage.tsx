import { useEffect, useRef, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, Autocomplete, Box, Button, FormControlLabel, MenuItem, Radio, RadioGroup, Stack, Switch, TextField, Typography } from '@mui/material';
import { useBlocker, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { coreApi, type Company, type Grant, type Unit, type User } from '../core-api';
import LoadingState from '../LoadingState';
import { FormGrid } from '../procurement/shared';
import { normalizeVietnamese } from '../sales/liveFilters';
import { Card, ConfirmDialog, DataTable, EmptyState, ErrorState, Facts, PageHeader, RouteTabs, StatusIndicator, useToast } from '../ui';
import { AccountPurchaseAccess } from './AccountPurchaseAccess';
import { AccountAffiliations } from './OrganizationDirectory';
import { AccountProcurementRoles } from './ScopedRoles';
import { EffectiveRights } from './EffectiveRights';
import { actionLabel, when } from './audit-labels';
import { loginTone, salesDescriptions } from './permissions';
import { useAccountDirectory, useOrganizations } from './queries';
import { useSession } from '../session';
import { accountUrl, editorSection, emptyProfile, emptySales, errorText, legacyState, loginState, moduleEditorTabs, moduleRoles, roleLabel, sameScopes, scopeKey, stateLabels, userModules,
  type AccountDetails, type AccountOptions, type DirectoryUser, type EditorSection, type Profile } from './model';

const sections: { id: EditorSection; name: string }[] = [{ id: 'overview', name: 'Tổng quan' }, { id: 'profile', name: 'Hồ sơ & tổ chức' }, { id: 'access', name: 'Phân hệ & quyền hạn' },
  { id: 'security', name: 'Bảo mật' }, { id: 'history', name: 'Lịch sử & liên kết Legacy' }];
type Draft = Pick<User, 'username' | 'displayName' | 'role' | 'active'> & { profile: Profile; memberships: Grant[] };
type Props = { id: string; actorId?: string; row?: DirectoryUser; companies: Company[]; units: Unit[];
  wholeCompany: (companyId: string) => boolean; options?: AccountOptions; optionsError: Error | null; retryOptions: () => void };
type Confirm = 'save' | 'password' | 'sessions' | 'lock' | 'unlock';

const profileFields = [{ key: 'employeeCode', label: 'Mã nhân viên', max: 64 }, { key: 'email', label: 'Email', max: 254 },
  { key: 'phone', label: 'Số điện thoại', max: 40 }, { key: 'position', label: 'Chức vụ', max: 120 }] as const;
const emptyDraft: Draft = { username: '', displayName: '', role: 'viewer', active: true, profile: emptyProfile, memberships: [] };
const draftFrom = (account?: AccountDetails): Draft => account ? { username: account.user.username, displayName: account.user.displayName,
  role: account.user.role, active: account.user.active, profile: account.profile ?? emptyProfile, memberships: account.memberships } : emptyDraft;
const profileValue = (value: string | null) => value?.trim() || null;
const acceptablePassword = (value: string) => value.length >= 12 && value.length <= 128 && value.trim().length > 0;
const liveScope = (value: { active: boolean }) => value.active;

/** Full-page account workspace: `/admin/users/new` and `/admin/users/:id`. */
export default function AccountPage() {
  const { id = 'new' } = useParams();
  const session = useSession().data;
  const actorId = session?.user.id;
  const newAccount = id === 'new';
  const directory = useAccountDirectory();
  const { companies, units } = useOrganizations();
  const roleOptions = useQuery({ queryKey: ['account-options', actorId], queryFn: () => coreApi<AccountOptions>('/api/core/account-directory/options') });
  const details = useQuery({ queryKey: ['account-details', actorId, id], enabled: !newAccount,
    queryFn: ({ signal }) => coreApi<AccountDetails>('/api/core/users/' + id + '/account-details', 'GET', undefined, undefined, undefined, signal) });
  if (!newAccount && !details.data) return <Stack gap={2}><PageHeader title="Tài khoản ERP"/>
    {details.isPending ? <LoadingState label="Đang tải chi tiết tài khoản"/> : <ErrorState message={errorText(details.error)} retry={() => details.refetch()}/>}</Stack>;
  return <EditorForm key={id} id={id} initialAccount={details.data} row={directory.data?.find(user => user.id === id)} actorId={actorId}
    companies={companies.data ?? []} units={units.data ?? []} options={roleOptions.data} optionsError={companies.error ?? units.error ?? roleOptions.error}
    wholeCompany={companyId => session?.user.role === 'director' || session?.memberships.some(row => row.companyId === companyId && row.businessUnitId === null) === true}
    retryOptions={() => { void companies.refetch(); void units.refetch(); void roleOptions.refetch(); }}/>;
}

function EditorForm({ id, initialAccount, row, actorId, companies, units, wholeCompany, options, optionsError, retryOptions }: Props & { initialAccount?: AccountDetails }) {
  const cache = useQueryClient();
  const navigate = useNavigate();
  const toast = useToast();
  const [params] = useSearchParams();
  const session = useSession().data;
  const procurementEnabled = session?.moduleAccess?.procurement === true;
  const [account, setAccount] = useState(initialAccount);
  const [draft, setDraft] = useState(() => draftFrom(initialAccount));
  const [sales, setSales] = useState(initialAccount?.sales ?? emptySales);
  const [password, setPassword] = useState('');
  const [confirm, setConfirm] = useState<Confirm>();
  const [submitted, setSubmitted] = useState(false);
  const [purchaseDirty, setPurchaseDirty] = useState(false);
  const [purchaseBusy, setPurchaseBusy] = useState(false);
  const [error, setError] = useState('');
  const [reloadNeeded, setReloadNeeded] = useState(false);
  const leaving = useRef(false);
  const isNew = id === 'new';
  const mayEdit = isNew || account?.canEdit === true;
  const mayEditSales = isNew ? session?.user.role === 'director' && draft.role !== 'director' : account?.canManageSales === true && !account.redactSales;
  const before = draftFrom(account);
  const salesBefore = account?.sales ?? emptySales;
  const profileChanged = profileFields.some(({ key }) => profileValue(draft.profile[key]) !== profileValue(before.profile[key]));
  const scopeChanged = !sameScopes(before.memberships, draft.memberships);
  const coreChanged = before.role !== draft.role || before.active !== draft.active || scopeChanged;
  const accountChanged = mayEdit && (isNew || coreChanged || profileChanged || before.username !== draft.username.trim() || before.displayName !== draft.displayName.trim());
  const salesChanged = mayEditSales && (sales.enabled !== salesBefore.enabled || sales.role !== salesBefore.role || !sameScopes(sales.scopes, salesBefore.scopes));
  const dirty = accountChanged && !isNew || isNew && (Boolean(draft.username || draft.displayName) || coreChanged || profileChanged)
    || salesChanged || Boolean(password) || purchaseDirty;
  const section = editorSection(params.get('section'));
  const visibleSections = isNew ? sections.filter(item => ['profile', 'access', 'security'].includes(item.id)) : sections;
  const current = visibleSections.find(item => item.id === section) ?? visibleSections[0];
  const sectionUrl = (next: EditorSection) => accountUrl(id, next, params);
  const setSection = (next: EditorSection) => navigate(sectionUrl(next), { replace: true, preventScrollReset: true });
  const blocker = useBlocker(({ currentLocation, nextLocation }) => !leaving.current && dirty && nextLocation.pathname !== currentLocation.pathname && nextLocation.pathname !== '/login');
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
  const save = useMutation({ mutationFn: async (action: Confirm) => {
    setError('');
    let version = account?.user.version;
    if (action === 'save') {
      if (accountChanged) {
        const payload = { ...draft, username: draft.username.trim(), displayName: draft.displayName.trim(),
          initialPassword: isNew ? password : null };
        const updated = await coreApi<User>(endpoint, isNew ? 'POST' : 'PUT', payload, version);
        if (isNew) {
          setPassword('');
          let message = 'Đã tạo tài khoản.';
          if (salesChanged) await coreApi('/api/core/users/' + updated.id + '/sales-access', 'PUT', sales, updated.version)
            .catch(failure => { message = 'Đã tạo tài khoản nhưng chưa cấp được quyền Kinh doanh. ' + errorText(failure); });
          await refreshLists();
          leaving.current = true;
          navigate(accountUrl(updated.id, 'access', params), { replace: true });
          return message;
        }
        version = updated.version;
        setAccount(previous => previous && ({ ...previous, user: updated, profile: draft.profile, memberships: draft.memberships }));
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
  }, onSuccess: async message => { if (!isNew) await refreshLists(); toast(message, message.includes('chưa cấp được') ? 'error' : 'success'); setSubmitted(false); },
  onError: failure => setError(errorText(failure)) });

  const busy = save.isPending || purchaseBusy;
  const discard = () => { setDraft(draftFrom(account)); setSales(account?.sales ?? emptySales); setPassword(''); setSubmitted(false); setError(''); };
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
      if (scopeError) { setSection('access'); return; }
      if (isNew && passwordError) { setSection('security'); return; }
    }
    if (salesChanged && sales.enabled && !salesEverywhere && !sales.scopes.length) { setSection('access'); return; }
    if (salesChanged || coreChanged && !isNew || isNew && draft.role !== emptyDraft.role) setConfirm('save');
    else save.mutate('save');
  };
  const changePassword = <TextField label={isNew ? 'Mật khẩu ban đầu' : 'Mật khẩu đặt lại'} type="password" autoComplete="new-password"
    value={password} onChange={event => setPassword(event.target.value)} disabled={busy || reloadNeeded}
    error={Boolean(passwordError && (password || submitted))} slotProps={{ htmlInput: { maxLength: 128 } }}
    helperText={passwordError && (password || submitted) ? passwordError : 'Người dùng cần đổi mật khẩu sau khi đăng nhập.'}/>;
  const status = account ? loginState({ ...account.user, locked: account.locked, hasCredential: row?.hasCredential ?? true }) : undefined;
  const name = isNew ? 'Tạo tài khoản' : account?.user.displayName ?? row?.displayName ?? 'Tài khoản ERP';
  const viewScopes = (scopes: Grant[]) => scopes.length ? <Stack gap={.75}>{scopes.map(scope => <Typography key={scopeKey(scope)} variant="body2">{displayScope(scope)}</Typography>)}</Stack>
    : <Typography variant="body2" color="text.secondary">Chưa cấp phạm vi.</Typography>;

  const canSave = mayEdit || mayEditSales;
  const pending = accountChanged || salesChanged;
  const backUrl = '/admin/users?' + (() => { const next = new URLSearchParams(params); next.delete('section'); return next; })();
  const salesEverywhere = sales.role === 'admin';
  const salesInherited = !isNew && !account?.sales && account?.salesSummary?.source === 'core';

  return <Stack gap={2} sx={{ minWidth: 0 }}>
    <PageHeader title={name} status={status && <StatusIndicator tone={loginTone[status]}>{stateLabels[status]}</StatusIndicator>}
      actions={<Button variant="outlined" onClick={() => navigate(backUrl)}>Về danh sách</Button>}>
      {isNew ? 'Nhập hồ sơ, chọn vai trò và phạm vi, đặt mật khẩu ban đầu.' : [account?.user.username, before.profile.employeeCode, before.profile.position || row?.affiliations?.find(item => item.position)?.position].filter(Boolean).join(' · ')}
    </PageHeader>
    <RouteTabs label="Nhóm thông tin tài khoản" value={current.id} items={visibleSections.map(item => ({ value: item.id, label: item.name, to: sectionUrl(item.id) }))}/>
    {error && <Alert severity="error" onClose={() => setError('')}>{error}</Alert>}
    {reloadNeeded && <Alert severity="warning" action={<Button color="inherit" onClick={() => void reload().then(latest => {
      setDraft(draftFrom(latest)); setSales(latest.sales ?? emptySales);
    }).catch(failure => setError(errorText(failure)))}>Tải bản đã lưu</Button>}>Đã ghi thay đổi. Cần tải phiên bản mới để tiếp tục.</Alert>}
    {optionsError && ['profile', 'access'].includes(current.id) && <ErrorState message="Chưa tải đủ danh mục cấp quyền." retry={retryOptions}/>}
    {!isNew && !canSave && <Alert severity="info">Bạn chỉ được xem tài khoản này.</Alert>}

    {current.id === 'overview' && account && <Box sx={twoColumns}>
      <Stack gap={2}>
        <Card title="Thông tin chính" action={mayEdit && <Button size="small" onClick={() => setSection('profile')}>Sửa hồ sơ</Button>}><Facts items={[
          ['Tên đăng nhập', account.user.username], ['Mã nhân viên', before.profile.employeeCode || 'Chưa cập nhật'], ['Email', before.profile.email || 'Chưa cập nhật'],
          ['Chức vụ', before.profile.position || row?.affiliations?.find(item => item.position)?.position || 'Chưa cập nhật'],
          ['Phòng ban', [...new Set(row?.affiliations?.flatMap(item => item.department ? [item.department] : []))].join(', ') || 'Chưa cập nhật'], ['Vai trò ERP', roleLabel(before.role)],
        ]}/></Card>
        <Card title="Phân hệ đang dùng" action={<Button size="small" onClick={() => setSection('access')}>{canSave ? 'Quản lý quyền' : 'Xem quyền'}</Button>}>
          {row && Object.keys(userModules(row)).length === 0 ? <Typography color="text.secondary">Chưa được cấp phân hệ nào.</Typography>
            : <Facts items={Object.entries(row ? userModules(row) : {}).map(([code, assignment]) => [moduleEditorTabs.find(module => module.id === code)?.label ?? code,
              moduleRoles(code, assignment).map(role => role.name).join(', ') || 'Quyền cấp theo dự án'])}/>}
        </Card>
      </Stack>
      <Stack gap={2}>
        <Card title="Phạm vi tổ chức">{viewScopes(before.memberships)}</Card>
        <Card title="Đăng nhập" action={<Button size="small" onClick={() => setSection('security')}>Bảo mật</Button>}><Facts columns={150} items={[
          ['Trạng thái', status && stateLabels[status]], ['Mật khẩu ERP', row?.hasCredential === false ? 'Chưa thiết lập' : 'Đã thiết lập'],
        ]}/></Card>
      </Stack>
    </Box>}

    {current.id === 'profile' && <Stack gap={2}>
      <Card title="Hồ sơ nhân viên"><FormGrid>
        <TextField label="Tên đăng nhập" required value={draft.username} disabled={!mayEdit || busy} onChange={event => update('username', event.target.value)}
          error={Boolean(usernameError && (submitted || draft.username))} helperText={submitted || draft.username ? usernameError : undefined} slotProps={{ htmlInput: { maxLength: 80 } }}/>
        <TextField label="Họ tên hiển thị" required value={draft.displayName} disabled={!mayEdit || busy} onChange={event => update('displayName', event.target.value)}
          error={Boolean(displayNameError && submitted)} helperText={submitted ? displayNameError : undefined} slotProps={{ htmlInput: { maxLength: 120 } }}/>
        {profileFields.map(field => <TextField key={field.key} label={field.label} disabled={!mayEdit || busy} value={draft.profile[field.key] ?? ''}
          type={field.key === 'email' ? 'email' : field.key === 'phone' ? 'tel' : 'text'} error={field.key === 'email' && Boolean(emailError)}
          helperText={field.key === 'email' ? emailError : undefined} slotProps={{ htmlInput: { maxLength: field.max } }}
          onChange={event => update('profile', { ...draft.profile, [field.key]: event.target.value })}/>)}
      </FormGrid></Card>
      {account && <Card><AccountAffiliations id={id} companies={companies} wholeCompany={wholeCompany} onChanged={async () => { await Promise.all([reload(), refreshLists()]); }}/></Card>}
    </Stack>}

    <Box hidden={current.id !== 'access'}><Box sx={twoColumns}>
      <Stack gap={2}>
        <Card title="Vai trò ERP & phạm vi tổ chức" description="Quyết định quyền quản trị và công ty, đơn vị mà tài khoản thuộc về."><Stack gap={2}>
          <FormGrid>
            <TextField select label="Vai trò ERP" value={draft.role} onChange={event => update('role', event.target.value)} disabled={!mayEdit || !options || busy}>
              {[...new Set([...(options?.coreRoles ?? []), draft.role])].map(value => <MenuItem key={value} value={value}>{roleLabel(value)}</MenuItem>)}
            </TextField>
            <FormControlLabel label="Tài khoản hoạt động" control={<Switch checked={draft.active} disabled={!mayEdit || busy} onChange={event => update('active', event.target.checked)}/>}/>
          </FormGrid>
          <ScopeEditor label="Phạm vi tổ chức ERP" grants={draft.memberships} onChange={values => update('memberships', values)}
            companies={companies} units={units} wholeCompany={wholeCompany} disabled={!mayEdit || busy} displayScope={displayScope}/>
          {scopeError && submitted && <Alert severity="error">{scopeError}</Alert>}
        </Stack></Card>
        <Card title="Kinh doanh">{account?.redactSales ? <Alert severity="info">Quyền Kinh doanh nằm ngoài phạm vi bạn được xem.</Alert>
          : draft.role === 'director' ? <Typography>Giám đốc có toàn quyền Kinh doanh trên mọi công ty.</Typography> : <Stack gap={2}>
            {salesInherited && !salesChanged && <Alert severity="info">Đang dùng quyền theo vai trò ERP {roleLabel(before.role)}. Bật cấp quyền riêng để chọn vai trò và phạm vi khác.</Alert>}
            <FormControlLabel label={salesInherited ? 'Cấp quyền Kinh doanh riêng' : 'Cho phép dùng Kinh doanh'} control={<Switch checked={sales.enabled} disabled={!mayEditSales || busy}
              onChange={event => setSales({ ...sales, enabled: event.target.checked, scopes: event.target.checked && !sales.scopes.length ? draft.memberships : sales.scopes })}/>}/>
            {sales.enabled && <>
              <RadioGroup aria-label="Vai trò nghiệp vụ Kinh doanh" value={sales.role} onChange={event => setSales({ ...sales, role: event.target.value })}>
                {(options?.salesRoles ?? [sales.role]).map(value => <FormControlLabel key={value} value={value} control={<Radio disabled={!mayEditSales || busy}/>} sx={{ alignItems: 'flex-start', mb: .75 }}
                  label={<Box sx={{ pt: .9 }}><Typography fontWeight={600}>{roleLabel(value, true)}</Typography><Typography variant="body2" color="text.secondary">{salesDescriptions[value]}</Typography></Box>}/>)}
              </RadioGroup>
              {salesEverywhere ? <Alert severity="info">Quản trị Kinh doanh quản lý mọi công ty đang hoạt động trong phân hệ Kinh doanh.</Alert> : <ScopeEditor label="Phạm vi Kinh doanh" grants={sales.scopes} onChange={scopes => setSales({ ...sales, scopes })}
                companies={companies} units={units} wholeCompany={wholeCompany} disabled={!mayEditSales || busy} displayScope={displayScope}/>}
              {submitted && !salesEverywhere && !sales.scopes.length && <Alert severity="error">Chọn ít nhất một phạm vi Kinh doanh.</Alert>}
            </>}
            {!mayEditSales && <Typography variant="body2" color="text.secondary">Chỉ Giám đốc được thay đổi quyền Kinh doanh.</Typography>}
          </Stack>}
        </Card>
        <Card title="Mua hàng" description="Quyền được cấp theo từng dự án và lưu ngay sau khi xác nhận.">
          {isNew ? <Typography color="text.secondary">Tạo tài khoản trước, sau đó cấp quyền Mua hàng theo dự án tại đây.</Typography> : account && <Stack gap={2.5}>
            {procurementEnabled && current.id === 'access' && <AccountProcurementRoles accountId={id} onChanged={async () => {
              await Promise.all([reload(), refreshLists(), cache.invalidateQueries({ queryKey: ['project-access'] })]);
            }}/>}
            <AccountPurchaseAccess accountId={id} role={account.procurementRole} enabled={current.id === 'access'} busy={save.isPending}
              onDirty={setPurchaseDirty} onBusy={setPurchaseBusy}/>
          </Stack>}
        </Card>
      </Stack>
      <Box sx={{ position: { lg: 'sticky' }, top: 'calc(var(--erp-sticky-top, 0px) + 16px)' }}>
        <EffectiveRights accountId={isNew ? undefined : id} coreRole={draft.role} active={draft.active} changed={pending} enabled={current.id === 'access'}
          sales={account?.redactSales ? 'hidden' : draft.role === 'director' ? 'director' : sales.enabled ? sales.scopes.length || salesEverywhere ? sales.role : null : salesInherited && !salesChanged ? account?.salesSummary?.role ?? null : null}
          salesScopes={(draft.role === 'director' ? [] : sales.enabled ? sales.scopes : salesInherited ? account?.salesSummary?.scope ?? [] : []).map(displayScope)} salesEverywhere={sales.enabled && salesEverywhere}/>
      </Box>
    </Box></Box>

    {current.id === 'security' && <Box sx={twoColumns}>
      {mayEdit && <Card title={isNew ? 'Thiết lập đăng nhập' : 'Đặt lại mật khẩu'}><Stack gap={1.5} alignItems="flex-start">{changePassword}
        {!isNew && <Button variant="outlined" disabled={!acceptablePassword(password) || busy || reloadNeeded} onClick={() => setConfirm('password')}>Đặt lại mật khẩu</Button>}</Stack></Card>}
      {account && <Card title="Đăng nhập và phiên"><Stack gap={2}>
        <Facts columns={160} items={[['Trạng thái đăng nhập', status && stateLabels[status]], ['Mật khẩu ERP', row?.hasCredential === false ? 'Chưa thiết lập' : 'Đã thiết lập']]}/>
        {account.canEdit && <Stack direction="row" gap={1} flexWrap="wrap">
          <Button variant="outlined" disabled={busy || reloadNeeded} onClick={() => setConfirm('sessions')}>Thu hồi phiên đăng nhập</Button>
          {account.user.active && <Button variant="outlined" color={account.locked ? 'primary' : 'error'} disabled={busy || reloadNeeded}
            onClick={() => setConfirm(account.locked ? 'unlock' : 'lock')}>{account.locked ? 'Mở khóa đăng nhập' : 'Khóa đăng nhập'}</Button>}
        </Stack>}
        {session?.administration?.audit && <Button sx={{ alignSelf: 'start' }} onClick={() => navigate('/admin/audit-logs?' + new URLSearchParams({ actorId: id, action: 'login', name: account.user.displayName }))}>Xem lịch sử đăng nhập</Button>}
      </Stack></Card>}
    </Box>}

    {current.id === 'history' && account && <Box sx={twoColumns}>
      <Card title="Thay đổi tài khoản" flush><DataTable label="Lịch sử quản trị" rows={account.events} rowKey={event => event.at + event.action} columns={[
        { id: 'at', label: 'Thời gian', width: 150, render: event => when(event.at) },
        { id: 'actor', label: 'Người thực hiện', render: event => event.actor ?? 'Hệ thống' },
        { id: 'action', label: 'Thay đổi', render: event => actionLabel(event.action) },
      ]} empty={<EmptyState title="Chưa có thay đổi nào được ghi"/>}/></Card>
      <Card title="Liên kết Legacy" action={row && <StatusIndicator tone={legacyState(row) === 'none' ? 'neutral' : 'success'}>
        {legacyState(row) === 'none' ? 'Chưa liên kết' : legacyState(row) === 'both' ? 'Hai nguồn' : 'Một nguồn'}</StatusIndicator>}>
        {account.links.length ? <Facts items={account.links.map(link => [moduleEditorTabs.find(module => module.id === link.source)?.label ?? link.source, link.normalizedUsername])}/>
          : <Typography color="text.secondary">Chưa ghi nhận tên đăng nhập ở hệ thống cũ.</Typography>}
      </Card>
    </Box>}

    {canSave && (pending || isNew) && <Stack direction="row" justifyContent="flex-end" alignItems="center" gap={1} flexWrap="wrap" role="region" aria-label="Lưu thay đổi tài khoản"
      sx={{ position: 'sticky', bottom: 0, zIndex: 3, py: 1.25, px: 2, bgcolor: 'background.paper', border: 1, borderColor: 'divider', borderRadius: 2, boxShadow: '0 -4px 14px rgba(16,24,40,.06)' }}>
      <Typography variant="body2" sx={{ mr: 'auto' }}>{isNew ? 'Tài khoản chưa được tạo.' : 'Có thay đổi chưa lưu.'}</Typography>
      <Button disabled={busy} onClick={isNew ? () => navigate(backUrl) : discard}>Hủy</Button>
      <Button variant="contained" loading={save.isPending} disabled={busy || reloadNeeded || isNew && !(draft.username.trim() && draft.displayName.trim())} onClick={requestSave}>{isNew ? 'Tạo tài khoản' : 'Lưu thay đổi'}</Button>
    </Stack>}

    <ConfirmDialog open={blocker.state === 'blocked'} title="Bỏ thay đổi chưa lưu?" confirmLabel="Bỏ thay đổi" danger onClose={() => blocker.reset?.()} onConfirm={() => blocker.proceed?.()}>
      <Typography>Thay đổi đang nhập sẽ mất khi rời trang.</Typography></ConfirmDialog>
    <ConfirmDialog open={Boolean(confirm)} danger={confirm === 'lock'} onClose={() => setConfirm(undefined)} onConfirm={() => { const action = confirm; setConfirm(undefined); if (action) save.mutate(action); }}
      title={confirm === 'password' ? 'Đặt lại mật khẩu?' : confirm === 'sessions' ? 'Thu hồi phiên đăng nhập?' : confirm === 'lock' ? 'Khóa đăng nhập?' : confirm === 'unlock' ? 'Mở khóa đăng nhập?' : 'Xác nhận thay đổi quyền'}
      confirmLabel={confirm === 'password' ? 'Đặt lại mật khẩu' : confirm === 'sessions' ? 'Thu hồi phiên' : confirm === 'lock' ? 'Khóa đăng nhập' : confirm === 'unlock' ? 'Mở khóa' : 'Lưu thay đổi'}>
      {(confirm === 'password' || confirm === 'sessions') && <Typography>{name} sẽ cần đăng nhập lại trên các thiết bị đang dùng.</Typography>}
      {confirm === 'lock' && <Typography>Các phiên của {name} sẽ bị thu hồi. Tài khoản cần được mở khóa để đăng nhập lại.</Typography>}
      {confirm === 'unlock' && <Typography>Cho phép {name} đăng nhập trở lại.</Typography>}
      {confirm === 'save' && <>
        {draft.role !== before.role && <Typography>Vai trò ERP từ {roleLabel(before.role)} sang {roleLabel(draft.role)}.</Typography>}
        {draft.active !== before.active && <Typography>{draft.active ? 'Kích hoạt' : 'Ngừng hoạt động'} tài khoản.</Typography>}
        {scopeChanged && <><Typography fontWeight={650}>Phạm vi tổ chức ERP</Typography>{describeScopeChange(before.memberships, draft.memberships)}</>}
        {salesChanged && <><Typography fontWeight={650}>Quyền Kinh doanh</Typography>
          <Typography>{salesInherited ? 'Theo vai trò ERP' : salesBefore.enabled ? roleLabel(salesBefore.role, true) : 'Chưa cấp quyền'} → {sales.enabled ? roleLabel(sales.role, true) : 'Thu hồi quyền'}</Typography>
          {describeScopeChange(salesBefore.scopes, sales.scopes)}</>}
        {!isNew && <Typography color="text.secondary">Các phiên đăng nhập hiện tại sẽ được thu hồi.</Typography>}
      </>}
    </ConfirmDialog>
  </Stack>;
}

const twoColumns = { display: 'grid', gap: 2, alignItems: 'start', gridTemplateColumns: { xs: 'minmax(0,1fr)', lg: 'minmax(0,1.6fr) minmax(320px,1fr)' } };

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
