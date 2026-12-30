import { useCallback, useMemo, useState, type ReactNode } from 'react';
import { Alert, Box, Button, Stack, Tab, Table, TableBody, TableCell, TableHead, TableRow, Tabs, TextField, ToggleButton, ToggleButtonGroup, Typography } from '@mui/material';
import { ActivityTimeline, EmptyState, StatusIndicator, TableToolsSlot, useKept, type Tone } from '../ui';
import { permits, query, useProcurement, type Outcome, type Page, type Project } from './api';
import { CommandForm, DetailButton, DetailDrawer, ExportButton, money, number, Pagination, Pending, Pick, procLink, RecordFacts, Register, Section, Status, choice, statusLabel } from './shared';
import { SignatureEvidence } from './Documents';
import { NormGrid, normColumns, Remaining } from './NormGrid';
import { Bar, Figures, Gap, NormTree, NormWorkspace, ToolButton, useNormTable, useTreePanel, type Figure } from './NormWorkspace';
import { arrange, contractGap, descendants, detailContent, groupPaths, lineAmount, matcher, plain, remaining, sum, totalsByCode, unclassified, writeQuantity,
  type NormContent, type NormDetailData, type NormLine, type NormTotal, type NormUsage } from './normModel';

const moment = new Intl.DateTimeFormat('vi-VN', { dateStyle: 'short', timeStyle: 'short', timeZone: 'Asia/Ho_Chi_Minh' });
export const at = (value: string | null | undefined) => value ? moment.format(new Date(value)) : '—';
const round = (value: number | null) => value == null ? null : Math.round(value);

export const lineSummary = (price: boolean) => (lines: NormLine[]) => {
  const amount = price ? round(sum(lines.map(lineAmount))) : null;
  return number(lines.length) + ' dòng' + (amount == null ? '' : ' · ' + money(amount));
};

export const attentions = [choice('gap', 'KL hợp đồng khác BVTC'), choice('over', 'Vượt hạn mức'), choice('text', 'KL trống hoặc là chữ'), choice('unlinked', 'Chưa liên kết danh mục')];
export const attention = (kind: string, usage?: NormUsage) => (line: NormLine) => kind === 'gap' ? Boolean(contractGap(line))
  : kind === 'over' ? (remaining(line, usage?.lines?.[line.key]) ?? 0) < 0 : kind === 'text' ? line.quantity == null : kind === 'unlinked' ? !line.materialId : true;

/** Material of one norm revision, by work item or added up by code. With `head` it is the working area of a page; without it, a part of a record drawer. */
export function NormView({ project, content, usage, price, dense, head }: { project: string; content: NormContent; usage?: NormUsage; price: boolean; dense?: boolean; head?: ReactNode }) {
  const [mode, setMode] = useKept('norm.mode', 'tree');
  const [search, setSearch] = useState('');
  const [scope, setScope] = useState('');
  const [only, setOnly] = useState('');
  const [opened, open] = useState<NormLine>();
  const [slot, setSlot] = useState<HTMLElement | null>(null);
  const [full, setFull] = useState(false);
  const leaveFull = useCallback(() => setFull(false), []);
  const tree = useTreePanel(Boolean(head));
  const columns = useMemo(() => normColumns({ price, usage }), [price, usage]);
  const table = useNormTable('norm-tree', columns, ['basic', 'technical', ...(price ? ['cost' as const] : []), ...(usage?.visible ? ['use' as const] : [])]);
  const paths = useMemo(() => groupPaths(content.groups), [content.groups]);
  const totals = useMemo(() => totalsByCode(content.lines, usage), [content.lines, usage]);
  const found = useMemo(() => matcher(search, paths), [search, paths]);
  const filtered = Boolean(found || scope || only);
  const matches = useMemo(() => {
    const special = attention(only, usage);
    const inside = scope && scope !== unclassified ? descendants(content.groups, scope) : undefined;
    return (line: NormLine) => (!found || found(line)) && (!scope || (inside ? inside.has(line.group ?? '') : !line.group)) && special(line);
  }, [found, scope, only, usage, content.groups]);
  const rows = useMemo(() => arrange(content, found ? new Set() : table.collapsed, found || only ? matches : undefined, scope || undefined), [content, found, only, scope, table.collapsed, matches]);
  const lines = useMemo(() => filtered ? content.lines.filter(matches) : content.lines, [content.lines, filtered, matches]);
  const gaps = content.lines.filter(contractGap).length;
  const over = usage?.visible ? content.lines.filter(attention('over', usage)).length : 0;
  const overCodes = totals.filter(row => row.unallocated > 0 && (row.remaining ?? 0) < 0).length;
  const words = content.lines.filter(line => line.quantity == null).length;
  const amount = price ? round(sum(content.lines.map(lineAmount))) : null;
  const unpriced = content.lines.filter(line => lineAmount(line) == null).length;
  const loose = totals.filter(row => row.unallocated > 0).length;
  const sections = content.groups.filter(group => !group.parent);
  const filter = (kind: string) => ({ selected: only === kind, onClick: () => setOnly(only === kind ? '' : kind) });
  const figures: Figure[] = [{ label: 'hạng mục, ' + number(content.groups.length - sections.length) + ' nhóm con', value: number(sections.length) }, { label: 'dòng vật tư', value: number(content.lines.length) },
    { label: 'mã khác nhau', value: number(new Set(content.lines.map(line => line.code.toUpperCase())).size) }, { label: 'dòng KL hợp đồng khác BVTC', value: number(gaps), tone: gaps ? 'warning' : undefined, ...filter('gap') },
    { label: 'dòng KL trống hoặc là chữ', value: number(words), hint: 'Không cộng vào tổng', ...filter('text') },
    ...(usage?.visible ? [{ label: 'dòng vượt hạn mức', value: number(over), hint: overCodes ? number(overCodes) + ' mã vượt do đề xuất chưa ghi dòng định mức' : undefined, tone: over || overCodes ? 'danger' as const : 'success' as const, ...filter('over') }] : []),
    ...(price ? [amount == null ? { label: 'giá trị định mức', value: 'Chưa có' } : { label: unpriced ? 'giá trị, còn ' + number(unpriced) + ' dòng chưa có giá' : 'giá trị định mức', value: money(amount) }] : [])];
  const body = <>
    {head}
    <Bar><Figures label="Tổng quan định mức" items={figures}/></Bar>
    {loose > 0 && <Alert severity="info" sx={{ borderRadius: 0 }} action={mode === 'tree' && <Button color="inherit" size="small" onClick={() => setMode('code')}>Xem theo mã</Button>}>
      {number(loose)} mã có đề xuất chưa ghi rõ dòng định mức. Khối lượng này được trừ ở chế độ Tổng hợp theo mã, không trừ vào từng dòng.</Alert>}
    <Bar>{mode === 'tree' && content.groups.length > 0 && tree.button}
      <ToggleButtonGroup exclusive size="small" value={mode} aria-label="Cách xem định mức" onChange={(_, value: string | null) => { if (value) setMode(value); }} sx={{ '& .MuiToggleButton-root': { px: 1.25, py: .5, fontSize: 13 } }}>
        <ToggleButton value="tree">Theo hạng mục</ToggleButton><ToggleButton value="code">Tổng hợp theo mã</ToggleButton>
      </ToggleButtonGroup>
      <TextField type="search" placeholder="Tìm mã, tên, quy cách, hãng…" value={search} onChange={event => setSearch(event.target.value)}
        slotProps={{ htmlInput: { maxLength: 120, 'aria-label': 'Tìm mã, tên, quy cách, hãng, xuất xứ' }, input: { notched: false } }} sx={{ flex: '1 1 14rem', maxWidth: 320 }}/>
      {filtered && <Typography variant="body2" color="text.secondary" role="status">Đang hiện {number(lines.length)}/{number(content.lines.length)} dòng.{' '}
        <Button size="small" onClick={() => { setSearch(''); setScope(''); setOnly(''); }}>Bỏ lọc</Button></Typography>}
      <Gap/>{mode === 'tree' && table.switcher}<Box ref={setSlot}>{mode === 'tree' && table.tools}</Box>
      {head && <ToolButton label={full ? 'Thoát toàn màn hình' : 'Toàn màn hình'} path={full ? 'M9 4v5H4M15 4v5h5M9 20v-5H4M15 20v-5h5' : 'M4 9V4h5M20 9V4h-5M4 15v5h5M20 15v5h-5'} pressed={full} onClick={() => setFull(!full)}/>}
    </Bar>
    <Box sx={{ display: 'flex', flexDirection: { xs: 'column', md: 'row' }, minWidth: 0, minHeight: 0, ...(head ? { flex: 1 } : { maxHeight: { md: 'max(420px, calc(100dvh - 260px))' } }) }}>
      {mode === 'tree' && content.groups.length > 0 && tree.shown && <NormTree content={content} scope={scope} choose={setScope}/>}
      {!lines.length ? <Box sx={{ flex: 1, display: 'grid', placeItems: 'center' }}><EmptyState title={filtered ? 'Không có dòng phù hợp với bộ lọc.' : 'Định mức chưa có dòng vật tư.'}/></Box>
        : mode === 'tree' ? <NormGrid fill title={dense ? 'Vật tư' : 'Dòng định mức'} rows={rows} columns={table.shown} widths={table.widths} resize={table.resize} collapsed={table.collapsed} toggle={table.toggle} summary={lineSummary(price)} open={open}/>
          : <Stack gap={1} sx={{ flex: 1, minWidth: 0, overflow: 'auto', p: 1.5, '--erp-sticky-top': '-12px', isolation: 'isolate' }}><TableToolsSlot value={slot}><NormTotals key={search + scope + only} rows={totalsByCode(lines, usage)} paths={paths} price={price} usage={usage}/></TableToolsSlot></Stack>}
    </Box></>;
  return <>{head ? <NormWorkspace label="Vật tư định mức" full={full} leave={leaveFull}>{body}</NormWorkspace> : <Box sx={{ border: 1, borderColor: 'divider', borderRadius: 1.5, bgcolor: 'background.paper', overflow: 'hidden', minWidth: 0 }}>{body}</Box>}
    <DetailDrawer open={Boolean(opened)} close={() => open(undefined)} title={opened?.code || 'Dòng định mức'} subtitle={opened?.group ? paths.get(opened.group) : unclassified}>
      {opened && <><NormLineFacts line={opened} usage={usage} price={price}/><LineChanges project={project} line={opened.key}/></>}
    </DetailDrawer>
  </>;
}

export function NormLineFacts({ line, usage, price }: { line: NormLine; usage?: NormUsage; price: boolean }) {
  const use = usage?.lines?.[line.key];
  const quantity = (value: number | null, text: string | null) => writeQuantity(value, text) ? text ?? number(value) : 'Để trống';
  return <><Typography>{line.description ?? '—'}</Typography><RecordFacts fields={[['STT trong hồ sơ', line.number], ['Mã vật tư', line.code || null], ['Quy cách', line.specification], ['Hãng', line.brand], ['Xuất xứ', line.origin],
    ['Hạng Mục', line.category], ['Đơn vị tính', line.unit], ['KL theo hợp đồng', quantity(line.contractQuantity, line.contractText)], ['KL BVTC được duyệt', quantity(line.quantity, line.quantityText)],
    ['Chênh lệch BVTC − hợp đồng', number(contractGap(line))], ...(price ? [['Đơn giá', money(line.price)], ['Thành tiền', money(lineAmount(line))]] as [string, ReactNode][] : []),
    ...(usage?.visible ? [['Đã đề xuất', number(use?.requested ?? 0)], ['Trong đó đang chờ duyệt', number(use?.pending ?? 0)], ['Đã duyệt mua', number(use?.approved ?? 0)], ['Đã đặt mua', number(use?.ordered ?? 0)],
      ['Đã nhận', number(use?.received ?? 0)], ['Hạn mức còn lại', <Remaining key="left" value={remaining(line, use)}/>]] as [string, ReactNode][] : []), ['Ghi chú', line.note]]}/></>;
}

/** Every code this line has had, with the reason, person and time. */
export function LineChanges({ project, line }: { project: string; line: string }) {
  const changes = useProcurement<{ id: string; oldCode: string; newCode: string; oldUnit: string | null; newUnit: string | null; reason: string | null; recordedAt: string; split: boolean; actor: string | null }[]>(
    '/projects/' + project + '/norm-lines/' + line + '/changes');
  if (!changes.data?.length) return <Pending error={changes.error}/>;
  return <Section title="Lịch sử đổi mã"><ActivityTimeline label="Lịch sử đổi mã" items={changes.data.map(row => ({ key: row.id, tone: 'warning' as const,
    title: (row.oldCode || 'Chưa có mã') + ' → ' + row.newCode + (row.split ? ' · tách dòng' : '') + (row.oldUnit !== row.newUnit ? ' · ' + (row.oldUnit ?? '—') + ' → ' + (row.newUnit ?? '—') : ''),
    time: at(row.recordedAt), actor: row.actor, note: row.reason }))}/></Section>;
}

/** One row per code and unit. Opening a row shows the norm lines that make up its quantity. */
function NormTotals({ rows, paths, price, usage }: { rows: NormTotal[]; paths: Map<string, string>; price: boolean; usage?: NormUsage }) {
  const [offset, page] = useState(0);
  const [picked, pick] = useState<NormTotal>();
  const repeated = rows.filter(row => row.lines.length > 1).length;
  const units = new Set(rows.map(row => row.code.toUpperCase())).size;
  return <>
    <Typography variant="body2" color="text.secondary">{number(rows.length)} dòng tổng hợp từ {number(units)} mã, {number(repeated)} mã nằm ở nhiều dòng. Cùng mã nhưng khác đơn vị tính được để riêng.</Typography>
    <Register sticky right={['Thành tiền', 'Còn lại']} title="Tổng hợp theo mã" rows={rows.slice(offset, offset + 50)} rowKey={row => row.key}
      headings={['Mã vật tư', 'Nội dung', 'ĐVT', 'Số dòng', 'KL hợp đồng', 'KL BVTC được duyệt', 'Không phải số', ...(price ? ['Thành tiền'] : []), ...(usage?.visible ? ['Đã đề xuất', 'Còn lại'] : [])]}
      render={row => [<DetailButton key="code" onClick={() => pick(row)}>{row.code || 'Chưa có mã'}</DetailButton>, <Box key="name" sx={{ minWidth: 220 }}><Box component="span" title={row.description ?? undefined} sx={{ display: '-webkit-box', WebkitLineClamp: 2, WebkitBoxOrient: 'vertical', overflow: 'hidden' }}>{row.description ?? '—'}</Box>
        {row.specifications > 1 && <Typography variant="caption" color="warning.main" display="block">{row.specifications} quy cách khác nhau</Typography>}</Box>, row.unit, row.lines.length, number(row.contract), number(row.quantity),
        [row.texts.join(', '), row.blank ? row.blank + ' dòng trống' : ''].filter(Boolean).join(' · ') || '—',
        ...(price ? [money(round(row.amount))] : []), ...(usage?.visible ? [number(row.requested), <Remaining key="left" value={row.remaining}/>] : [])]}/>
    <Pagination size={50} offset={offset} count={rows.length} change={page}/>
    <DetailDrawer wide open={Boolean(picked)} close={() => pick(undefined)} title={picked?.code || 'Chưa có mã'} subtitle={picked?.description ?? undefined}>
      {picked && <>
        <RecordFacts fields={[['Đơn vị tính', picked.unit], ['Tổng KL hợp đồng', number(picked.contract)], ['Tổng KL BVTC được duyệt', number(picked.quantity)],
          ...(usage?.visible ? [['Đã đề xuất', number(picked.requested)], ['Trong đó chưa ghi dòng', number(picked.unallocated)], ['Còn lại', <Remaining key="left" value={picked.remaining}/>]] as [string, ReactNode][] : [])]}/>
        <Register sticky right={['KL hợp đồng', 'KL BVTC được duyệt', 'Còn lại']} title="Phân bổ theo hạng mục" rows={picked.lines} rowKey={line => line.key}
          headings={['Hạng mục và nhóm', 'STT', 'Quy cách', 'KL hợp đồng', 'KL BVTC được duyệt', ...(usage?.visible ? ['Đã đề xuất', 'Còn lại'] : [])]}
          render={line => [line.group ? paths.get(line.group) : unclassified, line.number, line.specification, line.contractText ?? number(line.contractQuantity), line.quantityText ?? number(line.quantity),
            ...(usage?.visible ? [number(usage.lines?.[line.key]?.requested ?? 0), <Remaining key="left" value={remaining(line, usage.lines?.[line.key])}/>] : [])]}/>
      </>}
    </DetailDrawer>
  </>;
}

interface Change { key: string; kinds: string[]; before: NormLine | null; after: NormLine | null }
export interface Comparison { changes: Change[]; groups: { key: string; kind: string; before: string | null; after: string | null }[]; summary: Record<string, number>;
  beforeGroups: Record<string, string>; afterGroups: Record<string, string> }
export const changeKinds: Record<string, { label: string; tone: Tone }> = {
  added: { label: 'Thêm mới', tone: 'success' }, removed: { label: 'Bỏ khỏi định mức', tone: 'danger' }, material: { label: 'Thay mã', tone: 'warning' }, quantity: { label: 'Đổi KL BVTC', tone: 'info' },
  contract: { label: 'Đổi KL hợp đồng', tone: 'info' }, price: { label: 'Đổi đơn giá', tone: 'info' }, group: { label: 'Chuyển nhóm', tone: 'neutral' }, detail: { label: 'Sửa thông tin', tone: 'neutral' },
};

function Pair({ before, after, removed, added }: { before: string; after: string; removed?: boolean; added?: boolean }) {
  if (added) return <Box component="ins" sx={{ textDecoration: 'none', color: 'success.main', fontWeight: 600 }}>{after}</Box>;
  if (removed) return <Box component="del" sx={{ color: 'error.main' }}>{before}</Box>;
  if (before === after) return <>{after}</>;
  return <Box sx={{ lineHeight: 1.4 }}><Box component="del" sx={{ color: 'text.secondary', display: 'block' }}>{before}</Box>
    <Box component="ins" sx={{ textDecoration: 'none', fontWeight: 700, bgcolor: 'warning.light', color: 'text.primary', px: .5, borderRadius: .5 }}>{after}</Box></Box>;
}

/** Changes between two revisions, or between a revision and the saved draft when `to` is missing. Lines are matched by their key, not by code. */
export function NormCompare({ project, from, to, price }: { project: string; from: string; to?: string; price: boolean }) {
  const data = useProcurement<Comparison>('/projects/' + project + '/norms/compare' + query({ from, to }));
  const [kind, setKind] = useState('');
  const [search, setSearch] = useState('');
  const [offset, page] = useState(0);
  const text = plain(search.trim());
  const rows = (data.data?.changes ?? []).filter(row => (!kind || row.kinds.includes(kind)) && (!text || [row.before, row.after].some(line => line && plain(line.code + ' ' + (line.description ?? '')).includes(text))));
  const show = (value: number | null | undefined, words?: string | null) => words ?? number(value);
  return <Stack gap={1.5} minWidth={0}>
    <Pending loading={data.isPending} error={data.error} retry={() => void data.refetch()}/>
    {data.data && (!data.data.changes.length && !data.data.groups.length ? <EmptyState title="Hai bản có nội dung giống nhau."/> : <>
      <Stack direction="row" gap={1} flexWrap="wrap" alignItems="center">
        <Pick label="Loại thay đổi" value={kind} set={value => { setKind(value); page(0); }} all={'Tất cả (' + data.data.changes.length + ' dòng)'}
          choices={Object.entries(changeKinds).filter(([id]) => data.data!.summary[id]).map(([id, item]) => choice(id, item.label + ' (' + data.data!.summary[id] + ')'))}/>
        <TextField size="small" type="search" label="Tìm mã hoặc nội dung" value={search} onChange={event => { setSearch(event.target.value); page(0); }}/>
      </Stack>
      {data.data.groups.length > 0 && <Box component="details"><Typography component="summary" variant="body2" sx={{ cursor: 'pointer', color: 'primary.main' }}>{data.data.groups.length} hạng mục, nhóm thay đổi</Typography>
        <Register title="Hạng mục thay đổi" rows={data.data.groups} rowKey={row => row.key} headings={['Thay đổi', 'Trước', 'Sau']}
          render={row => [row.kind === 'added' ? 'Thêm nhóm' : row.kind === 'removed' ? 'Bỏ nhóm' : 'Đổi tên hoặc vị trí', row.before, row.after]}/></Box>}
      {rows.length > 0 ? <Box sx={{ overflow: 'auto', maxHeight: '66vh', border: 1, borderColor: 'divider', borderRadius: 1.5 }} tabIndex={0} role="region" aria-label="So sánh định mức">
        <Table stickyHeader size="small" aria-label="So sánh định mức" sx={{ minWidth: 1080 }}><TableHead><TableRow>
          {['Thay đổi', 'Mã vật tư', 'Nội dung', 'Hạng mục', 'ĐVT', 'KL hợp đồng', 'KL BVTC được duyệt', ...(price ? ['Đơn giá'] : [])].map((label, index) => <TableCell key={label} align={index > 4 ? 'right' : undefined} sx={{ whiteSpace: 'nowrap' }}>{label}</TableCell>)}
        </TableRow></TableHead><TableBody>{rows.slice(offset, offset + 50).map(({ key, kinds, before, after }) => {
          const side = { removed: !after, added: !before };
          const pair = (read: (line: NormLine) => string | null | undefined) => <Pair {...side} before={before && read(before) || '—'} after={after && read(after) || '—'}/>;
          return <TableRow key={key} sx={{ verticalAlign: 'top' }}>
            <TableCell><Stack gap={.5}>{kinds.map(item => <StatusIndicator key={item} tone={changeKinds[item]?.tone ?? 'neutral'}>{changeKinds[item]?.label ?? item}</StatusIndicator>)}</Stack></TableCell>
            <TableCell sx={{ whiteSpace: 'nowrap' }}>{pair(line => line.code)}</TableCell>
            <TableCell sx={{ minWidth: 240 }}>{pair(line => [line.description, line.specification, line.brand, line.origin].filter(Boolean).join(' · '))}</TableCell>
            <TableCell sx={{ minWidth: 170 }}><Pair {...side} before={before?.group ? data.data!.beforeGroups[before.group] : unclassified} after={after?.group ? data.data!.afterGroups[after.group] : unclassified}/></TableCell>
            <TableCell>{pair(line => line.unit)}</TableCell>
            <TableCell align="right">{pair(line => show(line.contractQuantity, line.contractText))}</TableCell>
            <TableCell align="right">{pair(line => show(line.quantity, line.quantityText))}</TableCell>
            {price && <TableCell align="right">{pair(line => money(line.price))}</TableCell>}
          </TableRow>;
        })}</TableBody></Table></Box> : data.data.changes.length > 0 && <EmptyState title="Không có thay đổi phù hợp với bộ lọc."/>}
      <Pagination size={50} offset={offset} count={rows.length} change={page}/>
    </>)}
  </Stack>;
}

/** People and times of every signing round of the revision. */
export function NormRounds({ detail, project }: { detail: NormDetailData; project: string }) {
  if (!detail.rounds.length) return <EmptyState title="Phiên bản này chưa có lượt trình ký."/>;
  const labels: Record<string, string> = { 'norm.price': 'Áp giá', 'norm.price-first': 'Áp giá trước', 'norm.supplement': 'Bổ sung định mức', norm: 'Định mức' };
  return <Stack gap={2}>{detail.rounds.map((round, index) => <Section key={round.id} title={'Lượt trình ' + (index + 1) + ' · ' + (labels[round.workflow] ?? 'Định mức')}>
    <ActivityTimeline label={'Lượt trình ' + (index + 1)} items={[{ key: 'submitted', title: 'Trình ký', time: at(round.submittedAt), actor: round.author, tone: 'info' as const },
      ...round.steps.map(step => ({ key: step.position, title: step.outcome ? statusLabel(step.outcome) : round.closedAt ? 'Chưa ký' : 'Chờ ký', time: step.at ? at(step.at) : undefined,
        actor: [step.name, step.role].filter(Boolean).join(' · ') || 'Bước ' + (step.position + 1), note: step.reason,
        tone: step.outcome === 'approved' ? 'success' as const : step.outcome === 'rejected' ? 'danger' as const : 'neutral' as const }))]}/>
    {detail.signedRounds.includes(round.id) && <SignatureEvidence project={project} round={round.id}/>}
  </Section>)}</Stack>;
}

export interface NormRecord { id: string; revision: number; previousRevisionId?: string | null; sourceNumber: string | null; recordedAt: string; projectId: string; code: string; name: string; author: string | null;
  state: string; effective: boolean; lines: number; amount: number | null }
export const versionName = (row: { revision: number; recordedAt?: string | null }) => 'Phiên bản ' + row.revision + ' · ' + at(row.recordedAt);
export const useNormHistory = (project: string | null) => useProcurement<Page<NormRecord>>(project ? '/norm-register' + query({ projectId: project }) : null);

/** The whole record of one revision: content, what changed, who signed. Used in the register, on the project page and for approval. */
export function NormDetail({ project, revision, embedded }: { project: Project; revision: string; embedded?: 'approval' }) {
  const root = '/projects/' + project.id + '/norms/';
  const detail = useProcurement<NormDetailData>(root + revision);
  const usage = useProcurement<NormUsage>(root + revision + '/usage', detail.isSuccess);
  const history = useNormHistory(project.id);
  const [tab, setTab] = useState('lines');
  const [base, setBase] = useState('');
  const content = useMemo(() => detail.data && detailContent(detail.data), [detail.data]);
  const price = permits(project, 'price.read', true);
  const others = (history.data?.items ?? []).filter(row => row.id !== revision);
  const head = detail.data?.revision;
  const suggested = others.find(row => row.effective && row.revision < (head?.revision ?? 0))?.id ?? head?.previousRevisionId ?? '';
  const from = base || suggested;
  return <Stack gap={1.5} minWidth={0}>
    <Pending loading={detail.isPending} error={detail.error} retry={() => void detail.refetch()}/>
    {head && content && <>
      <RecordFacts fields={[['Phiên bản', <Stack key="v" direction="row" gap={1} flexWrap="wrap"><span>{head.revision}</span>{head.effective && <StatusIndicator tone="success">Đang áp dụng</StatusIndicator>}</Stack>],
        ['Trạng thái', <Status key="state" value={head.state}/>], ['Số hồ sơ', head.sourceNumber], ['Người lập', head.author], ['Thời gian lập', at(head.recordedAt)],
        ['Người duyệt', [...new Set(detail.data!.rounds.flatMap(round => round.steps.filter(step => step.outcome === 'approved').map(step => step.name)).filter(Boolean))].join(', ') || null]]}/>
      {head.changeReason && <Alert severity="info" icon={false}><strong>Nội dung điều chỉnh:</strong> {head.changeReason}</Alert>}
      <Stack direction="row" alignItems="center" gap={1} flexWrap="wrap">
        <Tabs value={tab} onChange={(_, value: string) => setTab(value)} variant="scrollable" aria-label="Hồ sơ định mức"><Tab value="lines" label="Vật tư"/>
          {from && <Tab value="compare" label="So sánh thay đổi"/>}<Tab value="rounds" label="Lịch sử ký"/></Tabs>
        {permits(project, 'report.export', true) && <Box sx={{ ml: 'auto' }}><ExportButton path={root + revision + '/workbook'} name={'Dinh muc ' + project.code + ' v' + head.revision + '.xlsx'}>Xuất Excel</ExportButton></Box>}
      </Stack>
      {tab === 'lines' && <NormView project={project.id} content={content} usage={usage.data} price={price} dense={embedded !== 'approval'}/>}
      {tab === 'compare' && <><Pick label="So với phiên bản" value={from} set={value => setBase(value)}
        choices={others.length ? others.map(row => choice(row.id, versionName(row) + (row.effective ? ' · đang áp dụng' : ''))) : [choice(from, 'Phiên bản trước')]}/>
        <NormCompare key={from} project={project.id} from={from} to={revision} price={price}/></>}
      {tab === 'rounds' && <NormRounds detail={detail.data!} project={project.id}/>}
    </>}
  </Stack>;
}

/** Takes a submitted norm back while nobody has signed. The withdrawn revision stays in the history. */
export function NormWithdraw({ project, detail, done }: { project: string; detail: NormDetailData; done?: (result: Outcome) => void }) {
  const [reason, setReason] = useState('');
  const { withdraw, id } = detail.revision;
  return withdraw && <CommandForm label="Thu hồi để sửa" inline disabled={!reason.trim()} onDone={done}
    request={() => ({ path: '/projects/' + project + '/norms/' + id + '/withdraw', body: { revisionId: id, ...withdraw, reason } })}>
    <TextField size="small" required label="Lý do thu hồi định mức" value={reason} onChange={event => setReason(event.target.value)} slotProps={{ htmlInput: { maxLength: 1200 } }}/>
  </CommandForm>;
}

export const normPageLink = (project: string, revision?: string) => procLink('/procurement/projects' + query({ project, view: 'norm', revision }), 'Mở trang định mức');
