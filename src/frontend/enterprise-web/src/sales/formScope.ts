import type { Lookups } from './contracts';
import type { FieldSpec } from './shared';

type Values = Record<string, string>;

function companyWide(lookup: Lookups, companyId: string) {
  return lookup.currentUser.companyWideIds?.includes(companyId) ??
    (lookup.currentUser.role === 'director' || lookup.people.some(person =>
      person.id === lookup.currentUser.id && person.companyId === companyId && person.businessUnitId == null));
}

export function ownersForScope(lookup: Lookups, companyId: string, businessUnitId: string | null) {
  const people = lookup.people.filter(person => person.companyId === companyId && person.role !== 'viewer'
    && (person.businessUnitId == null || person.businessUnitId === businessUnitId));
  return [...new Map(people.map(person => [person.id, { value: person.id, label: person.displayName }])).values()];
}

function creationOwners(lookup: Lookups, companyId: string, businessUnitId: string, opportunity: boolean) {
  const options = ownersForScope(lookup, companyId, businessUnitId || null);
  // Sales staff may hand a new opportunity to a colleague in their scope; a new customer stays their own.
  return !opportunity && lookup.currentUser.role === 'sale' ? options.filter(option => option.value === lookup.currentUser.id) : options;
}

function keepOrDefaultOwner(lookup: Lookups, values: Values) {
  const options = creationOwners(lookup, values.companyId, values.businessUnitId, 'customerId' in values);
  if (options.some(owner => owner.value === values.ownerId)) return values;
  const ownerId = options.some(owner => owner.value === lookup.currentUser.id) ? lookup.currentUser.id : '';
  return { ...values, ownerId };
}

export function defaultFormScope(lookup: Lookups, company?: string | null, unit?: string | null) {
  const requestedCompany = lookup.companies.find(option => option.id === company)?.id;
  const requestedUnit = lookup.units.find(option => option.id === unit && (!requestedCompany || option.companyId === requestedCompany));
  const companyId = requestedUnit?.companyId || requestedCompany || lookup.companies[0]?.id || '';
  const units = lookup.units.filter(option => option.companyId === companyId);
  const businessUnitId = requestedUnit?.id ??
    (units.length === 1 || !companyWide(lookup, companyId) ? units[0]?.id || '' : '');
  return { companyId, businessUnitId };
}

export function draftScopeFilter(lookup: Lookups, company: string | null, unit: string | null) {
  const companyId = lookup.companies.find(option => option.id === company)?.id;
  const businessUnit = lookup.units.find(option => option.id === unit && (!companyId || option.companyId === companyId));
  return { companyId: companyId ?? businessUnit?.companyId ?? null, businessUnitId: businessUnit?.id ?? null };
}

export function restoreFormScope(lookup: Lookups, values: Values, company?: string | null, unit?: string | null) {
  if (values.customerId) return keepOrDefaultOwner(lookup, values);
  const validCompany = lookup.companies.some(option => option.id === values.companyId);
  const validUnit = values.businessUnitId
    ? lookup.units.some(option => option.id === values.businessUnitId && option.companyId === values.companyId)
    : companyWide(lookup, values.companyId);
  const scope = validCompany && validUnit ? values : defaultFormScope(lookup, validCompany ? values.companyId : company, unit);
  return keepOrDefaultOwner(lookup, { ...values, companyId: scope.companyId, businessUnitId: scope.businessUnitId });
}

export function changeFormScope(lookup: Lookups, values: Values, key: string, value: string) {
  if (key === 'companyId') {
    const scope = value ? defaultFormScope(lookup, value) : { companyId: '', businessUnitId: '' };
    return keepOrDefaultOwner(lookup, { ...values, ...scope });
  }
  const changed = { ...values, [key]: value };
  return key === 'businessUnitId' ? keepOrDefaultOwner(lookup, changed) : changed;
}

export function scopeFields(lookup: Lookups, values: Values, { editing = false, fromCustomer = false } = {}): FieldSpec[] {
  const { companyId, businessUnitId, ownerId } = values;
  const units = lookup.units.filter(unit => unit.companyId === companyId).map(unit => ({ value: unit.id, label: unit.name }));
  const wide = companyWide(lookup, companyId);
  const owners = editing ? ownersForScope(lookup, companyId, businessUnitId || null) : creationOwners(lookup, companyId, businessUnitId, 'customerId' in values);
  if (editing && ownerId && !owners.some(option => option.value === ownerId)) {
    const person = lookup.historicalPeople?.find(person => person.id === ownerId);
    owners.push({ value: ownerId, label: person?.displayName || 'Người phụ trách hiện tại' });
  }
  const ownerHelper = !companyId ? 'Chọn công ty trước.' : !wide && !businessUnitId ? 'Chọn đơn vị kinh doanh trước.'
    : !owners.length ? 'Không có người đủ quyền trong phạm vi này.' : undefined;
  const scopeLocked = editing || fromCustomer;
  const scopeHelp = fromCustomer ? 'Theo hồ sơ khách hàng đã chọn.' : undefined;
  return [
    { name: 'companyId', label: 'Công ty', required: true, disabled: scopeLocked, type: 'select',
      helper: scopeHelp, options: lookup.companies.map(company => ({ value: company.id, label: company.code })) },
    { name: 'businessUnitId', label: 'Đơn vị kinh doanh', required: Boolean(companyId && !wide && !scopeLocked),
      disabled: scopeLocked || !companyId || !units.length, type: 'select',
      helper: scopeHelp ?? (!companyId ? 'Chọn công ty trước.' : !units.length ? 'Công ty chưa có đơn vị đang hoạt động trong phạm vi của bạn.' : undefined),
      options: [...(wide || (scopeLocked && !businessUnitId) ? [{ value: '', label: 'Toàn công ty' }] : []), ...units] },
    { name: 'ownerId', label: 'Người phụ trách', required: true, disabled: editing || Boolean(ownerHelper),
      helper: editing ? undefined : ownerHelper, type: 'select', options: owners },
  ];
}
