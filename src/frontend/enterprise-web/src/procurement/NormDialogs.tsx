import { useDeferredValue, useMemo, useRef, useState, type ReactNode } from 'react';
import { Alert, Box, Button, Checkbox, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel, Stack, Tab, Table, TableBody, TableCell, TableHead, TableRow, Tabs, TextField, Typography } from '@mui/material';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { command, query, useProcurement, type Choice, type Outcome, type Page, type Project, type Request } from './api';
import { DetailDrawer, money, number, Pagination, Pending, Pick, ProcurementIcon, RecordFacts, Register, Status, choice } from './shared';
import { ConfirmDialog, EmptyState, tones } from '../ui';
import { LineChanges } from './NormView';
import { Clip } from './NormCheck';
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

export interface CatalogMaterial extends Choice { code: string; unit: string; unitCode: string }
export interface NewLine { code: string; description: string; specification: string; brand: string; origin: string; unit: string; quantity: string }
const blank: NewLine = { code: '', description: '', specification: '', brand: '', origin: '', unit: '', quantity: '' };
const top = 'top';
const groupChoices = (groups: NormGroup[], paths: Map<string, string>) => arrange({ groups, lines: [] }, new Set()).flatMap(row => row.kind === 'group' && row.group ? [choice(row.key, paths.get(row.key)!)] : []);

/** Adds material to a group that is always in view, or changes the code of one line. Codes the catalog does not have yet can be typed on the second tab. */
export function MaterialDialog({ project, content, line, start, group, paths, close, pick, custom }: {
  project: Project; content: NormContent; line?: NormLine; start?: string; group?: string | null; paths: Map<string, string>;
  close: () => void; pick: (materials: { material: CatalogMaterial; quantity: string }[], group: string | null) => void; custom?: (values: NewLine, group: string | null, more: boolean) => string | undefined;
}) {
  const multiple = !line;
  const [search, setSearch] = useState(start ?? line?.code ?? '');
  const [offset, page] = useState(0);
  const [chosen, choose] = useState<{ material: CatalogMaterial; quantity: string }[]>([]);
  const [into, setInto] = useState(group ?? top);
  const [tab, setTab] = useState('catalog');
  const [values, setValues] = useState<NewLine>(line && !line.materialId ? { ...blank, code: start ?? line.code, unit: line.unit ?? '' } : blank);
  const [problem, setProblem] = useState('');
  const [added, setAdded] = useState(0);
  const firstField = useRef<HTMLInputElement>(null);
  const term = useDeferredValue(search.trim());
  const catalog = useProcurement<Page<CatalogMaterial>>('/projects/' + project.id + '/materials' + query({ limit: 50, offset, search: term }), true, { keepPrevious: true });
  const everything = useProcurement<Page<CatalogMaterial>>('/projects/' + project.id + '/materials' + query({ limit: 1 }));
  const empty = everything.data?.count === 0;
  const own = tab === 'new' && custom;
  const used = useMemo(() => { const map = new Map<string, NormLine[]>(); for (const item of content.lines) if (item.materialId && item.key !== line?.key) map.set(item.materialId, [...map.get(item.materialId) ?? [], item]); return map; }, [content.lines, line]);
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
  const ready = Boolean(values.code.trim() && values.unit.trim());
  return <Dialog open onClose={close} fullWidth maxWidth="lg" aria-labelledby="norm-material-title" slotProps={{ paper: { sx: { height: 'min(760px, calc(100dvh - 48px))' } } }}>
    <DialogTitle id="norm-material-title">{multiple ? 'Thêm vật tư' : 'Chọn mã vật tư'}</DialogTitle>
    <DialogContent sx={{ display: 'flex', flexDirection: 'column', gap: 1.5, overflow: 'hidden', pb: 1.5 }}>
      {multiple ? <Stack direction="row" alignItems="center" gap={1.5} flexWrap="wrap" sx={{ p: 1.25, borderRadius: 1.5, bgcolor: 'primary.light' }}><Box sx={{ flex: '1 1 360px', '& > *': { width: '100%', bgcolor: 'background.paper', borderRadius: 1 } }}>
        <Pick label="Thêm vào hạng mục, nhóm" value={into} set={value => setInto(value || top)} choices={[choice(top, unclassified), ...groupChoices(content.groups, paths)]}/></Box>
        <Typography variant="body2" color="text.secondary" sx={{ flex: '1 1 260px' }}>{number(content.lines.filter(item => item.group === target).length)} dòng đang nằm trực tiếp trong nhóm này. Dòng mới được thêm vào cuối nhóm.</Typography></Stack>
        : <Typography variant="body2" color="text.secondary">{[line.code || 'Chưa có mã', line.description, line.group ? paths.get(line.group) : unclassified].filter(Boolean).join(' · ')}</Typography>}
      {custom && <Tabs value={own ? 'new' : 'catalog'} onChange={(_, value: string) => setTab(value)} aria-label="Nguồn vật tư" sx={{ flex: 'none', borderBottom: 1, borderColor: 'divider' }}><Tab value="catalog" label={'Từ danh mục dự án' + (everything.data ? ' (' + number(everything.data.count) + ')' : '')}/><Tab value="new" label="Mã chưa có trong danh mục"/></Tabs>}
      {own ? <Stack component="form" id="norm-new-line" gap={2} sx={{ overflow: 'auto', pt: 1 }} onSubmit={event => { event.preventDefault(); if (ready) add(false); }}>
        <Stack direction="row" gap={1.5} flexWrap="wrap">{field('code', 'Mã vật tư', 240, { required: true })}{field('unit', 'Đơn vị tính', 120, { required: true })}{multiple && field('quantity', 'KL BVTC', 120)}</Stack>
        {multiple && <><Box sx={{ display: 'flex' }}>{field('description', 'Nội dung', 300, { max: 2000 })}</Box><Stack direction="row" gap={1.5} flexWrap="wrap">{field('specification', 'Quy cách', 240, { max: 400, grow: true })}{field('brand', 'Hãng', 160)}{field('origin', 'Xuất xứ', 160)}</Stack></>}
        {problem && <Alert severity="error">{problem}</Alert>}
        <Alert severity="info">Dòng được lưu ngay trong bản nháp. Mã cần được duyệt vào danh mục trước khi trình duyệt định mức, qua Đề nghị cấp mã.</Alert>
        {added > 0 && <Typography variant="body2" role="status" color="success.main" fontWeight={600}>Đã thêm {number(added)} dòng vào {target ? paths.get(target) : unclassified}.</Typography>}
      </Stack> : empty ? <Box sx={{ my: 'auto' }}><EmptyState title="Danh mục của dự án chưa có vật tư." action={custom && <Button variant="contained" onClick={() => setTab('new')}>Nhập mã chưa có trong danh mục</Button>}>Nhập dòng với mã cần cấp, hoặc nhập từ Excel, rồi đề nghị cấp mã một lần cho mọi dòng.</EmptyState></Box> : <>
        <TextField autoFocus type="search" label="Tìm theo mã, tên, quy cách, hãng, xuất xứ" value={search} onChange={event => { setSearch(event.target.value); page(0); }} slotProps={{ htmlInput: { maxLength: 120 } }}/>
        <Pending loading={catalog.isPending} error={catalog.error} retry={() => void catalog.refetch()}/>
        {catalog.data && <Box sx={{ flex: 1, minHeight: 0, display: 'flex', flexDirection: { xs: 'column', md: 'row' }, gap: 1.5 }}>
          <Stack sx={{ flex: 1, minWidth: 0, minHeight: 160 }} gap={.5}>{catalog.data.items.length ? <Box role="region" tabIndex={0} aria-label="Danh mục vật tư" sx={{ overflow: 'auto', flex: 1, minHeight: 0, border: 1, borderColor: 'divider', borderRadius: 1.5 }}><Table size="small" stickyHeader aria-label="Danh mục vật tư">
            <TableHead><TableRow>{multiple && <TableCell padding="checkbox"/>}{['Mã vật tư', 'Tên và thông tin kỹ thuật', 'ĐVT', 'Trong định mức', ...(multiple ? [] : [''])].map((label, index) => <TableCell key={index}>{label}</TableCell>)}</TableRow></TableHead>
            <TableBody>{catalog.data.items.map(row => { const same = used.get(row.id) ?? []; const on = chosen.some(item => item.material.id === row.id); const flip = () => choose(on ? chosen.filter(item => item.material.id !== row.id) : [...chosen, { material: row, quantity: '' }]);
              const detail = [...new Set(same.flatMap(item => [item.specification, item.brand, item.origin]).filter(Boolean))].slice(0, 5).join(' · ');
              return <TableRow key={row.id} hover selected={on} onClick={multiple ? flip : undefined} sx={{ cursor: multiple ? 'pointer' : undefined, '& td': { verticalAlign: 'middle' } }}>
                {multiple && <TableCell padding="checkbox"><Checkbox size="small" checked={on} onClick={event => event.stopPropagation()} onChange={flip} slotProps={{ input: { 'aria-label': 'Chọn ' + row.code } }}/></TableCell>}
                <TableCell sx={{ fontWeight: 600, fontFeatureSettings: '"calt" 0', minWidth: 170, overflowWrap: 'anywhere' }}>{row.code}</TableCell>
                <TableCell sx={{ minWidth: 260 }}><Clip text={row.name}/>{detail && <Typography component="span" display="block" variant="caption" color="text.secondary">{detail}</Typography>}</TableCell><TableCell>{row.unit}</TableCell>
                <TableCell sx={{ minWidth: 130 }}>{same.length ? <Typography component="span" variant="caption" title={[...new Set(same.map(item => item.group ? paths.get(item.group) : unclassified))].join('\n')}>{number(same.length)} dòng, {number(new Set(same.map(item => item.group)).size)} nhóm</Typography> : <Typography component="span" variant="caption" color="text.secondary">Chưa có</Typography>}</TableCell>
                {!multiple && <TableCell align="right"><Button size="small" variant="outlined" aria-label={'Dùng mã ' + row.code} onClick={() => pick([{ material: row, quantity: '' }], null)} sx={{ whiteSpace: 'nowrap' }}>Dùng mã</Button></TableCell>}</TableRow>; })}</TableBody></Table></Box>
            : <Box sx={{ my: 'auto' }}><EmptyState title="Không có vật tư phù hợp." action={custom && <Button variant="outlined" onClick={() => { setValues(current => ({ ...current, code: current.code || search.trim() })); setTab('new'); }}>Nhập mã chưa có trong danh mục</Button>}/></Box>}
            <Pagination size={50} offset={offset} count={catalog.data.count} change={page}/></Stack>
          {multiple && chosen.length > 0 && <Stack component="section" aria-label="Vật tư đã chọn" sx={{ width: { md: 320 }, maxHeight: { xs: 190, md: 'none' }, minHeight: 0, border: 1, borderColor: 'divider', borderRadius: 1.5, flex: 'none' }}>
            <Typography variant="subtitle2" sx={{ px: 1.25, py: 1, borderBottom: 1, borderColor: 'divider' }}>Đã chọn {number(chosen.length)}</Typography>
            <Box sx={{ overflow: 'auto', flex: 1, px: 1.25 }}>{chosen.map(({ material, quantity }, index) => <Stack key={material.id} direction="row" alignItems="center" gap={1} sx={{ py: 1, borderBottom: 1, borderColor: 'divider' }}>
              <Typography variant="body2" fontWeight={600} title={material.name} sx={{ flex: 1, minWidth: 0, overflowWrap: 'anywhere', fontFeatureSettings: '"calt" 0' }}>{material.code}</Typography>
              <TextField value={quantity} placeholder="KL" onChange={event => choose(chosen.map((item, position) => position === index ? { ...item, quantity: event.target.value } : item))} sx={{ width: 74 }} slotProps={{ htmlInput: { 'aria-label': 'KL BVTC của ' + material.code, maxLength: 60, style: { textAlign: 'right' } }, input: { notched: false } }}/>
              <Typography variant="caption" sx={{ width: 32 }} noWrap>{material.unit}</Typography></Stack>)}</Box></Stack>}
        </Box>}</>}
    </DialogContent>
    <DialogActions sx={{ borderTop: 1, borderColor: 'divider', pt: 1.5 }}><Typography variant="body2" color="text.secondary" sx={{ mr: 'auto', display: { xs: 'none', sm: 'block' } }}>Một mã có thể nằm ở nhiều hạng mục hoặc nhiều dòng.</Typography><Button onClick={close}>Đóng</Button>
      {own ? <>{multiple && <Button variant="outlined" disabled={!ready} onClick={() => add(true)}>Thêm và nhập tiếp</Button>}<Button type="submit" form="norm-new-line" variant="contained" disabled={!ready}>{multiple ? 'Thêm dòng' : 'Dùng mã này'}</Button></>
        : multiple && <Button variant="contained" disabled={!chosen.length} onClick={() => { const wrong = chosen.find(item => !readQuantity(item.quantity)); if (wrong) { setProblem('KL BVTC của ' + wrong.material.code + ' không hợp lệ.'); return; } pick(chosen, target); }}>Thêm {number(chosen.length)} vật tư</Button>}</DialogActions>
    {problem && !own && <Alert severity="error" sx={{ borderRadius: 0 }}>{problem}</Alert>}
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

const bulkFields = [['quantity', 'KL BVTC'], ['contract', 'KL hợp đồng'], ['unit', 'Đơn vị tính'], ['specification', 'Quy cách'], ['brand', 'Hãng'], ['origin', 'Xuất xứ'], ['category', 'Loại'], ['note', 'Ghi chú']] as const;
/** Writes one value into the same column of every selected line. */
export function BulkDialog({ lines, price, close, apply }: { lines: NormLine[]; price: boolean; close: () => void; apply: (column: string, value: string) => string | undefined }) {
  const [column, setColumn] = useState('');
  const [value, setValue] = useState('');
  const [problem, setProblem] = useState('');
  const kept = column === 'unit' ? lines.filter(line => line.materialId).length : 0;
  return <ConfirmDialog open title={'Sửa hàng loạt ' + number(lines.length) + ' dòng'} confirmLabel={value.trim() ? 'Áp dụng' : 'Xóa giá trị'} disabled={!column || kept === lines.length} onClose={close} onConfirm={() => { const refused = apply(column, value); if (refused) setProblem(refused); }}>
    <Pick label="Cột cần sửa" value={column} set={next => { setColumn(next); setProblem(''); }} choices={[...bulkFields, ...(price ? [['price', 'Đơn giá'] as const] : [])].map(([id, name]) => choice(id, name))}/>
    <TextField label="Giá trị mới" value={value} error={Boolean(problem)} helperText={problem || 'Để trống để xóa giá trị. Có thể Hoàn tác trước khi lưu.'} onChange={event => { setValue(event.target.value); setProblem(''); }} slotProps={{ htmlInput: { maxLength: 2000 } }}/>
    {kept > 0 && <Alert severity="info">{number(kept)} dòng đã liên kết danh mục giữ nguyên đơn vị tính của danh mục.</Alert>}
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
      onClick={() => send.mutate({ path: '/projects/' + project.id + '/norm-draft/lines/' + line.key + '/replace', body: { expectedVersion: version, materialId: material!.id, reason: reason.trim(), split: used > 0, keepText } }, { onSuccess: done })}>
      {used > 0 ? 'Tách dòng và thay mã' : 'Thay mã'}</Button></>}>
    <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', sm: '1fr 28px 1fr' }, gap: 1, alignItems: 'stretch' }}>
      <CodeCard title="Mã hiện tại" code={line.code} name={line.description} facts={[['ĐVT', line.unit], ['Quy cách', line.specification], ['Hãng', line.brand], ['Xuất xứ', line.origin], ['KL BVTC', line.quantityText ?? number(line.quantity)], ...(price ? [['Đơn giá', money(line.price)] as [string, string]] : [])]}/>
      <Box aria-hidden sx={{ display: { xs: 'none', sm: 'grid' }, placeItems: 'center', color: 'text.secondary' }}><ProcurementIcon path="M5 12h14M13 6l6 6-6 6"/></Box>
      {material ? <CodeCard fresh title="Mã mới" code={material.code} name={keepText ? line.description : material.name} facts={[['ĐVT', material.unitCode], ...(keepText ? [['Quy cách', line.specification], ['Hãng', line.brand], ['Xuất xứ', line.origin]] as [string, string | null][] : []), ...(price ? [['Đơn giá', 'Cần áp giá lại'] as [string, string]] : [])]} action={<Button size="small" onClick={() => showChoices(true)}>Chọn mã khác</Button>}/>
        : <Box sx={{ display: 'grid', placeItems: 'center', p: 2, border: '1px dashed', borderColor: tones.neutral.fill, borderRadius: 1.5 }}><Button variant="contained" onClick={() => showChoices(true)}>Chọn mã mới</Button></Box>}
    </Box>
    {material && unitKey(material.unitCode) !== unitKey(line.unit) && unitKey(material.unit) !== unitKey(line.unit) && <Alert severity="warning">Đơn vị tính đổi từ {line.unit ?? 'trống'} sang {material.unitCode}. Số lượng giữ nguyên số cũ, cần kiểm tra lại quy đổi.</Alert>}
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
    {choosing && <MaterialDialog project={project} content={content} line={line} start="" paths={groups} close={() => showChoices(false)} pick={([item]) => { choose(item.material); showChoices(false); }}/>}
  </DetailDrawer>;
}
