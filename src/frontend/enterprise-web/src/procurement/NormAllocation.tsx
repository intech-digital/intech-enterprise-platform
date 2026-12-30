import { useMemo, useState } from 'react';
import { Alert, Box, Button, Checkbox, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel, Stack, TextField, Typography } from '@mui/material';
import { number, DecimalField, Pagination, Register } from './shared';
import { EmptyState } from '../ui';
import { Remaining } from './NormGrid';
import { clean, plain, unclassified, unitKey } from './normModel';

/** A line of the norm in force that a proposal can be charged to. */
export interface NormOption {
  key: string; materialId: string; code: string; name: string | null; specification: string | null; brand: string | null; origin: string | null; unit: string | null;
  group: string | null; quantity: number | null; quantityText: string | null; used: number; remaining: number | null; unallocated: number;
}
export interface NormOptions { revisionId: string | null; count: number; items: NormOption[] }
export interface Allocation { lineKey: string; quantity: string }
export interface Taken { option: NormOption; quantity: string }

const positive = (text: string) => { const value = Number(text); return text !== '' && Number.isFinite(value) && value > 0; };
export const allocated = (rows: Allocation[]) => clean(rows.reduce((total, row) => total + (Number(row.quantity) || 0), 0));
const trait = (option: NormOption) => [option.materialId, unitKey(option.unit), ...[option.specification, option.brand, option.origin].map(text => plain(text ?? '').replace(/\s+/g, ''))].join('|');
const wording = (option: NormOption) => trait(option) + '|' + plain(option.name ?? '').replace(/\s+/g, '');
/** Norm lines share one proposal line only when code, unit, characteristics and wording are the same: some codes cover different goods. */
export function mergeTaken(rows: Taken[], merge: boolean): Taken[][] {
  if (!merge) return rows.map(row => [row]);
  const groups = new Map<string, Taken[]>();
  for (const row of rows) groups.set(wording(row.option), [...groups.get(wording(row.option)) ?? [], row]);
  return [...groups.values()];
}

/** Chooses norm lines and how much to take from each. With `material` it only divides one proposal line. */
export function NormLinePicker({ options, material, initial, others, close, apply }: {
  options: NormOption[]; material?: string; initial?: Allocation[]; others?: ReadonlyMap<string, number>; close: () => void; apply: (rows: Taken[], merge: boolean) => void;
}) {
  const [taken, take] = useState<Record<string, string>>(() => Object.fromEntries((initial ?? []).map(row => [row.lineKey, row.quantity])));
  const [search, setSearch] = useState('');
  const [open, onlyOpen] = useState(!material);
  const [merge, setMerge] = useState(true);
  const [offset, page] = useState(0);
  const text = plain(search.trim());
  const rows = useMemo(() => options.filter(option => (!material || option.materialId === material) && (!open || option.remaining == null || option.remaining > 0)
    && (!text || plain([option.code, option.name, option.specification, option.brand, option.origin, option.group].filter(Boolean).join(' ')).includes(text))), [options, material, open, text]);
  const left = (option: NormOption) => option.remaining == null ? null : clean(option.remaining - (others?.get(option.key) ?? 0));
  const chosen = options.filter(option => positive(taken[option.key] ?? '')).map(option => ({ option, quantity: taken[option.key] }));
  const invalid = Object.values(taken).some(value => value !== '' && !positive(value));
  const over = chosen.filter(row => { const rest = left(row.option); return rest == null || Number(row.quantity) > rest; }).length;
  const mixed = Boolean(material) && new Set(chosen.map(row => trait(row.option))).size > 1;
  const worded = Boolean(material) && !mixed && mergeTaken(chosen, true).length > 1;
  return <Dialog open onClose={close} fullWidth maxWidth="xl" aria-labelledby="norm-lines-title">
    <DialogTitle id="norm-lines-title">{material ? 'Chọn dòng định mức cho ' + (rows[0]?.code ?? 'vật tư') : 'Thêm vật tư từ định mức'}</DialogTitle>
    <DialogContent><Stack gap={1.5} sx={{ pt: 1 }}>
      <Stack direction="row" gap={1.5} flexWrap="wrap" alignItems="center">
        <TextField size="small" type="search" label="Tìm mã, tên, quy cách hoặc hạng mục" value={search} onChange={event => { setSearch(event.target.value); page(0); }} sx={{ flex: '1 1 16rem', maxWidth: 400 }}/>
        <FormControlLabel label="Chỉ dòng còn hạn mức" control={<Checkbox checked={open} onChange={event => { onlyOpen(event.target.checked); page(0); }}/>}/>
        {!material && <FormControlLabel label="Gộp dòng cùng mã, nội dung, quy cách và ĐVT" control={<Checkbox checked={merge} onChange={event => setMerge(event.target.checked)}/>}/>}
      </Stack>
      {rows.length ? <Box sx={{ overflow: 'auto', isolation: 'isolate', '--erp-sticky-top': '0px', maxHeight: '52vh' }}><Register sticky title="Dòng định mức đang áp dụng" rows={rows.slice(offset, offset + 50)} rowKey={row => row.key}
        headings={['Mã vật tư', 'Nội dung', 'Hạng mục', 'ĐVT', 'KL BVTC được duyệt', 'Đã đề xuất', 'Còn lại', 'Lấy']}
        render={row => { const rest = left(row); return [row.code, [row.name, row.specification, row.brand].filter(Boolean).join(' · '), row.group ?? unclassified, row.unit, row.quantityText ?? number(row.quantity), number(row.used), <Remaining key="left" value={rest}/>,
          <Stack key="take" direction="row" alignItems="center" gap={.5}><DecimalField size="small" inputLabel={'Lấy ' + row.code + ' từ ' + (row.group ?? unclassified)} value={taken[row.key] ?? ''} min={0} change={value => take(current => ({ ...current, [row.key]: value }))} sx={{ width: 120 }}/>
            <Button size="small" disabled={!rest || rest <= 0} aria-label={'Lấy hết phần còn lại của ' + row.code + ' ở ' + (row.group ?? unclassified)} onClick={() => take(current => ({ ...current, [row.key]: String(rest) }))}>Lấy hết</Button></Stack>]; }}/></Box>
        : <EmptyState title="Không có dòng định mức phù hợp."/>}
      <Pagination size={50} offset={offset} count={rows.length} change={page}/>
      {over > 0 && <Alert severity="warning">{number(over)} dòng lấy vượt hạn mức còn lại hoặc chưa có hạn mức bằng số. Cần ghi lý do trên đề xuất và xác nhận khi trình ký.</Alert>}
      {mixed && <Alert severity="error">Các dòng khác quy cách, hãng hoặc xuất xứ phải nằm ở những dòng đề xuất riêng.</Alert>}
      {worded && <Alert severity="warning">Các dòng đã chọn cùng mã nhưng khác nội dung. Kiểm tra lại trước khi gộp vào một dòng đề xuất.</Alert>}
      {rows.some(row => row.unallocated > 0) && <Typography variant="body2" color="text.secondary">Một số mã có đề xuất cũ chưa ghi dòng định mức. Tổng theo mã vẫn được kiểm tra khi trình ký.</Typography>}
    </Stack></DialogContent>
    <DialogActions><Button onClick={close}>Hủy</Button><Button variant="contained" disabled={!chosen.length || invalid || mixed} onClick={() => apply(chosen, merge)}>
      {material ? 'Dùng ' + number(allocated(chosen.map(row => ({ lineKey: row.option.key, quantity: row.quantity })))) + ' ' + (rows[0]?.unit ?? '') : 'Thêm ' + number(mergeTaken(chosen, merge).length) + ' dòng đề xuất'}</Button></DialogActions>
  </Dialog>;
}
