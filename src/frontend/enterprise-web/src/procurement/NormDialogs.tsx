import { useMemo, useRef, useState, type ReactNode } from 'react';
import { Alert, Box, Button, Checkbox, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel, Stack, Tab, Table, TableBody, TableCell, TableHead, TableRow, Tabs, TextField, Typography } from '@mui/material';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { command, useProcurement, type Outcome, type Project, type Request } from './api';
import { DetailDrawer, money, number, Pagination, Pending, Pick, ProcurementIcon, RecordFacts, Register, Status, choice } from './shared';
import { ConfirmDialog, EmptyState, tones } from '../ui';
import { LineChanges } from './NormView';
import { Clip } from './NormCheck';
import { materialKey, sourceLabel, useMaterialOptions, useSettled, type CatalogMaterial } from './NormSuggest';
import { arrange, canAddInside, canNest, clean, groupLabel, groupPaths, readQuantity, suggestNumber, unclassified, unitKey, type NormContent, type NormGroup, type NormLine, type NormUse } from './normModel';

/** Runs one procurement command from code. A retry of the same request keeps its key, so it can never be applied twice. */
export function useNormCommand() {
  const cache = useQueryClient();
  const intent = useRef<{ text: string; body: unknown; key: string } | null>(null);
  return useMutation({
    mutationKey: ['procurement', 'command'],
    mutationFn: async (request: Request): Promise<Outcome> => {
      const file = request.body instanceof File;
      const text = JSON.stringify([request.path, request.method, file ? null : request.body]);
      if (intent.current?.text !== text || file && intent.current.body !== request.body) intent.current = { text, body: request.body, key: crypto.randomUUID() };
      const outcome = await command(request, intent.current!.key);
      intent.current = null;
      await cache.invalidateQueries({ queryKey: ['procurement'] });
      return outcome;
    },
  });
}

export interface NewLine { code: string; description: string; specification: string; brand: string; origin: string; unit: string; quantity: string }
const blank: NewLine = { code: '', description: '', specification: '', brand: '', origin: '', unit: '', quantity: '' };
const top = 'top';
const groupChoices = (groups: NormGroup[], paths: Map<string, string>) => arrange({ groups, lines: [] }, new Set()).flatMap(row => row.kind === 'group' && row.group ? [choice(row.key, paths.get(row.key)!)] : []);

/** Finds material in the project catalog and the company library, and adds it line after line or gives one line another code. New codes are typed on the second tab. */
export function MaterialDialog({ project, content, line, start, group, paths, close, pick, custom }: {
  project: Project; content: NormContent; line?: NormLine; start?: string; group?: string | null; paths: Map<string, string>;
  /** False when the material was refused. */
  close: () => void; pick: (material: CatalogMaterial, more: { quantity: string; group: string | null; keepText: boolean }) => boolean; custom?: (values: NewLine, group: string | null, more: boolean) => string | undefined;
}) {
  const multiple = !line;
  // A code that is not in the catalog may be wrong, so the description finds more than the code.
  const [search, setSearch] = useState(start ?? (line?.materialId ? '' : line?.description || line?.code) ?? '');
  const [offset, page] = useState(0);
  const [amounts, setAmounts] = useState<Record<string, string>>({});
  const [into, setInto] = useState(group ?? top);
  const [tab, setTab] = useState('catalog');
  const [values, setValues] = useState<NewLine>(line && !line.materialId ? { ...blank, code: line.code, unit: line.unit ?? '', description: line.description ?? '' } : blank);
  const [keepText, setKeepText] = useState(false);
  const [problem, setProblem] = useState('');
  const [added, setAdded] = useState(0);
  const firstField = useRef<HTMLInputElement>(null);
  const searchField = useRef<HTMLInputElement>(null);
  const term = useSettled(search.trim());
  const found = useMaterialOptions(project.id, term, { offset });
  const own = tab === 'new' && custom;
  const wording = useSettled(own ? values.code.trim() || values.description.trim() : '');
  const near = useMaterialOptions(project.id, wording, { limit: 3, enabled: wording.length > 2 });
  const lineKey = (code: string, unit: string | null) => code.trim().toUpperCase() + '|' + unitKey(unit);
  const used = useMemo(() => { const map = new Map<string, NormLine[]>(); for (const item of content.lines) if (item.code && item.key !== line?.key) { const key = item.code.trim().toUpperCase() + '|' + unitKey(item.unit); map.set(key, [...map.get(key) ?? [], item]); } return map; }, [content.lines, line]);
  const target = into === top ? null : into;
  const field = (key: keyof NewLine, label: string, width: number, more: { required?: boolean; max?: number; grow?: boolean } = {}) => <TextField key={key} label={label} required={more.required} value={values[key]} inputRef={key === 'code' ? firstField : undefined}
    onChange={event => { setValues(current => ({ ...current, [key]: event.target.value })); setProblem(''); }} sx={{ flex: (more.grow ? '4 1 ' : '1 1 ') + width + 'px' }} slotProps={{ htmlInput: { maxLength: more.max ?? 160 } }}/>;
  function add(more: boolean) {
    const refused = custom!(values, target, more);
    if (refused) { setProblem(refused); return; }
    if (!more) return;
    setValues(current => ({ ...blank, unit: current.unit, brand: current.brand, origin: current.origin }));
    setAdded(count => count + 1);
    firstField.current?.focus();
  }
  function take(material: CatalogMaterial) {
    const key = materialKey(material);
    const quantity = amounts[key] ?? '';
    if (!readQuantity(quantity)) { setProblem('KL BVTC của ' + material.code + ' không hợp lệ.'); return; }
    setProblem('');
    if (!pick(material, { quantity, group: target, keepText }) || !multiple) return;
    setAmounts(current => ({ ...current, [key]: '' }));
    setAdded(count => count + 1);
    // The words stay selected, so the next material is typed over them.
    searchField.current?.select();
  }
  const ready = Boolean(values.code.trim() && values.unit.trim());
  const place = target ? paths.get(target) : unclassified;
  return <Dialog open onClose={close} fullWidth maxWidth="lg" aria-labelledby="norm-material-title" slotProps={{ paper: { sx: { height: 'min(760px, calc(100dvh - 48px))' } } }}>
    <DialogTitle id="norm-material-title">{multiple ? 'Thêm vật tư' : line.code ? 'Đổi mã vật tư' : 'Chọn mã vật tư'}</DialogTitle>
    <DialogContent sx={{ display: 'flex', flexDirection: 'column', gap: 1.5, overflow: 'hidden', pb: 1.5 }}>
      {multiple ? <Stack direction="row" alignItems="center" gap={1.5} flexWrap="wrap" sx={{ p: 1.25, borderRadius: 1.5, bgcolor: 'primary.light' }}><Box sx={{ flex: '1 1 360px', '& > *': { width: '100%', bgcolor: 'background.paper', borderRadius: 1 } }}>
        <Pick label="Thêm vào hạng mục, nhóm" value={into} set={value => setInto(value || top)} choices={[choice(top, unclassified), ...groupChoices(content.groups, paths)]}/></Box>
        <Typography variant="body2" color="text.secondary" sx={{ flex: '1 1 260px' }}>{number(content.lines.filter(item => item.group === target).length)} dòng đang nằm trực tiếp trong nhóm này. Dòng mới được thêm vào cuối nhóm.</Typography></Stack>
        : <Typography variant="body2" color="text.secondary">{['Dòng đang sửa: ' + (line.code || 'chưa có mã'), line.description, line.group ? paths.get(line.group) : unclassified].filter(Boolean).join(' · ')}</Typography>}
      {custom && <Tabs value={own ? 'new' : 'catalog'} onChange={(_, value: string) => { setTab(value); setProblem(''); }} aria-label="Nguồn vật tư" sx={{ flex: 'none', borderBottom: 1, borderColor: 'divider' }}><Tab value="catalog" label="Tìm trong thư viện"/><Tab value="new" label="Mã mới, chưa có trong thư viện"/></Tabs>}
      {own ? <Stack component="form" id="norm-new-line" gap={2} sx={{ overflow: 'auto', pt: 1 }} onSubmit={event => { event.preventDefault(); if (ready) add(false); }}>
        <Stack direction="row" gap={1.5} flexWrap="wrap">{field('code', 'Mã vật tư', 240, { required: true })}{field('unit', 'Đơn vị tính', 120, { required: true })}{multiple && field('quantity', 'KL BVTC được duyệt', 170)}</Stack>
        <Box sx={{ display: 'flex' }}>{field('description', 'Nội dung', 300, { max: 2000 })}</Box>
        {multiple && <Stack direction="row" gap={1.5} flexWrap="wrap">{field('specification', 'Quy cách', 240, { max: 400, grow: true })}{field('brand', 'Hãng', 160)}{field('origin', 'Xuất xứ', 160)}</Stack>}
        {wording.length > 2 && Boolean(near.data?.items.length) && <Stack component="section" aria-label="Mã gần giống trong thư viện" gap={.5} sx={{ p: 1.25, border: 1, borderColor: 'divider', borderRadius: 1.5 }}>
          <Typography variant="body2" fontWeight={600}>Thư viện đã có mã gần giống. Nên dùng lại nếu cùng một vật tư.</Typography>
          {near.data!.items.map(row => <Stack key={materialKey(row)} direction="row" alignItems="center" gap={1}><Typography variant="body2" sx={{ flex: 1, minWidth: 0, overflowWrap: 'anywhere' }}><b>{row.code}</b> · {row.name}{row.unit && ' · ' + row.unit}</Typography>
            <Button size="small" variant="outlined" aria-label={'Dùng mã ' + row.code} onClick={() => { if (pick(row, { quantity: readQuantity(values.quantity) ? values.quantity : '', group: target, keepText }) && multiple) { setAdded(count => count + 1); setValues(blank); } }} sx={{ flex: 'none' }}>Dùng mã này</Button></Stack>)}</Stack>}
        <Alert severity="info">Mã mới được tạo ngay khi bạn lưu nháp, không cần xin duyệt. Đơn vị tính chưa có cũng được tạo cùng mã.</Alert>
      </Stack> : <>
        <TextField autoFocus type="search" label="Tìm theo mã, tên, quy cách, hãng, xuất xứ" placeholder="Ví dụ: ong gio mem d100" value={search} inputRef={searchField} onFocus={event => event.target.select()} onChange={event => { setSearch(event.target.value); page(0); }} slotProps={{ htmlInput: { maxLength: 200 } }}/>
        {!multiple && Boolean(line.code && line.description) && <FormControlLabel label="Giữ nội dung, quy cách, hãng và xuất xứ đang có của dòng" control={<Checkbox checked={keepText} onChange={event => setKeepText(event.target.checked)}/>}/>}
        <Pending loading={found.isPending} error={found.error} retry={() => void found.refetch()}/>
        {found.data && (found.data.items.length ? <Stack sx={{ flex: 1, minHeight: 160 }} gap={.5}>
          <Typography variant="body2" color="text.secondary" role="status">{found.data.approximate ? 'Không có mã khớp hoàn toàn. ' + number(found.data.count) + ' mã gần giống nhất:' : number(found.data.count) + ' mã' + (term ? ' phù hợp' : ' trong dự án và thư viện công ty')}</Typography>
          <Box role="region" tabIndex={0} aria-label="Kết quả tìm vật tư" sx={{ overflow: 'auto', flex: 1, minHeight: 0, border: 1, borderColor: 'divider', borderRadius: 1.5 }}><Table size="small" stickyHeader aria-label="Kết quả tìm vật tư">
            <TableHead><TableRow>{['Mã vật tư', 'Nội dung', 'ĐVT', 'Trong định mức', ...(multiple ? ['KL BVTC được duyệt'] : []), ''].map((label, index) => <TableCell key={index}>{label}</TableCell>)}</TableRow></TableHead>
            <TableBody>{found.data.items.map(row => { const key = materialKey(row); const same = used.get(lineKey(row.code, row.unit)) ?? [];
              const detail = [...new Set([row.specification, row.brand, row.origin, ...same.flatMap(item => [item.specification, item.brand, item.origin])].filter(Boolean))].slice(0, 5).join(' · ');
              return <TableRow key={key} hover sx={{ '& td': { verticalAlign: 'middle' } }}>
                <TableCell sx={{ fontWeight: 600, fontFeatureSettings: '"calt" 0', minWidth: 170, overflowWrap: 'anywhere' }}>{row.code}<Typography component="span" display="block" variant="caption" color={row.id ? 'success.main' : 'text.secondary'}>{sourceLabel(row)}</Typography></TableCell>
                <TableCell sx={{ minWidth: 260 }}><Clip text={row.name}/>{detail && <Typography component="span" display="block" variant="caption" color="text.secondary">{detail}</Typography>}</TableCell><TableCell>{row.unit ?? '—'}</TableCell>
                <TableCell sx={{ minWidth: 120 }}>{same.length ? <Typography component="span" variant="caption" title={[...new Set(same.map(item => item.group ? paths.get(item.group) : unclassified))].join('\n')}>{number(same.length)} dòng, {number(new Set(same.map(item => item.group)).size)} nhóm</Typography> : <Typography component="span" variant="caption" color="text.secondary">Chưa có</Typography>}</TableCell>
                {multiple && <TableCell><TextField value={amounts[key] ?? ''} placeholder="KL" onChange={event => setAmounts(current => ({ ...current, [key]: event.target.value }))} onKeyDown={event => { if (event.key === 'Enter') { event.preventDefault(); take(row); } }} sx={{ width: 84 }}
                  slotProps={{ htmlInput: { 'aria-label': 'KL BVTC được duyệt của ' + row.code, maxLength: 60, style: { textAlign: 'right' } }, input: { notched: false } }}/></TableCell>}
                <TableCell align="right"><Button size="small" variant={multiple ? 'contained' : 'outlined'} aria-label={(multiple ? 'Thêm ' : 'Dùng mã ') + row.code} onClick={() => take(row)} sx={{ whiteSpace: 'nowrap' }}>{multiple ? 'Thêm' : 'Dùng mã'}</Button></TableCell></TableRow>; })}</TableBody></Table></Box>
          <Pagination size={50} offset={offset} count={found.data.count} change={page}/></Stack>
          : <Box sx={{ my: 'auto' }}><EmptyState title={term ? 'Không có vật tư phù hợp.' : 'Thư viện chưa có vật tư.'} action={custom && <Button variant="outlined" onClick={() => { setValues(current => ({ ...current, description: current.description || search.trim() })); setTab('new'); }}>Nhập mã mới</Button>}>{term && 'Thử ít từ hơn, hoặc gõ một phần của mã.'}</EmptyState></Box>)}</>}
      {problem && <Alert severity="error" sx={{ flex: 'none' }}>{problem}</Alert>}
    </DialogContent>
    <DialogActions sx={{ borderTop: 1, borderColor: 'divider', pt: 1.5 }}><Typography variant="body2" role="status" color={added ? 'success.main' : 'text.secondary'} fontWeight={added ? 600 : undefined} sx={{ mr: 'auto', pl: 2 }}>{added ? 'Đã thêm ' + number(added) + ' dòng vào ' + place + '.' : multiple ? 'Bấm Thêm nhiều lần để thêm liên tiếp. Một mã có thể nằm ở nhiều nhóm.' : ''}</Typography>
      <Button variant={added && !own ? 'contained' : 'text'} onClick={close}>{added ? 'Xong' : 'Đóng'}</Button>
      {own && <>{multiple && <Button variant="outlined" disabled={!ready} onClick={() => add(true)}>Thêm và nhập tiếp</Button>}<Button type="submit" form="norm-new-line" variant="contained" disabled={!ready}>{multiple ? 'Thêm dòng' : 'Dùng mã này'}</Button></>}</DialogActions>
  </Dialog>;
}

/** Creates or edits a work item. The place in the structure is shown while typing. */
export function GroupDialog({ content, group, parent, close, save }: { content: NormContent; group?: NormGroup; parent?: string | null; close: () => void; save: (values: { name: string; number: string | null; note: string | null; parent: string | null }, more: boolean) => void }) {
  const paths = useMemo(() => groupPaths(content.groups), [content.groups]);
  const [above, setAbove] = useState(group ? group.parent ?? top : parent ?? top);
  const inside = above === top ? null : above;
  const [name, setName] = useState(group?.name ?? '');
  const [typed, setIndex] = useState<string | undefined>(group ? group.number ?? '' : undefined);
  const [note, setNote] = useState(group?.note ?? '');
  const field = useRef<HTMLInputElement>(null);
  const index = typed ?? suggestNumber(content.groups, inside);
  const label = groupLabel({ key: '', parent: null, number: index, name: name.trim() || 'Tên hạng mục' });
  const siblings = content.groups.filter(item => item.parent === inside && item.key !== group?.key);
  const save1 = (more: boolean) => {
    if (!name.trim()) return;
    save({ name: name.trim(), number: index.trim() || null, note: note.trim() || null, parent: inside }, more);
    if (more) { setName(''); setNote(''); setIndex(undefined); field.current?.focus(); }
  };
  return <Dialog open onClose={close} fullWidth maxWidth="sm" aria-labelledby="norm-group-title"><Box component="form" onSubmit={event => { event.preventDefault(); save1(false); }}>
    <DialogTitle id="norm-group-title">{group ? 'Sửa hạng mục' : 'Thêm hạng mục'}</DialogTitle>
    <DialogContent><Stack gap={2} sx={{ pt: 1 }}>
      {!group && <Pick label="Vị trí" value={above} set={value => setAbove(value || top)} choices={[choice(top, 'Hạng mục cấp 1'), ...groupChoices(content.groups, paths).filter(item => canAddInside(content.groups, item.id)).map(item => choice(item.id, 'Nhóm con của ' + item.name))]}/>}
      <Stack direction="row" gap={1.5}><TextField label="Số thứ tự" value={index} onChange={event => setIndex(event.target.value)} sx={{ width: 120, flex: 'none' }} slotProps={{ htmlInput: { maxLength: 40 } }}/>
        <TextField autoFocus required fullWidth label="Tên hạng mục" value={name} inputRef={field} onChange={event => setName(event.target.value)} slotProps={{ htmlInput: { maxLength: 400 } }}/></Stack>
      <TextField label="Ghi chú" multiline maxRows={4} value={note} onChange={event => setNote(event.target.value)} slotProps={{ htmlInput: { maxLength: 1200 } }}/>
      <Box aria-label="Vị trí trong định mức" role="group" sx={{ p: 1.25, borderRadius: 1.5, bgcolor: 'background.default', fontSize: 13 }}>
        {inside && <Typography variant="body2" fontWeight={600}>{paths.get(inside)}</Typography>}
        <Box sx={{ pl: inside ? 2 : 0 }}>{siblings.slice(-2).map(item => <Typography key={item.key} variant="body2" color="text.secondary" noWrap>{groupLabel(item)}</Typography>)}
          <Typography variant="body2" fontWeight={700} color="primary.main" noWrap>{label}</Typography></Box></Box>
    </Stack></DialogContent>
    <DialogActions><Button onClick={close}>Hủy</Button>{!group && <Button variant="outlined" disabled={!name.trim()} onClick={() => save1(true)}>Lưu và thêm tiếp</Button>}<Button type="submit" variant="contained" disabled={!name.trim()}>Lưu hạng mục</Button></DialogActions></Box></Dialog>;
}

const bulkFields = [['quantity', 'KL BVTC được duyệt'], ['contract', 'KL hợp đồng'], ['unit', 'Đơn vị tính'], ['specification', 'Quy cách'], ['brand', 'Hãng'], ['origin', 'Xuất xứ'], ['category', 'Hạng Mục'], ['note', 'Ghi chú']] as const;
/** Writes one value into the same column of every selected line. */
export function BulkDialog({ lines, price, locked, close, apply }: { lines: NormLine[]; price: boolean; /** Lines with purchases keep their code and unit. */ locked: (line: NormLine) => boolean; close: () => void; apply: (column: string, value: string) => string | undefined }) {
  const [column, setColumn] = useState('');
  const [value, setValue] = useState('');
  const [problem, setProblem] = useState('');
  const kept = column === 'unit' ? lines.filter(locked).length : 0;
  return <ConfirmDialog open title={'Sửa hàng loạt ' + number(lines.length) + ' dòng'} confirmLabel={value.trim() ? 'Áp dụng' : 'Xóa giá trị'} disabled={!column || kept === lines.length} onClose={close} onConfirm={() => { const refused = apply(column, value); if (refused) setProblem(refused); }}>
    <Pick label="Cột cần sửa" value={column} set={next => { setColumn(next); setProblem(''); }} choices={[...bulkFields, ...(price ? [['price', 'Đơn giá'] as const] : [])].map(([id, name]) => choice(id, name))}/>
    <TextField label="Giá trị mới" value={value} error={Boolean(problem)} helperText={problem || 'Để trống để xóa giá trị. Có thể Hoàn tác trước khi lưu.'} onChange={event => { setValue(event.target.value); setProblem(''); }} slotProps={{ htmlInput: { maxLength: 2000 } }}/>
    {kept > 0 && <Alert severity="info">{number(kept)} dòng đã có đề xuất mua hàng giữ nguyên đơn vị tính.</Alert>}
  </ConfirmDialog>;
}

export function MoveDialog({ content, group, count, close, move }: { content: NormContent; group?: NormGroup; count: number; close: () => void; move: (target: string | null) => void }) {
  const [target, setTarget] = useState('');
  const paths = groupPaths(content.groups);
  const choices = group ? [...(group.parent ? [choice(top, 'Hạng mục cấp 1')] : []), ...groupChoices(content.groups, paths).filter(row => row.id !== group.parent && canNest(content.groups, group.key, row.id))]
    : [choice(top, unclassified), ...groupChoices(content.groups, paths)];
  return <ConfirmDialog open title={group ? 'Chuyển nhóm ' + group.name : 'Chuyển ' + number(count) + ' dòng sang nhóm khác'} confirmLabel="Chuyển" disabled={!target}
    onClose={close} onConfirm={() => move(target === top ? null : target)}>
    <Pick label="Nhóm nhận" value={target} set={setTarget} choices={choices}/>
    {group && <Typography variant="body2" color="text.secondary">Toàn bộ dòng và nhóm con đi theo nhóm này.</Typography>}
  </ConfirmDialog>;
}

function CodeCard({ title, code, name, facts, action, fresh }: { title: string; code: string; name: string | null; facts: [string, string | null][]; action?: ReactNode; fresh?: boolean }) {
  return <Stack component="section" aria-label={title} gap={.5} sx={{ p: 1.5, border: 1, borderColor: fresh ? 'primary.main' : 'divider', borderRadius: 1.5, bgcolor: 'background.paper', minWidth: 0 }}>
    <Stack direction="row" alignItems="center" justifyContent="space-between" minHeight={30}><Typography variant="caption" color="text.secondary" fontWeight={600}>{title}</Typography>{action}</Stack>
    <Typography fontWeight={700} sx={{ overflowWrap: 'anywhere', fontFeatureSettings: '"calt" 0' }}>{code || 'Chưa có mã'}</Typography><Clip text={name} lines={3}/>
    <Typography variant="body2" color="text.secondary">{facts.filter(([, value]) => value).map(([label, value]) => label + ': ' + value).join(' · ')}</Typography></Stack>;
}

interface Impact { approved: boolean; usage: NormUse; items: { proposalId: string | null; number: string | null; state: string; quantity: number; ordered: boolean; received: boolean; payment: boolean; allocated: boolean }[] }
/** Changes the code of one line with a reason. Quantity that already has a proposal stays on the old code. */
export function ReplaceDialog({ project, line, version, content, groups, price, close, done }: {
  project: Project; line: NormLine; version: number; content: NormContent; groups: Map<string, string>; price: boolean; close: () => void; done: (outcome: Outcome) => void;
}) {
  const [material, choose] = useState<CatalogMaterial>();
  const [choosing, showChoices] = useState(false);
  const [reason, setReason] = useState('');
  const [split, setSplit] = useState(false);
  const [keepText, setKeepText] = useState(false);
  const impact = useProcurement<Impact>('/projects/' + project.id + '/norm-lines/' + line.key + '/impact');
  const send = useNormCommand();
  const used = impact.data?.usage.requested ?? 0;
  const left = line.quantity == null ? null : clean(line.quantity - used);
  const stuck = used > 0 && (left == null || left <= 0);
  const loose = impact.data?.items.filter(row => !row.allocated).length ?? 0;
  return <DetailDrawer open wide title="Thay mã vật tư" subtitle={line.code + (line.group ? ' · ' + groups.get(line.group) : '')} close={() => { if (!send.isPending) close(); }}
    footer={<><Button onClick={close} disabled={send.isPending}>Hủy</Button><Button variant="contained" loading={send.isPending} disabled={!material || !reason.trim() || !impact.isSuccess || stuck || used > 0 && !split}
      onClick={() => send.mutate({ path: '/projects/' + project.id + '/norm-draft/lines/' + line.key + '/replace', body: { expectedVersion: version, materialId: material!.id, code: material!.code, unit: material!.unit ?? line.unit, reason: reason.trim(), split: used > 0, keepText } }, { onSuccess: done })}>
      {used > 0 ? 'Tách dòng và thay mã' : 'Thay mã'}</Button></>}>
    <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', sm: '1fr 28px 1fr' }, gap: 1, alignItems: 'stretch' }}>
      <CodeCard title="Mã hiện tại" code={line.code} name={line.description} facts={[['ĐVT', line.unit], ['Quy cách', line.specification], ['Hãng', line.brand], ['Xuất xứ', line.origin], ['KL BVTC được duyệt', line.quantityText ?? number(line.quantity)], ...(price ? [['Đơn giá', money(line.price)] as [string, string]] : [])]}/>
      <Box aria-hidden sx={{ display: { xs: 'none', sm: 'grid' }, placeItems: 'center', color: 'text.secondary' }}><ProcurementIcon path="M5 12h14M13 6l6 6-6 6"/></Box>
      {material ? <CodeCard fresh title="Mã mới" code={material.code} name={keepText ? line.description : material.name} facts={[['ĐVT', material.unit], ...(keepText ? [['Quy cách', line.specification], ['Hãng', line.brand], ['Xuất xứ', line.origin]] as [string, string | null][] : []), ...(price ? [['Đơn giá', 'Cần áp giá lại'] as [string, string]] : [])]} action={<Button size="small" onClick={() => showChoices(true)}>Chọn mã khác</Button>}/>
        : <Box sx={{ display: 'grid', placeItems: 'center', p: 2, border: '1px dashed', borderColor: tones.neutral.fill, borderRadius: 1.5 }}><Button variant="contained" onClick={() => showChoices(true)}>Chọn mã mới</Button></Box>}
    </Box>
    {material?.unit && unitKey(material.unit) !== unitKey(line.unit) && <Alert severity="warning">Đơn vị tính đổi từ {line.unit ?? 'trống'} sang {material.unit}. Số lượng giữ nguyên số cũ, cần kiểm tra lại quy đổi.</Alert>}
    <FormControlLabel label="Giữ nội dung, quy cách, hãng và xuất xứ của dòng cũ" control={<Checkbox checked={keepText} onChange={event => setKeepText(event.target.checked)}/>}/>
    <Pending loading={impact.isPending} error={impact.error} retry={() => void impact.refetch()}/>
    {impact.data && (impact.data.items.length ? <>
      <Typography variant="subtitle2">Nghiệp vụ mua hàng bị ảnh hưởng</Typography>
      <RecordFacts fields={[['Đang chờ duyệt', number(impact.data.usage.pending)], ['Đã duyệt mua', number(impact.data.usage.approved)], ['Đã đặt mua', number(impact.data.usage.ordered)], ['Đã nhận', number(impact.data.usage.received)]]}/>
      <Register title="Đề xuất liên quan" rows={impact.data.items.map((row, index) => ({ ...row, id: String(index) }))} rowKey={row => row.id} headings={['Đề xuất', 'Trạng thái', 'Khối lượng', 'Đã đặt', 'Đã nhận', 'Thanh toán', 'Gắn dòng này']}
        render={row => [row.number ?? 'Đề xuất', <Status key="state" value={row.state}/>, number(row.quantity), row.ordered ? 'Có' : 'Chưa', row.received ? 'Có' : 'Chưa', row.payment ? 'Đã có phiếu' : 'Chưa', row.allocated ? 'Có' : 'Chưa rõ']}/>
      {loose > 0 && <Alert severity="info">{loose} đề xuất cùng mã chưa ghi rõ dòng định mức. Chứng từ này giữ nguyên mã cũ.</Alert>}
      {stuck ? <Alert severity="warning">Toàn bộ khối lượng của dòng đã có đề xuất nên không còn phần để chuyển sang mã mới. Chứng từ đã phát sinh giữ nguyên.</Alert>
        : used > 0 && <Alert severity="warning"><FormControlLabel label={'Giữ ' + number(used) + ' ' + (line.unit ?? '') + ' đã đề xuất ở mã cũ và chuyển ' + number(left) + ' ' + (line.unit ?? '') + ' còn lại sang dòng mới'}
          control={<Checkbox checked={split} onChange={event => setSplit(event.target.checked)}/>}/></Alert>}
    </> : <Alert severity="success">Dòng này chưa có đề xuất mua hàng.</Alert>)}
    <TextField required multiline minRows={2} label="Lý do thay mã" value={reason} onChange={event => setReason(event.target.value)} slotProps={{ htmlInput: { maxLength: 1200 } }}/>
    <Pending error={send.error}/>
    <LineChanges project={project.id} line={line.key}/>
    {choosing && <MaterialDialog project={project} content={content} line={line} start="" paths={groups} close={() => showChoices(false)} pick={picked => { choose(picked); showChoices(false); return true; }}/>}
  </DetailDrawer>;
}
