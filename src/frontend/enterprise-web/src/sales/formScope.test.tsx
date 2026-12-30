import { fireEvent, render, screen, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import type { Lookups } from './contracts';
import { changeFormScope, draftScopeFilter, restoreFormScope, scopeFields } from './formScope';
import { Fields } from './shared';

const lookup: Lookups = {
  companies: [{ id: 'first', code: 'ONE', name: 'One' }, { id: 'second', code: 'TWO', name: 'Two' }],
  units: [
    { id: 'unit-a', companyId: 'first', code: 'A', name: 'Đơn vị A', line: '', location: '' },
    { id: 'unit-b', companyId: 'second', code: 'B', name: 'Đơn vị B', line: '', location: '' },
  ],
  people: [
    { id: 'director', companyId: 'first', role: 'director', businessUnitId: null, displayName: 'Giám đốc' },
    { id: 'director', companyId: 'second', role: 'director', businessUnitId: null, displayName: 'Giám đốc' },
    { id: 'sale-a', companyId: 'first', role: 'sale', businessUnitId: 'unit-a', displayName: 'Sale A' },
    { id: 'sale-b', companyId: 'second', role: 'sale', businessUnitId: 'unit-b', displayName: 'Sale B' },
  ],
  currentUser: { id: 'director', role: 'director', displayName: 'Giám đốc', companyWideIds: ['first', 'second'] },
};

test('repairs an incomplete draft, defaults to the creator, and retains an eligible selected owner', () => {
  const repaired = restoreFormScope(lookup, { name: 'Bản đang nhập', companyId: '', businessUnitId: '', ownerId: '' });
  expect(repaired).toEqual({ name: 'Bản đang nhập', companyId: 'first', businessUnitId: 'unit-a', ownerId: 'director' });
  const chosen = changeFormScope(lookup, repaired, 'ownerId', 'sale-a');
  expect(restoreFormScope(lookup, chosen).ownerId).toBe('sale-a');
  expect(changeFormScope(lookup, chosen, 'companyId', 'second')).toMatchObject({
    companyId: 'second', businessUnitId: 'unit-b', ownerId: 'director',
  });
  expect(draftScopeFilter(lookup, null, 'unit-b')).toEqual({ companyId: 'second', businessUnitId: 'unit-b' });
});

test('unit-scoped sales staff default to themselves and see eligible owners without a company-wide option', () => {
  const sale = { ...lookup, companies: lookup.companies.slice(0, 1), units: lookup.units.slice(0, 1),
    currentUser: { id: 'sale-a', role: 'sale', displayName: 'Sale A', companyWideIds: [] } };
  expect(restoreFormScope(sale, { companyId: 'first', businessUnitId: '', ownerId: 'director' }).ownerId).toBe('director');
  const scope = restoreFormScope(sale, { customerId: '', companyId: 'first', businessUnitId: '', ownerId: '' });
  expect(scope).toEqual({ customerId: '', companyId: 'first', businessUnitId: 'unit-a', ownerId: 'sale-a' });
  const specs = scopeFields(sale, scope);
  expect(specs.find(spec => spec.name === 'businessUnitId')?.options).toEqual([{ value: 'unit-a', label: 'Đơn vị A' }]);
  expect(specs.find(spec => spec.name === 'ownerId')?.options).toEqual([{ value: 'director', label: 'Giám đốc' }, { value: 'sale-a', label: 'Sale A' }]);
});

test('sales staff can hand a new opportunity to an eligible colleague and defaults to themselves', () => {
  const sale = { ...lookup, companies: lookup.companies.slice(0, 1), units: lookup.units.slice(0, 1),
    people: [...lookup.people,
      { id: 'sale-c', companyId: 'first', role: 'sale', businessUnitId: 'unit-a', displayName: 'Sale C' },
      { id: 'viewer', companyId: 'first', role: 'viewer', businessUnitId: 'unit-a', displayName: 'Người xem' }],
    currentUser: { id: 'sale-a', role: 'sale', displayName: 'Sale A', companyWideIds: [] } };
  const scope = restoreFormScope(sale, { customerId: 'customer', companyId: 'first', businessUnitId: 'unit-a', ownerId: '' });
  expect(scope.ownerId).toBe('sale-a');
  const owners = scopeFields(sale, scope, { fromCustomer: true }).find(spec => spec.name === 'ownerId');
  expect(owners?.disabled).toBe(false);
  expect(owners?.options?.map(option => option.value)).toEqual(['director', 'sale-a', 'sale-c']);
  expect(restoreFormScope(sale, { ...scope, ownerId: 'sale-c' }).ownerId).toBe('sale-c');
});

test('director can select another eligible owner and sees one company-wide unit option', async () => {
  const scope = restoreFormScope(lookup, { companyId: 'first', businessUnitId: 'unit-a', ownerId: '' });
  render(<Fields specs={scopeFields(lookup, scope)} values={scope} onChange={() => {}}/>);
  const owner = screen.getByRole('combobox', { name: /^Người phụ trách/ });
  expect(owner).toHaveTextContent('Giám đốc');
  fireEvent.mouseDown(owner);
  const owners = within(await screen.findByRole('listbox'));
  expect(owners.getByRole('option', { name: 'Sale A' })).toBeVisible();
  expect(owners.queryByRole('option', { name: 'Sale B' })).not.toBeInTheDocument();
  fireEvent.keyDown(owners.getByRole('option', { name: 'Sale A' }), { key: 'Escape' });
  fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Đơn vị kinh doanh' }));
  const units = within(await screen.findByRole('listbox'));
  expect(units.getAllByRole('option', { name: 'Toàn công ty' })).toHaveLength(1);
  expect(units.getByRole('option', { name: 'Đơn vị A' })).toBeVisible();
});
