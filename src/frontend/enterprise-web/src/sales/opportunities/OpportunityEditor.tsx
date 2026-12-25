import { useDraftSession } from './DraftSession';
import { useFormContinuation } from './formContinuation';
import { classificationOptions } from '../classification';
import { useRef, useState } from 'react';
import { Alert, Box, Button, Stack, TextField } from '@mui/material';
import { useIsMutating, useQueryClient } from '@tanstack/react-query';
import { useSearchParams } from 'react-router-dom';
import { salesApi, useCatalogs, useLookups, useSalesQuery, queryString } from '../api';
import type { Catalogs, Customer, Lookups, Opportunity, OpportunityInput, Page } from '../contracts';
import { changeFormScope, defaultFormScope, draftScopeFilter, restoreFormScope, scopeFields } from '../formScope';
import { Fields, Panel, QueryState, sourceLabels, toValues, type FieldSpec } from '../shared';
import { vietnamToday } from '../money';
import { useDebouncedValue } from '../liveFilters';
import AttachmentPanel from './AttachmentPanel';

export function opportunityPayload(v: Record<string, string>): OpportunityInput { return { classification:v.classification||null, customerId: v.customerId || null, companyId: v.companyId, businessUnitId: v.businessUnitId || null, ownerId: v.ownerId || null, name: v.name, value: v.value, closeDate: v.closeDate, service: v.service, team: v.team, source: v.source, sourceDetail: v.sourceDetail, contactName: v.contactName, contactPosition: v.contactPosition, contactPhone: v.contactPhone, contactEmail: v.contactEmail, request: v.request, note: v.note, nextAction: v.nextAction, nextDate: v.nextDate || null }; }
export default function OpportunityEditor({ opportunity, onSaved }: { opportunity?: Opportunity; onSaved: () => void }) {
  const lookup = useLookups();
  const catalog = useCatalogs();
  if (!lookup.data || !catalog.data) return <QueryState pending error={lookup.error || catalog.error}/>;
  return <OpportunityForm opportunity={opportunity} onSaved={onSaved} lookup={lookup.data} catalog={catalog.data}/>;
}

function OpportunityForm({ opportunity, onSaved, lookup, catalog }: { opportunity?: Opportunity; onSaved: () => void; lookup: Lookups; catalog: Catalogs }) {
  const cache = useQueryClient(); const [search, setSearch] = useState('');
  const [params] = useSearchParams();
  const company = params.get('companyId');
  const unit = params.get('businessUnitId');
  const restore = (values: Record<string, string>) => restoreFormScope(lookup, values, company, unit);
  const customerSearch = useDebouncedValue(search.trim());
  const customers = useSalesQuery<Page<Customer>>(['customer-selector', customerSearch], '/customers' + queryString({ search: customerSearch, page: 1, size: 25 }), !opportunity);
  const initial = opportunity ? toValues(opportunityPayload(toValues(opportunity))) : restore({
    ...defaultFormScope(lookup, company, unit), classification: '', customerId: '', ownerId: '', name: '', value: '', closeDate: vietnamToday(),
    service: '', team: '', source: '', sourceDetail: '', contactName: '', contactPosition: '', contactPhone: '', contactEmail: '',
    request: '', note: '', nextAction: '', nextDate: '',
  });
  const form = useFormContinuation(initial, opportunity?.version, opportunity && `PUT:/opportunities/${opportunity.id}`);
  const { values, setValues } = form;
  const [pending, setPending] = useState(false); const [error, setError] = useState<Error | null>(null);
  const uploading = useIsMutating({ mutationKey: ['upload-attachment', 'drafts'] }) > 0;
  const draft = useDraftSession(values, setValues, !opportunity, { normalizeRestored: restore, scopeFilter: draftScopeFilter(lookup, company, unit) });
  const customerRequest = useRef(0);
  const [loadingCustomer, setLoadingCustomer] = useState(false);
  const selectedCustomer = useSalesQuery<Customer>(['draft-customer', values.customerId], '/customers/' + values.customerId, !opportunity && !!values.customerId);
  const selectCustomer = async (id: string) => {
    const request = ++customerRequest.current;
    const before = values;
    if (!id) { setValues(v => ({ ...v, customerId: '' })); setLoadingCustomer(false); return; }
    setLoadingCustomer(true);
    try {
      const c = await salesApi<Customer>('/customers/' + id);
      if (request !== customerRequest.current) return;
      setValues(v => {
        if (v.companyId !== before.companyId || v.businessUnitId !== before.businessUnitId) return v;
        const defaults = { contactName: c.contactName, contactPosition: c.contactPosition, contactPhone: c.contactPhone, contactEmail: c.email, source: c.source, sourceDetail: c.sourceDetail };
        const unchanged = Object.fromEntries(Object.entries(defaults).filter(([key]) => v[key] === before[key] && !v[key]));
        return restore({ ...v, ...unchanged, customerId: id, companyId: c.companyId, businessUnitId: c.businessUnitId || '' });
      });
    } catch (reason) { if (request === customerRequest.current) setError(reason instanceof Error ? reason : new Error()); }
    finally { if (request === customerRequest.current) setLoadingCustomer(false); }
  };
  const linkedCustomer = selectedCustomer.data;
  const scopeMismatch = !opportunity && !!linkedCustomer && (linkedCustomer.companyId !== values.companyId ||
    (linkedCustomer.businessUnitId || '') !== values.businessUnitId);
  const missingOwner = !opportunity && !values.ownerId;
  const customerOptions = customers.data?.items ?? [];
  const visibleCustomers = selectedCustomer.data && !customerOptions.some(customer => customer.id === selectedCustomer.data?.id)
    ? [selectedCustomer.data, ...customerOptions] : customerOptions;
  const specs: FieldSpec[] = [
    { name: 'name', label: 'Tên cơ hội / dự án', required: true, wide: true },
    ...(!opportunity ? [{ name: 'customerId', label: 'Khách hàng', required: true, type: 'select' as const, wide: true, options: visibleCustomers.map(c => ({ value: c.id, label: c.name })) }] : []),
    ...scopeFields(lookup, values, { editing: !!opportunity, fromCustomer: !opportunity && !!values.customerId }),
    { name: 'classification', label: 'Phân loại dự án', type: 'select', options: classificationOptions },
    { name: 'service', label: 'Dịch vụ', type: 'select', required: true, options: catalog.services.map(s => ({ value: s, label: s })) },
    { name: 'team', label: 'Đội kinh doanh', type: 'select', required: true, options: catalog.teams.map(s => ({ value: s, label: s })) },
    { name: 'value', label: 'Giá trị dự kiến', type: 'money', required: true },
    { name: 'closeDate', label: 'Ngày chốt dự kiến', type: 'date', required: true },
    { name: 'source', label: 'Nguồn cơ hội', type: 'select', required: true, options: catalog.sources.map(s => ({ value: s, label: sourceLabels[s] || s })) },
    { name: 'sourceDetail', label: 'Chi tiết nguồn' },
    { name: 'contactName', label: 'Đầu mối liên hệ', required: true },
    { name: 'contactPosition', label: 'Chức vụ', required: true },
    { name: 'contactPhone', label: 'Điện thoại liên hệ', required: true },
    { name: 'contactEmail', label: 'Email liên hệ', type: 'email' },
    { name: 'request', label: 'Yêu cầu khách hàng', type: 'textarea', wide: true },
    { name: 'nextAction', label: 'Việc tiếp theo' },
    { name: 'nextDate', label: 'Hạn việc tiếp theo', type: 'date' },
    { name: 'note', label: 'Ghi chú', type: 'textarea', wide: true },
  ];
  return <Panel title={opportunity ? 'Sửa cơ hội' : 'Thông tin tiếp nhận'}>
    {draft.ui}
    {opportunity && <Box sx={{ typography: 'caption', color: 'text.secondary' }}>Nội dung chưa lưu được giữ khi đóng biểu mẫu trong phiên này.</Box>}
    {form.changedOnServer && <Alert severity="warning" action={<Button onClick={form.reset}>Nạp dữ liệu mới</Button>}>Cơ hội đã thay đổi trên máy chủ. Đối chiếu phần đang nhập trước khi nạp lại.</Alert>}
    {(opportunity || draft.ready) && <Stack component="form" gap={2} sx={opportunity ? undefined : {
      mt: 2,
      '& .MuiInputLabel-root': { fontWeight: 600 },
      '& .MuiInputBase-root': { fontSize: { xs: '1rem', sm: '.9375rem' }, lineHeight: 1.55 },
      '& .MuiInputBase-input::placeholder': { color: 'text.secondary', opacity: 1 },
      '& .MuiFormHelperText-root': { fontSize: '.75rem', lineHeight: 1.5 },
      '& input[type="date"], & input[inputmode="decimal"]': { fontVariantNumeric: 'tabular-nums' },
    }} onSubmit={async event => {
      event.preventDefault();
      if (pending || uploading || loadingCustomer || scopeMismatch || missingOwner || form.changedOnServer) return;
      setPending(true);
      setError(null);
      try {
        if (opportunity) await salesApi('/opportunities/' + opportunity.id, 'PUT', opportunityPayload(values), form.baseVersion);
        else await draft.promote();
        form.clear();
        draft.markClean();
        await cache.invalidateQueries({ queryKey: ['sales'] });
        onSaved();
      } catch (reason) { setError(reason instanceof Error ? reason : new Error()); }
      finally { setPending(false); }
    }}>
      {!opportunity && <>
        <TextField fullWidth type="search" label="Tìm khách hàng để chọn" placeholder="Tên, mã số thuế hoặc điện thoại"
          value={search} onChange={event => setSearch(event.target.value)}
          onKeyDown={event => { if (event.key === 'Enter' && !event.nativeEvent.isComposing) event.preventDefault(); }}
          helperText={customers.isFetching ? 'Đang tìm khách hàng…' : customers.data?.total === 0 ? 'Không tìm thấy khách hàng phù hợp.' : undefined}/>
        <QueryState error={customers.error} retry={customers.refetch}/>
      </>}
      <Box component="fieldset" disabled={pending} sx={{ border: 0, p: 0, m: 0, minWidth: 0 }}>
        <Fields specs={specs} values={values} onChange={(key, value) => {
          if (key === 'customerId') void selectCustomer(value);
          else setValues(current => changeFormScope(lookup, current, key, value));
        }}/>
      </Box>
      {scopeMismatch && <Alert severity="warning" action={<Button onClick={() => { void selectCustomer(values.customerId); }} disabled={loadingCustomer}>Đồng bộ phạm vi</Button>}>
        Công ty hoặc đơn vị trong bản nháp khác với hồ sơ khách hàng.
      </Alert>}
      {!opportunity && <AttachmentPanel id={params.get('draft') ?? undefined} saveDraft={() => draft.save(true)}
        stage="moi" uploadStage="moi" scopeReady={!!values.companyId && !loadingCustomer} canEdit={!pending}/>}
      <QueryState error={error}/>
      {error && <Alert severity="info">Nội dung vẫn được giữ để bạn đối chiếu và sửa.</Alert>}
      <Stack direction="row" justifyContent="flex-end" sx={{ position: 'sticky', bottom: 0, bgcolor: 'background.paper', py: 1, zIndex: 1 }}>
        <Button variant="contained" color="success" type="submit" disabled={pending || uploading || loadingCustomer || scopeMismatch || missingOwner || form.changedOnServer}>
          {pending ? 'Đang lưu…' : opportunity ? 'Lưu cơ hội' : 'Tạo cơ hội'}
        </Button>
      </Stack>
    </Stack>}
  </Panel>;
}
