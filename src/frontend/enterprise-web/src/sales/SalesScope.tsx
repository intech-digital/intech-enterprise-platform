import { useSearchParams } from 'react-router-dom';
import { Button, ButtonGroup, MenuItem, Stack, TextField } from '@mui/material';
import { useLookups } from './api';

const scopedPages = new Set(['/sales', '/sales/opportunities', '/sales/history', '/sales/salespeople', '/sales/results', '/sales/trends', '/sales/customers', '/sales/targets', '/sales/alerts']);
export const supportsSalesScope = (path: string) => scopedPages.has(path);

export function salesScopeSearch(source: string) {
  const input = new URLSearchParams(source);
  const output = new URLSearchParams();
  for (const key of ['companyId', 'ownerId', 'businessUnitId']) {
    const value = input.get(key);
    if (value) output.set(key, value);
  }
  return output.toString();
}

export default function SalesScope({ onlySales = false }: { onlySales?: boolean }) {
  const [params, setParams] = useSearchParams();
  const lookups = useLookups();
  if (!lookups.data) return null;
  const company = params.get('companyId') ?? '';
  const owner = params.get('ownerId') ?? '';
  const filterPeople = [...lookups.data.people.filter(person => !onlySales || person.role === 'sale'), ...lookups.data.historicalPeople ?? []];
  const people = [...new Map(filterPeople.filter(person => !company || person.companyId === company)
    .map(person => [person.id, person])).values()].sort((a, b) => a.displayName.localeCompare(b.displayName, 'vi'));
  const apply = (key: string, value: string) => {
    const next = new URLSearchParams(params);
    if (value) next.set(key, value); else next.delete(key);
    if (key === 'companyId') {
      next.delete('businessUnitId');
      if (value && !filterPeople.some(person => person.companyId === value && person.id === owner)) next.delete('ownerId');
    }
    next.delete('page');
    setParams(next, { flushSync: true });
  };
  return <Stack direction="row" flexWrap="wrap" alignItems="center" gap={1} sx={{ maxWidth: '100%' }}>
    <ButtonGroup size="small" aria-label="Công ty kinh doanh" sx={{ flexWrap: 'wrap' }}>
      {[{ id: '', code: 'Tất cả' }, ...lookups.data.companies].map(row => <Button key={row.id} aria-pressed={company === row.id}
        variant={company === row.id ? 'contained' : 'outlined'} onClick={() => apply('companyId', row.id)}>{row.code}</Button>)}
    </ButtonGroup>
    <TextField select size="small" label="Lọc sale" value={people.some(person => person.id === owner) ? owner : ''}
      onChange={event => apply('ownerId', event.target.value)} sx={{ minWidth: 150, maxWidth: '100%' }}>
      <MenuItem value="">Tất cả sale</MenuItem>
      {people.map(person => <MenuItem key={person.id} value={person.id}>{person.displayName}</MenuItem>)}
    </TextField>
  </Stack>;
}
