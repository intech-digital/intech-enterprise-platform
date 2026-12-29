import { useState, type ReactNode } from 'react';
import { Box, Button, Chip, Collapse, MenuItem, Stack, TextField } from '@mui/material';

export interface FilterSpec { key: string; label: string; options: { id: string; label: string }[]; all?: string; advanced?: boolean }

/** Search, selects, applied conditions and one reset. The page keeps the values, normally in the URL. */
export function FilterBar({ search, filters, values, onChange, onClear, extra }: {
  search?: { label: string; placeholder?: string; value: string; onChange: (value: string) => void };
  filters: FilterSpec[]; values: Record<string, string>; onChange: (key: string, value: string) => void; onClear: () => void; extra?: ReactNode;
}) {
  const advanced = filters.filter(filter => filter.advanced);
  const usedAdvanced = advanced.filter(filter => values[filter.key]).length;
  const [open, setOpen] = useState(usedAdvanced > 0);
  const applied = filters.filter(filter => values[filter.key]);
  const field = ({ key, label, options, all }: FilterSpec) => <TextField key={key} select id={'filter-' + key} label={label} value={options.some(option => option.id === values[key]) ? values[key] : ''}
    onChange={event => onChange(key, event.target.value)} sx={{ minWidth: 0 }}>
    <MenuItem value="">{all ?? 'Tất cả'}</MenuItem>{options.map(option => <MenuItem key={option.id} value={option.id}>{option.label}</MenuItem>)}
  </TextField>;
  const grid = { display: 'grid', gap: 1.25, gridTemplateColumns: { xs: 'repeat(2,minmax(0,1fr))', md: 'repeat(auto-fit,minmax(128px,1fr))' } };
  return <Stack gap={1.25} sx={{ px: 2, pt: 2, pb: 1 }} role="search" aria-label="Bộ lọc">
    <Box sx={{ ...grid, '& > .erp-search': { gridColumn: { xs: '1 / -1', md: 'span 2' } } }}>
      {search && <TextField className="erp-search" type="search" label={search.label} placeholder={search.placeholder} value={search.value} onChange={event => search.onChange(event.target.value)}
        slotProps={{ htmlInput: { maxLength: 120 } }}/>}
      {filters.filter(filter => !filter.advanced).map(field)}
      {extra}
      {advanced.length > 0 && <Button variant="outlined" color="inherit" aria-expanded={open} onClick={() => setOpen(!open)}>
        Bộ lọc khác{usedAdvanced > 0 && ` (${usedAdvanced})`}</Button>}
    </Box>
    {advanced.length > 0 && <Collapse in={open} unmountOnExit><Box sx={{ ...grid, pt: .75 }}>{advanced.map(field)}</Box></Collapse>}
    {(applied.length > 0 || search?.value.trim()) && <Stack direction="row" gap={.75} flexWrap="wrap" alignItems="center" aria-label="Điều kiện đang áp dụng">
      {search?.value.trim() && <Chip size="small" label={'Tìm: ' + search.value.trim()} onDelete={() => search.onChange('')}/>}
      {applied.map(filter => <Chip key={filter.key} size="small" onDelete={() => onChange(filter.key, '')}
        label={filter.label + ': ' + (filter.options.find(option => option.id === values[filter.key])?.label ?? values[filter.key])}/>)}
      <Button size="small" onClick={onClear}>Xóa tất cả bộ lọc</Button>
    </Stack>}
  </Stack>;
}
