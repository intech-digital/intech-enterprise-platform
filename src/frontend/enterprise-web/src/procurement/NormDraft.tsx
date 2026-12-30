import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { Alert, Box, Button, Dialog, DialogActions, DialogContent, DialogTitle, Divider, ListItemText, Menu, MenuItem, Stack, Tab, Tabs, TextField, Typography } from '@mui/material';
import { useIsMutating } from '@tanstack/react-query';
import { useBlocker } from 'react-router-dom';
import { download, permits, useProcurement, type Outcome, type Project } from './api';
import { number, Pending, Pick, RecordFacts, Section, Status, choice } from './shared';
import { ConfirmDialog, EmptyState, useToast } from '../ui';
import { Participant, useParticipants } from './forms';
import { NormGrid, normColumns, type CodeMark, type NormColumn, type NormGridEditor } from './NormGrid';
import { at, attention, attentions, lineSummary, NormCompare, NormView, NormWithdraw, useNormHistory } from './NormView';
import { BulkDialog, GroupDialog, MaterialDialog, MoveDialog, ReplaceDialog, useNormCommand } from './NormDialogs';
import { MaterialSuggest, type CatalogMaterial } from './NormSuggest';
import { CodeDialog, NormCheck } from './NormCheck';
import { NormImport } from './NormImport';
import { Bar, Gap, NormTree, NormWorkspace, ToolButton, useNormTable, useTreePanel } from './NormWorkspace';
import { arrange, canAddInside, columnOf, descendants, describeIssue, detailContent, dissolveGroup, emptyNormLine, fixLabel, groupCodes, groupPaths, isNewCode, isOtherUnit, issuesByLine, mustFix, matcher, moveGroup, moveLines, readQuantity, renumber, stepGroup, stepLine,
  unclassified, unitKey, withMaterial, type NormContent, type NormDetailData, type NormGroup, type NormIssue, type NormLine, type NormRow } from './normModel';

interface Draft extends NormContent {
  id: string; version: number; baseRevisionId: string | null; sourceNumber: string | null; changeReason: string | null; updatedAt: string; editor: string | null;
  outdated: boolean; effectiveRevisionId: string | null; canPrice: boolean; showPrice: boolean; /** Lines linked just now, because their code was approved after the last save. */ linked: number;
  /** Lines whose code the next save takes from the company library. */ library: string[]; issues: NormIssue[];
  /** Lines with purchases. Their code changes by splitting the line only. */ used: string[]; /** Number of the submitted version that still waits for approval. */ pending: number | null; /** Who signed or was asked to sign the latest version. */ signers: (string | null)[];
}
const lineLimit = 3000;
const limits: Record<string, number> = { number: 40, description: 2000, specification: 400, brand: 160, origin: 160, category: 160, unit: 160, note: 1200 };

/** New value of one cell, or the reason it is refused. */
export function editCell(line: NormLine, column: string, typed: string): NormLine | string {
  const text = typed.replace(/\s+/g, ' ').trim();
  if (column === 'contract' || column === 'quantity' || column === 'price') {
    const measured = column === 'price' ? null : /^([\d.,]+)\s*([^\d\s.,].*)$/.exec(text);
    // "80 m2" is a number only when the line is measured in m2, as in the Excel import.
    const amount = measured && unitKey(measured[2]) === unitKey(line.unit) ? readQuantity(measured[1]) : readQuantity(text);
    if (!amount) return 'Nhập số không âm' + (column === 'price' ? '.' : ', hoặc chữ như Lot.');
    if (column === 'price') return amount.text ? 'Nhập đơn giá là số không âm.' : { ...line, price: amount.value, amount: null };
    const words = measured && amount.value != null ? text : amount.text;
    if (words && words.length > 160) return 'Tối đa 160 ký tự.';
    return column === 'contract' ? { ...line, contractQuantity: amount.value, contractText: words } : { ...line, quantity: amount.value, quantityText: words, amount: null };
  }
  if (column === 'code') return text.length > 160 ? 'Tối đa 160 ký tự.' : text.toUpperCase() === line.code.toUpperCase() ? line : { ...line, code: text, materialId: null, price: null, amount: null };
  if (!(column in limits)) return 'Không sửa được ô này.';
  if (text.length > limits[column]) return 'Tối đa ' + number(limits[column]) + ' ký tự.';
  // A code belongs to one unit, so another unit means that the code is looked up again.
  if (column === 'unit' && line.materialId && unitKey(text) !== unitKey(line.unit)) return { ...line, unit: text || null, materialId: null, price: null, amount: null };
  return { ...line, [column]: text || null };
}
/** A tab-separated block from a spreadsheet, written from one cell to the right and down. Missing rows are added to the same group. */
export function pasteCells(content: NormContent, visible: NormLine[], columns: NormColumn[], from: NormLine, column: string, cells: string[][], locked: (line: NormLine) => boolean) {
  const first = columns.findIndex(item => item.id === column);
  const start = visible.findIndex(line => line.key === from.key);
  const next = new Map<string, NormLine>();
  const added: NormLine[] = [];
  let skipped = 0;
  cells.forEach((row, offset) => {
    const present = visible[start + offset];
    let line = present ?? emptyNormLine(from.group);
    row.forEach((value, index) => {
      const target = columns[first + index];
      if (!target) { skipped++; return; }
      if (target.id === 'code') {
        const code = value.trim();
        if (code.toUpperCase() === line.code.toUpperCase()) return;
        if (locked(line) || code.length > 160) { skipped++; return; }
        line = { ...line, code, materialId: null, price: null, amount: null };
        return;
      }
      const result = target.edit?.(line) === undefined || target.id === 'unit' && locked(line) && unitKey(value) !== unitKey(line.unit) ? 'locked' : editCell(line, target.id, value);
      if (typeof result === 'string') { if (value.trim()) skipped++; } else line = result;
    });
    if (present) next.set(line.key, line); else added.push(line);
  });
  const lines = content.lines.map(line => next.get(line.key) ?? line);
  const last = visible.at(-1);
  const index = last ? lines.findIndex(line => line.key === last.key) + 1 : lines.length;
  return { content: { ...content, lines: [...lines.slice(0, index), ...added, ...lines.slice(index)] }, skipped };
}

/** The one working copy of a project's norm. Without a draft it says why, and starts one from the revision in force. */
export function NormDraftEditor({ project, submitted }: { project: Project; submitted: (revision: string) => void }) {
  const root = '/projects/' + project.id;
  const data = useProcurement<{ draft: Draft | null }>(root + '/norm-draft');
  const readable = permits(project, 'norm.read', true);
  const history = useNormHistory(readable && data.data?.draft === null ? project.id : null);
  const latest = history.data?.items[0];
  const waiting = latest && ['pending', 'pricing'].includes(latest.state);
  const detail = useProcurement<NormDetailData>(waiting ? root + '/norms/' + latest.id : null);
  const submittedContent = useMemo(() => detail.data && detailContent(detail.data), [detail.data]);
  // Requests for more quantity or for prices are decided first. A norm itself can be corrected while it waits.
  const editable = latest?.state === 'pending' && detail.data?.rounds.some(round => round.workflow === 'norm' && !round.closedAt);
  const open = useNormCommand();
  const [importing, showImport] = useState(false);
  if (!data.data) return <Pending loading={data.isPending} error={data.error} retry={() => void data.refetch()}/>;
  if (data.data.draft) return <DraftBody key={data.data.draft.id} project={project} draft={data.data.draft} submitted={submitted}/>;
  return <Section title="Lập định mức">
    <Pending loading={readable && history.isPending} error={history.error}/>
    {waiting ? <><Pending loading={detail.isPending} error={detail.error} retry={() => void detail.refetch()}/>
      {detail.data && <Alert severity="info" action={editable && <Button variant="contained" size="small" loading={open.isPending} onClick={() => open.mutate({ path: root + '/norm-draft', body: {} })}>Chỉnh sửa</Button>}>
        Phiên bản {latest.revision} đang {latest.state === 'pricing' ? 'chờ áp giá' : 'chờ duyệt'}. {editable ? 'Bạn vẫn xem và chỉnh sửa được. Người ký thấy nội dung đã trình cho đến khi bạn trình lại.' : 'Khi có kết quả, hoặc sau khi thu hồi, bạn mới lập được bản điều chỉnh.'}</Alert>}
      <Pending error={open.error}/>
      {detail.data && <NormWithdraw project={project.id} detail={detail.data}/>}
      {submittedContent && <NormView key={latest.id} project={project.id} content={submittedContent} price={permits(project, 'price.read', true)}/>}</> : (!readable || history.isSuccess) && <>
      <EmptyState title={latest ? 'Chưa có bản nháp nào đang soạn.' : 'Dự án chưa có định mức.'} action={<Stack direction="row" gap={1} flexWrap="wrap" justifyContent="center">
        <Button variant="contained" loading={open.isPending} onClick={() => open.mutate({ path: root + '/norm-draft', body: {} })}>{latest ? 'Lập bản điều chỉnh từ phiên bản ' + latest.revision : 'Tạo bản nháp mới'}</Button>
        <Button variant="outlined" onClick={() => showImport(true)}>Nhập Excel</Button></Stack>}>
        {latest ? latest.state === 'rejected' || latest.state === 'closed' ? 'Bản gần nhất đã được trả về hoặc thu hồi. Bản nháp lấy lại nội dung của bản đó để sửa.'
          : 'Bản nháp lấy nội dung hiện có. Phiên bản đang áp dụng giữ nguyên hiệu lực cho đến khi bản mới được duyệt.' : 'Lập từng hạng mục, hoặc nhập từ file Excel danh mục phê duyệt vật tư (sheet DMVT).'}</EmptyState>
      <Pending error={open.error}/></>}
    {importing && <NormImport project={project} price={permits(project, 'price.read', true)} close={() => showImport(false)} done={() => showImport(false)}/>}
  </Section>;
}

type Panel = { kind: 'material'; line?: NormLine; typed?: string; group?: string | null } | { kind: 'group'; group?: NormGroup; parent?: string | null } | { kind: 'bulk' } | { kind: 'record' } | { kind: 'move'; group?: NormGroup; keys?: ReadonlySet<string> }
  | { kind: 'replace'; line: NormLine } | { kind: 'import' } | { kind: 'codes'; then?: 'submit' } | { kind: 'submit' } | { kind: 'discard' } | { kind: 'rebase' } | { kind: 'remove'; keys: ReadonlySet<string> };

function DraftBody({ project, draft, submitted }: { project: Project; draft: Draft; submitted: (revision: string) => void }) {
  const root = '/projects/' + project.id;
  const toast = useToast();
  const send = useNormCommand();
  const saving = useIsMutating({ mutationKey: ['procurement', 'command'] }) > 0;
  const [loaded, setLoaded] = useState(draft);
  const [content, setContent] = useState<NormContent>(() => ({ groups: draft.groups, lines: draft.lines }));
  const [source, setSource] = useState(draft.sourceNumber ?? '');
  const [reason, setReason] = useState(draft.changeReason ?? '');
  const [past, setPast] = useState<NormContent[]>([]);
  const [selected, setSelected] = useState<ReadonlySet<string>>(new Set());
  const [panel, setPanel] = useState<Panel>();
  const [menu, setMenu] = useState<{ row: NormRow; place: { left: number; top: number } }>();
  const [more, setMore] = useState<HTMLElement>();
  const [tab, setTab] = useState('content');
  const [chosenScope, setScope] = useState('');
  const [full, setFull] = useState(false);
  const leaveFull = useCallback(() => setFull(false), []);
  const dragged = useRef('');
  const tree = useTreePanel();
  const [search, setSearch] = useState('');
  const [only, setOnly] = useState('');
  const [target, setTarget] = useState<{ key: string; column: string }>();
  const [accepted, accept] = useState(-1);
  const leaving = useRef(false);
  const dirty = content.lines !== loaded.lines || content.groups !== loaded.groups || source !== (loaded.sourceNumber ?? '') || reason !== (loaded.changeReason ?? '');
  function load(next: Draft) {
    accept(-1);
    setLoaded(next);
    setContent({ groups: next.groups, lines: next.lines });
    setSource(next.sourceNumber ?? '');
    setReason(next.changeReason ?? '');
    setPast([]);
    setSelected(current => new Set(next.lines.filter(line => current.has(line.key)).map(line => line.key)));
  }
  const conflict = draft !== loaded && draft.version !== loaded.version && dirty;
  // Fresh data replaces the screen only when nothing typed here would be lost, or when it is the answer to our own save.
  if (draft !== loaded && (!dirty || draft.version === accepted)) load(draft);

  const blocker = useBlocker(({ currentLocation, nextLocation }) => !leaving.current && dirty && (currentLocation.pathname !== nextLocation.pathname || currentLocation.search !== nextLocation.search));
  useEffect(() => {
    if (!dirty) return;
    const warn = (event: BeforeUnloadEvent) => event.preventDefault();
    window.addEventListener('beforeunload', warn);
    return () => window.removeEventListener('beforeunload', warn);
  }, [dirty]);

  const base = useProcurement<NormDetailData>(permits(project, 'norm.read', true) && loaded.effectiveRevisionId ? root + '/norms/' + loaded.effectiveRevisionId : null);
  const approved = useMemo(() => new Map(base.data ? detailContent(base.data).lines.map(line => [line.key, line]) : []), [base.data]);
  const stored = useMemo(() => new Map(loaded.lines.map(line => [line.key, line])), [loaded]);
  const issues = useMemo(() => issuesByLine(loaded.issues), [loaded]);
  const library = useMemo(() => new Set(loaded.library), [loaded]);
  const used = useMemo(() => new Set(loaded.used), [loaded]);
  /** Lines whose code was entered as a new one, with that code. The next save creates it unless the code was changed again. */
  const [declared, declare] = useState<ReadonlyMap<string, string>>(new Map());
  const settle = useRef<(keys: string[], issue: NormIssue) => void>(() => undefined);
  const paths = useMemo(() => groupPaths(content.groups), [content.groups]);
  // Problems belong to the stored content. A line edited since then is checked again by the next save.
  const problems = useCallback((line: NormLine) => stored.get(line.key) === line ? issues.get(line.key) : undefined, [stored, issues]);
  const columns = useMemo<NormColumn[]>(() => {
    const mark = (line: NormLine): CodeMark | undefined => {
      if (line.materialId) return undefined;
      if (stored.get(line.key) === line && library.has(line.key)) return { tone: 'info', label: 'Có trong thư viện công ty, tự đưa vào danh mục dự án khi lưu' };
      if (declared.get(line.key) === line.code) return { tone: 'info', label: 'Mã mới, tạo khi lưu nháp' };
      const problem = problems(line)?.find(issue => columnOf(issue.code) === 'code' && issue.severity === 'error');
      return { tone: problem && mustFix(problem) ? 'danger' : 'warning', label: problem ? describeIssue(problem) : 'Kiểm tra mã khi lưu' };
    };
    return [...normColumns({ price: loaded.showPrice, mark }).map(column => column.id === 'price' && !loaded.canPrice ? { ...column, edit: undefined } : column),
      { id: 'check', label: 'Kiểm tra', width: 330, views: ['check'], text: line => stored.get(line.key) === line ? issues.get(line.key)?.map(describeIssue).join('; ') ?? null : 'Kiểm tra khi lưu',
        render: line => {
          if (stored.get(line.key) !== line) return <Box component="span" sx={{ color: 'text.secondary' }}>Kiểm tra khi lưu</Box>;
          const found = issues.get(line.key);
          if (!found) return <Box component="span" sx={{ color: 'success.main' }}>Đạt</Box>;
          const worst = found.find(issue => issue.severity === 'error') ?? found[0];
          const fix = worst.severity === 'error' && fixLabel(worst);
          return <Box component="span" title={found.map(describeIssue).join('\n')} sx={{ display: 'flex', alignItems: 'center', gap: .75, color: mustFix(worst) ? 'error.main' : isNewCode(worst) ? 'warning.main' : 'text.secondary', fontWeight: worst.severity === 'error' ? 600 : 400 }}>
            <Box component="span" sx={{ flex: '1 1 auto', minWidth: 0, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{describeIssue(worst)}{found.length > 1 && ' (+' + (found.length - 1) + ')'}</Box>
            {fix && <Button size="small" variant="outlined" tabIndex={-1} aria-label={fix + ' · ' + (line.code || 'dòng chưa có mã')} onClick={event => { event.stopPropagation(); settle.current([line.key], worst); }} onDoubleClick={event => event.stopPropagation()}
              sx={{ flex: 'none', minHeight: 24, minWidth: 0, px: 1, py: 0, fontSize: 12.5, whiteSpace: 'nowrap' }}>{fix}</Button>}</Box>;
        } }];
  }, [loaded.showPrice, loaded.canPrice, stored, issues, library, problems, declared]);
  const table = useNormTable('norm-draft', columns, loaded.showPrice ? ['basic', 'technical', 'cost', 'check'] : ['basic', 'technical', 'check']);
  const shown = table.shown;
  // The chosen work item may have been removed by an undo or by another person.
  const scope = chosenScope && (chosenScope === unclassified ? content.lines.some(line => !line.group) : content.groups.some(group => group.key === chosenScope)) ? chosenScope : '';
  const inScope = useMemo(() => scope && scope !== unclassified ? descendants(content.groups, scope) : undefined, [content.groups, scope]);
  const found = useMemo(() => matcher(search, paths), [search, paths]);
  const shows = useMemo(() => {
    if (!found && !only) return undefined;
    const special = only === 'new' || only === 'error' || only === 'warning' ? (line: NormLine) => Boolean(issues.get(line.key)?.some(only === 'new' ? isNewCode : only === 'error' ? mustFix : issue => issue.severity === 'warning')) : attention(only);
    // A line that is being worked on stays visible although it no longer matches after the edit.
    return (line: NormLine) => (!found || found(line)) && special(line) || stored.get(line.key) !== line;
  }, [found, only, issues, stored]);
  const rows = useMemo(() => arrange(content, shows ? new Set() : table.collapsed, shows, scope || undefined), [content, shows, table.collapsed, scope]);
  const matching = shows ? content.lines.filter(line => shows(line) && (!scope || (scope === unclassified ? !line.group : inScope!.has(line.group ?? '')))).length : undefined;
  const errors = loaded.issues.filter(mustFix).length;
  const warnings = loaded.issues.filter(issue => issue.severity !== 'error').length;
  const wrongLines = useMemo(() => loaded.lines.filter(line => issues.get(line.key)?.some(mustFix)).length, [loaded, issues]);
  const newLines = useMemo(() => loaded.lines.filter(line => issues.get(line.key)?.some(isNewCode)).length, [loaded, issues]);
  const newCodes = useMemo(() => groupCodes(loaded.lines, issues).filter(item => item.state === 'missing' || item.state === 'pending').length, [loaded, issues]);

  const apply = (next: NormContent) => { if (next === content) return; setPast(current => [...current.slice(-49), content]); setContent(next); };
  const undo = () => { const previous = past.at(-1); if (!previous) return; setPast(past.slice(0, -1)); setContent(previous); };
  const replaceLine = (line: NormLine) => apply({ ...content, lines: content.lines.map(item => item.key === line.key ? line : item) });
  const locked = (line: NormLine) => used.has(line.key) && Boolean(line.materialId);

  async function save(): Promise<number | undefined> {
    if (!dirty) return loaded.version;
    try {
      const outcome = await send.mutateAsync({ path: root + '/norm-draft', method: 'PUT', body: { expectedVersion: loaded.version, sourceNumber: source.trim() || null, changeReason: reason.trim() || null,
        groups: content.groups, lines: content.lines.map(line => ({ ...line, amount: undefined, legacyCode: undefined })), newCodes: content.lines.filter(line => !line.materialId && declared.get(line.key) === line.code).map(line => line.key) } });
      declare(new Map());
      accept(outcome.version ?? -1);
      return outcome.version ?? undefined;
    } catch { return undefined; }
  }
  /** These steps work on the stored draft, so unsaved edits are stored first. */
  async function openSaved(next: Panel) { if (await save() !== undefined) setPanel(next); }
  /** Creates the codes of these lines. Other lines with the same code and unit are linked with them. */
  async function createCodes(keys: string[]) {
    const version = await save();
    if (version !== undefined) await run('/norm-draft/codes', { expectedVersion: version, keys }, 'Đã tạo mã. Các dòng cùng mã và ĐVT đã được liên kết.');
  }
  async function run(path: string, body: object, message: string) {
    try { const outcome = await send.mutateAsync({ path: root + path, body }); accept(outcome.version ?? -1); toast(message); return outcome; } catch { return undefined; }
  }
  // Codes approved since the last save are already linked on screen; say so once per version.
  const told = useRef(-1);
  useEffect(() => {
    if (!loaded.linked || told.current === loaded.version) return;
    told.current = loaded.version;
    toast(number(loaded.linked) + ' dòng vừa được liên kết với mã có trong danh mục.');
  }, [loaded, toast]);
  const keyboard = useRef<(event: KeyboardEvent) => void>(() => undefined);
  useEffect(() => {
    keyboard.current = event => {
      if (event.key === 'F8' && !panel && tab === 'content') { event.preventDefault(); nextError(event.shiftKey ? -1 : 1); return; }
      if (!(event.ctrlKey || event.metaKey) || event.altKey || panel || saving) return;
      if (event.key.toLowerCase() === 's') { event.preventDefault(); if (document.activeElement?.closest('td input.cell')) toast('Bấm Enter để xong ô đang nhập rồi lưu.', 'info'); else void save(); }
      else if (event.key.toLowerCase() === 'z' && !event.shiftKey && !(event.target instanceof Element && event.target.closest('input,textarea'))) { event.preventDefault(); undo(); }
    };
  });
  useEffect(() => { const listen = (event: KeyboardEvent) => keyboard.current(event); window.addEventListener('keydown', listen); return () => window.removeEventListener('keydown', listen); }, []);

  function show(key: string, column = 'code') {
    setTab('content'); setSearch(''); setOnly(''); setScope(''); table.setCollapsed(new Set());
    setTarget({ key, column });
  }
  function resolve(keys: string[], issue: NormIssue) {
    const first = content.lines.find(line => line.key === keys[0]);
    if (!first || saving) return;
    if (isNewCode(issue)) { void createCodes([first.key]); return; }
    if (isOtherUnit(issue) && issue.value && !issue.value.includes(',')) {
      const own = new Set(keys);
      apply({ ...content, lines: content.lines.map(line => { const next = own.has(line.key) && !locked(line) ? editCell(line, 'unit', issue.value!) : line; return typeof next === 'string' ? line : next; }) });
      toast('Đã đổi ĐVT của ' + number(keys.length) + ' dòng sang ' + issue.value + '. Lưu nháp để liên kết mã.', 'info');
      return;
    }
    if (issue.code === 'missing_code' || issue.code === 'ambiguous_material') { setTab('content'); recode(first); return; }
    show(first.key, 'unit');
  }
  useEffect(() => { settle.current = resolve; });
  /** Goes from error to error in reading order, starting after the last one shown. */
  const lastError = useRef('');
  function nextError(step: 1 | -1) {
    const wrong = arrange(content, new Set()).flatMap(row => row.kind === 'line' && problems(row.line)?.some(mustFix) ? [row.line] : []);
    if (!wrong.length) { toast(newCodes ? 'Chỉ còn mã mới. Bấm Tạo ' + number(newCodes) + ' mã.' : dirty ? 'Lưu nháp để kiểm tra lại các dòng vừa sửa.' : 'Không còn dòng nào cần sửa.', 'info'); return; }
    const from = wrong.findIndex(line => line.key === lastError.current);
    const line = wrong[(from < 0 ? step > 0 ? 0 : wrong.length - 1 : from + step + wrong.length) % wrong.length];
    lastError.current = line.key;
    show(line.key, columnOf(problems(line)!.find(mustFix)!.code));
  }
  // While the window for adding stays open, the table must not take the focus.
  const lastAdded = useRef('');
  function addMaterials(materials: { material: CatalogMaterial; quantity: string }[], group: string | null) {
    if (content.lines.length + materials.length > lineLimit) { toast('Định mức tối đa ' + number(lineLimit) + ' dòng.', 'error'); return false; }
    const added = materials.map(({ material, quantity }) => { const amount = readQuantity(quantity);
      return { ...emptyNormLine(group), materialId: material.id, code: material.code, unit: material.unit, description: material.name, quantity: amount?.value ?? null, quantityText: amount?.text ?? null }; });
    insert(added, group, undefined, true);
    lastAdded.current = added.at(-1)?.key ?? '';
    return true;
  }
  function insert(added: NormLine[], group: string | null, after?: string, quiet?: boolean) {
    const lines = content.lines;
    let index = after ? lines.findIndex(line => line.key === after) + 1 : 0;
    if (!index) index = lines.reduce((last, line, position) => line.group === group ? position + 1 : last, 0) || lines.length;
    apply({ ...content, lines: [...lines.slice(0, index), ...added, ...lines.slice(index)] });
    if (added[0]) { setSearch(''); setOnly(''); if (scope && !(scope === unclassified ? !group : inScope!.has(group ?? ''))) setScope(''); if (!quiet) setTarget({ key: added[0].key, column: added[0].materialId ? 'quantity' : 'code' }); }
  }
  function pickMaterial(line: NormLine, material: CatalogMaterial, keepText?: boolean) {
    const next = withMaterial(line, material, keepText);
    if (next === line) return;
    replaceLine(next);
    setTarget({ key: line.key, column: next.unit ? 'quantity' : 'unit' });
    if (line.code) toast('Đã đổi mã ' + line.code + ' thành ' + next.code + '. Hoàn tác bằng Ctrl + Z.');
  }
  function recode(line: NormLine, typed?: string) {
    if (locked(line)) void openSaved({ kind: 'replace', line });
    else setPanel({ kind: 'material', line, typed });
  }
  /** The code of a line with purchases changes by splitting it. Every other code is typed in the cell, with suggestions. */
  function openCode(line: NormLine, column: string) {
    if (column !== 'code' || !locked(line)) return false;
    recode(line);
    return true;
  }
  /** Copies stand directly below their originals. */
  function duplicate(keys: ReadonlySet<string>) {
    if (content.lines.length + keys.size > lineLimit) { toast('Định mức tối đa ' + number(lineLimit) + ' dòng.', 'error'); return; }
    apply({ ...content, lines: content.lines.flatMap(line => keys.has(line.key) ? [line, { ...line, key: crypto.randomUUID(), sourceRow: null, amount: null }] : [line]) });
    toast('Đã nhân bản ' + number(keys.size) + ' dòng.');
  }
  function editSelected(column: string, value: string) {
    let refused: string | undefined;
    const lines = content.lines.map(line => {
      if (!selected.has(line.key) || column === 'unit' && locked(line)) return line;
      const next = editCell(line, column, value);
      if (typeof next === 'string') { refused = next; return line; }
      return next;
    });
    if (refused) return refused;
    apply({ ...content, lines });
    setPanel(undefined);
    return undefined;
  }
  const editor: NormGridEditor = {
    selected, dragged, disabled: saving, select: (keys, on) => setSelected(current => { const next = new Set(current); for (const key of keys) if (on) next.add(key); else next.delete(key); return next; }),
    refuse: (message: string) => toast(message, 'error'),
    change: (line: NormLine, column: string, value: string) => { if (locked(line) && (column === 'code' && value.trim().toUpperCase() !== line.code.toUpperCase() || column === 'unit' && unitKey(value) !== unitKey(line.unit))) return 'Dòng đã có đề xuất mua hàng. Bấm Đổi mã để giữ phần đã mua ở mã cũ.'; const next = editCell(line, column, value); if (typeof next === 'string') return next; replaceLine(next); return undefined; },
    open: openCode, recode: line => recode(line), remove: line => setPanel({ kind: 'remove', keys: new Set([line.key]) }),
    suggests: (line, column) => (column === 'code' || column === 'description' && !line.materialId) && !locked(line),
    suggest: (line, column, { changed, ...props }) => (changed || !line.materialId) && <MaterialSuggest {...props} project={project.id} exact={column === 'code'}
      pick={material => { props.done(); pickMaterial(line, material); }} more={() => { props.done(); recode(line, props.text); }}/>,
    paste: (line: NormLine, column: string, cells: string[][]) => {
      const visible = rows.flatMap(row => row.kind === 'line' && row.line.group === line.group ? [row.line] : []);
      const result = pasteCells(content, visible, shown, line, column, cells, locked);
      if (result.content.lines.length > lineLimit) { toast('Định mức tối đa ' + number(lineLimit) + ' dòng.', 'error'); return; }
      apply(result.content);
      toast(result.skipped ? 'Đã dán. ' + number(result.skipped) + ' ô không đúng kiểu hoặc không được sửa trực tiếp nên giữ nguyên.' : 'Đã dán ' + number(cells.length) + ' dòng.', result.skipped ? 'info' : 'success');
    },
    step: (row: NormRow, step: -1 | 1) => apply(row.kind === 'line' ? stepLine(content, row.line.key, step, shows) : row.group ? stepGroup(content, row.group.key, step) : content),
    drop: (dragged: string, row: NormRow, place: 'before' | 'after' | 'inside') => {
      if (content.groups.some(group => group.key === dragged)) {
        if (row.kind === 'line' || !row.group) return;
        const next = place === 'before' ? moveGroup(content, dragged, row.group.parent, row.group.key) : moveGroup(content, dragged, row.group.key);
        if (next === content) toast('Không chuyển được nhóm vào vị trí này.', 'info'); else apply(next);
        return;
      }
      const keys = selected.has(dragged) ? selected : new Set([dragged]);
      if (row.kind === 'group') { apply(moveLines(content, keys, row.group?.key ?? null)); return; }
      if (keys.has(row.key)) return;
      const siblings = content.lines.filter(line => line.group === row.line.group && !keys.has(line.key));
      apply(moveLines(content, keys, row.line.group, place === 'before' ? row.key : siblings[siblings.findIndex(line => line.key === row.key) + 1]?.key));
    },
    menu: (row, place) => setMenu({ row, place }),
    rename: (row: NormRow) => { if (row.kind === 'group' && row.group) setPanel({ kind: 'group', group: row.group }); },
  };
  const tone = (line: NormLine) => {
    if (!approved.size) return undefined;
    const old = approved.get(line.key);
    if (!old) return 'Dòng mới so với bản đang áp dụng';
    return old.materialId !== line.materialId || old.quantity !== line.quantity || old.quantityText !== line.quantityText || old.contractQuantity !== line.contractQuantity || old.contractText !== line.contractText
      || old.price !== line.price || old.group !== line.group ? 'Khác bản đang áp dụng' : undefined;
  };
  const act = (action: () => void) => () => { setMenu(undefined); action(); };
  const row = menu?.row;
  const picking = panel?.kind === 'material' ? panel : undefined;
  const into = scope && scope !== unclassified ? scope : null;
  const chosen = selected.size ? content.lines.filter(line => selected.has(line.key)) : [];
  const chosenUnits = new Set(chosen.map(line => unitKey(line.unit)));
  const chosenTotal = chosen.length > 1 && chosenUnits.size === 1 ? chosen.reduce((total, line) => total + (line.quantity ?? 0), 0) : undefined;
  const allKeys = [unclassified, ...content.groups.map(group => group.key)];
  const reasonNeeded = Boolean(loaded.effectiveRevisionId);
  const fromMore = (action: () => void) => () => { setMore(undefined); action(); };
  const item = (key: string, text: string, action: () => void, hint?: string, danger?: boolean, disabled?: boolean) => <MenuItem key={key} dense disabled={disabled} onClick={act(action)} sx={{ gap: 3, color: danger ? 'error.main' : undefined }}><ListItemText>{text}</ListItemText>{hint && <Typography variant="caption" color="text.secondary">{hint}</Typography>}</MenuItem>;

  return <>
  <NormWorkspace label={reasonNeeded ? 'Lập bản điều chỉnh định mức' : 'Lập định mức'} full={full} leave={leaveFull}>
    <Stack direction="row" alignItems="center" flexWrap="wrap" columnGap={1} sx={{ pr: 1, borderBottom: 1, borderColor: 'divider', flex: 'none' }}>
      <Tabs value={tab} onChange={(_, value: string) => { if (value === 'compare') void save().then(version => { if (version !== undefined) setTab(value); }); else setTab(value); }} aria-label="Bản nháp định mức" variant="scrollable" sx={{ minHeight: 40, minWidth: 0, '& .MuiTab-root': { minHeight: 40, py: .5 } }}>
        <Tab value="content" label={'Vật tư (' + number(content.lines.length) + ')'}/><Tab value="issues" label={'Kiểm tra (' + (newCodes ? number(newCodes) + ' mã mới, ' : '') + number(errors) + ' lỗi, ' + number(warnings) + ' lưu ý)'}/>
        {loaded.effectiveRevisionId && <Tab value="compare" label="Thay đổi" title="Thay đổi so với bản áp dụng"/>}
      </Tabs><Gap/>
      {tab === 'content' && <>{table.switcher}{table.tools}</>}
      <Button size="small" color={reasonNeeded && !reason.trim() ? 'warning' : 'primary'} title={reasonNeeded && !reason.trim() ? 'Chưa ghi nội dung điều chỉnh' : undefined} onClick={() => setPanel({ kind: 'record' })}>Hồ sơ{reasonNeeded && !reason.trim() && ' (thiếu nội dung)'}</Button>
      <ToolButton label={full ? 'Thoát toàn màn hình' : 'Toàn màn hình'} path={full ? 'M9 4v5H4M15 4v5h5M9 20v-5H4M15 20v-5h5' : 'M4 9V4h5M20 9V4h-5M4 15v5h5M20 15v5h-5'} pressed={full} onClick={() => setFull(!full)}/>
    </Stack>
    {conflict && !saving && <Alert severity="error" sx={{ borderRadius: 0 }} action={<Button color="inherit" onClick={() => load(draft)}>Tải bản mới, bỏ phần đang sửa</Button>}>{draft.editor ?? 'Người khác'} vừa lưu bản nháp này. Phần bạn đang sửa chưa thể lưu đè.</Alert>}
    {loaded.outdated && <Alert severity="warning" sx={{ borderRadius: 0 }} action={<Button color="inherit" onClick={() => void openSaved({ kind: 'rebase' })}>Cập nhật bản nháp</Button>}>Đã có phiên bản định mức mới hơn bản mà nháp này dựa vào. Cập nhật trước khi trình duyệt.</Alert>}
    {loaded.pending !== null && <Alert severity="info" sx={{ borderRadius: 0, py: 0 }}>Phiên bản {loaded.pending} vẫn đang chờ duyệt theo nội dung đã trình. Khi bạn trình duyệt bản này, phiên bản {loaded.pending} được thay và người ký duyệt lại từ đầu.</Alert>}
    {tab === 'content' && <>
      <Bar>{selected.size > 0 ? <Stack direction="row" role="toolbar" aria-label="Thao tác với dòng đã chọn" alignItems="center" flexWrap="wrap" columnGap={.5} sx={{ px: 1, borderRadius: 1, bgcolor: 'primary.light', minHeight: 34 }}><Typography variant="body2" fontWeight={700} role="status" sx={{ mr: .5 }}>Đã chọn {number(selected.size)} dòng</Typography>
        {chosenTotal !== undefined && <Typography variant="body2" color="text.secondary">Tổng KL BVTC được duyệt {number(chosenTotal)} {chosen[0].unit}</Typography>}
        <Button size="small" disabled={saving} onClick={() => setPanel({ kind: 'bulk' })}>Sửa hàng loạt</Button><Button size="small" disabled={saving} onClick={() => setPanel({ kind: 'move', keys: selected })}>Chuyển nhóm</Button>
        <Button size="small" disabled={saving} onClick={() => duplicate(selected)}>Nhân bản</Button><Button size="small" color="error" disabled={saving} onClick={() => setPanel({ kind: 'remove', keys: selected })}>Xóa dòng</Button>
        <Button size="small" color="inherit" onClick={() => setSelected(new Set())}>Bỏ chọn</Button></Stack>
        : <Stack direction="row" role="toolbar" aria-label="Soạn định mức" alignItems="center" flexWrap="wrap" gap={1}>{tree.button}
          <Button size="small" variant="contained" disabled={saving} onClick={() => setPanel({ kind: 'material', group: into })}>Thêm vật tư</Button>
          <Button size="small" variant="outlined" disabled={saving} onClick={() => setPanel({ kind: 'group', parent: into })}>Thêm hạng mục</Button>
          <Button size="small" variant="outlined" disabled={saving} onClick={() => void openSaved({ kind: 'import' })}>Nhập Excel</Button>
          {newCodes > 0 && <Button size="small" variant="outlined" color="warning" disabled={saving} title="Tạo ngay, không cần xin duyệt" onClick={() => void openSaved({ kind: 'codes' })}>Tạo {number(newCodes)} mã mới</Button>}
</Stack>}
        <TextField type="search" placeholder="Tìm mã, tên, quy cách, hãng…" value={search} onChange={event => setSearch(event.target.value)} sx={{ flex: '1 1 9rem', maxWidth: 340 }} slotProps={{ htmlInput: { maxLength: 120, 'aria-label': 'Tìm mã, tên, quy cách, hãng, xuất xứ' }, input: { notched: false } }}/>
        <Box sx={{ '& .MuiTextField-root': { minWidth: 160 }, '& .MuiInputLabel-root': { display: 'none' }, '& legend': { display: 'none' }, '& fieldset': { top: 0 } }}><Pick label="Lọc dòng" value={only} set={setOnly} all="Tất cả dòng" choices={[...(newLines ? [choice('new', 'Dòng có mã mới (' + number(newLines) + ')')] : []), choice('error', 'Dòng cần sửa (' + number(wrongLines) + ')'), choice('warning', 'Dòng có lưu ý'), ...attentions.filter(row => row.id !== 'over')]}/></Box>
        {matching !== undefined && <Typography variant="body2" color="text.secondary" role="status">{number(matching)} dòng <Button size="small" onClick={() => { setSearch(''); setOnly(''); }}>Bỏ lọc</Button></Typography>}
        <Gap/><ToolButton label="Hoàn tác (Ctrl + Z)" path="M9 7 4 12l5 5M4 12h10a6 6 0 0 1 6 6" disabled={saving || !past.length} onClick={undo}/>
          <ToolButton label="Thao tác khác với bản nháp" menu path="M5 12h.01M12 12h.01M19 12h.01" onClick={event => setMore(event.currentTarget)}/></Bar>
      <Box sx={{ display: 'flex', flexDirection: { xs: 'column', md: 'row' }, flex: 1, minHeight: 0, minWidth: 0 }}>
        {tree.shown && <NormTree content={content} scope={scope} choose={setScope} editor={editor} wrong={line => Boolean(problems(line)?.some(mustFix))} fresh={line => Boolean(problems(line)?.some(isNewCode))} add={() => setPanel({ kind: 'group', parent: into })}/>}
        {rows.length ? <NormGrid fill title="Nội dung bản nháp" rows={rows} columns={shown} collapsed={table.collapsed} toggle={table.toggle} summary={lineSummary(loaded.showPrice)} editor={editor} tone={tone} widths={table.widths} resize={table.resize}
          flag={line => { const own = problems(line)?.filter(issue => issue.severity === 'error' && columnOf(issue.code) !== 'code'); return own?.length ? new Map(own.map(issue => [columnOf(issue.code), describeIssue(issue)])) : undefined; }}
          target={target} arrived={() => setTarget(undefined)}/>
          : <Box sx={{ flex: 1, display: 'grid', placeItems: 'center' }}><EmptyState title={shows ? 'Không có dòng phù hợp với bộ lọc.' : 'Bản nháp chưa có nội dung.'} action={!shows && <Stack direction="row" gap={1}><Button variant="contained" onClick={() => void openSaved({ kind: 'import' })}>Nhập Excel</Button><Button variant="outlined" onClick={() => setPanel({ kind: 'group', parent: null })}>Thêm hạng mục</Button></Stack>}>{!shows && 'Nhập từ file Danh mục phê duyệt vật tư, hoặc tự lập từng hạng mục.'}</EmptyState></Box>}
      </Box></>}
    {tab === 'issues' && <>{dirty && <Alert severity="info" sx={{ borderRadius: 0 }} action={<Button color="inherit" size="small" disabled={saving || conflict} onClick={() => void save()}>Lưu và kiểm tra lại</Button>}>Kết quả này tính trên bản đã lưu.</Alert>}
      <NormCheck content={{ groups: content.groups, lines: loaded.lines }} issues={loaded.issues} show={show} showCode={code => { setTab('content'); setOnly(''); setScope(''); setSearch(code); }} create={() => void openSaved({ kind: 'codes' })} fix={resolve}/></>}
    {tab === 'compare' && loaded.effectiveRevisionId && <Box sx={{ flex: 1, minHeight: 0, overflow: 'auto', p: 1.5 }}><NormCompare key={loaded.version} project={project.id} from={loaded.effectiveRevisionId} price={loaded.showPrice}/></Box>}
    {panel?.kind !== 'submit' && send.error && <Box sx={{ px: 1.25, py: .75 }}><Pending error={send.error}/></Box>}
    <Stack component="footer" direction="row" alignItems="center" flexWrap={{ xs: 'wrap', md: 'nowrap' }} gap={1} sx={{ px: 1.25, py: .75, borderTop: 1, borderColor: 'divider', bgcolor: 'background.default', flex: 'none' }}>
      <Status value="draft"/><Typography variant="body2" role="status" fontWeight={600} noWrap sx={{ minWidth: 0, flex: '0 1 auto' }} color={dirty ? 'warning.main' : 'text.secondary'}>{saving ? 'Đang lưu…' : dirty ? 'Có thay đổi chưa lưu' : 'Đã lưu ' + at(loaded.updatedAt) + (loaded.editor ? ' · ' + loaded.editor : '')}</Typography>
      {wrongLines > 0 && <Button size="small" color="error" onClick={() => nextError(1)} title="F8: dòng kế tiếp, Shift + F8: dòng trước" sx={{ flex: 'none', whiteSpace: 'nowrap' }}>{number(wrongLines)} dòng cần sửa (F8)</Button>}
      <Typography variant="caption" color="text.secondary" noWrap sx={{ display: { xs: 'none', xl: 'block' }, minWidth: 0, flex: '1 1 0' }}>Enter hoặc gõ để sửa · Ctrl + V dán từ Excel · Shift chọn nhiều · Alt + mũi tên đổi vị trí · Chuột phải để mở thao tác</Typography>
      <Stack direction="row" gap={1} sx={{ flex: 'none', ml: 'auto' }}><Button variant="outlined" disabled={saving || !dirty || conflict} onClick={() => void save().then(version => { if (version !== undefined) toast('Đã lưu bản nháp.'); })}>Lưu nháp</Button>
      <Button variant="contained" disabled={saving || conflict || !content.lines.length} onClick={() => void openSaved({ kind: 'submit' })}>{loaded.pending === null ? 'Trình duyệt' : 'Trình duyệt lại'}</Button></Stack>
    </Stack>
  </NormWorkspace>

    <Menu open={Boolean(more)} anchorEl={more} onClose={() => setMore(undefined)} slotProps={{ list: { dense: true } }}>
      <MenuItem onClick={fromMore(() => table.setCollapsed(new Set(allKeys)))}>Thu gọn mọi nhóm</MenuItem><MenuItem onClick={fromMore(() => table.setCollapsed(new Set()))}>Mở mọi nhóm</MenuItem>
      <MenuItem disabled={saving || !content.lines.length} onClick={fromMore(() => { apply(renumber(content)); toast('Đã đánh lại số thứ tự trong từng nhóm.', 'info'); })}>Đánh lại số thứ tự</MenuItem>
      <MenuItem disabled={dirty || !loaded.version} onClick={fromMore(() => { download(root + '/norm-draft/workbook', 'Dinh muc nhap ' + project.code + '.xlsx').catch((error: Error) => toast(error.message, 'error')); })}>Xuất bản nháp ra Excel</MenuItem>
      <Divider/><MenuItem disabled={saving} onClick={fromMore(() => setPanel({ kind: 'discard' }))} sx={{ color: 'error.main' }}>Bỏ bản nháp…</MenuItem>
    </Menu>
    <Menu open={Boolean(menu)} anchorReference="anchorPosition" anchorPosition={menu?.place} onClose={() => setMenu(undefined)}>
      {row?.kind === 'line' ? [
        ...(selected.has(row.line.key) && selected.size > 1 ? [item('bulk', 'Sửa ' + number(selected.size) + ' dòng đã chọn…', () => setPanel({ kind: 'bulk' })), item('moves', 'Chuyển ' + number(selected.size) + ' dòng đã chọn…', () => setPanel({ kind: 'move', keys: selected })), <Divider key="d0"/>] : []),
        item('replace', row.line.code ? 'Đổi mã vật tư…' : 'Chọn mã vật tư…', () => recode(row.line)),
        ...(problems(row.line)?.some(issue => isNewCode(issue) || isOtherUnit(issue)) ? [item('create', 'Tạo mã ' + row.line.code + ' (' + row.line.unit + ')', () => void createCodes([row.line.key]))] : []),
        <Divider key="d1"/>,
        item('below', 'Thêm dòng bên dưới', () => insert([emptyNormLine(row.line.group)], row.line.group, row.line.key)), item('copy', 'Nhân bản dòng', () => duplicate(new Set([row.line.key]))),
        item('up', 'Đưa lên', () => editor.step(row, -1), 'Alt + ↑'), item('down', 'Đưa xuống', () => editor.step(row, 1), 'Alt + ↓'), item('move', 'Chuyển sang nhóm khác…', () => setPanel({ kind: 'move', keys: new Set([row.line.key]) })),
        <Divider key="d2"/>, item('remove', 'Xóa dòng', () => setPanel({ kind: 'remove', keys: new Set([row.line.key]) }), undefined, true),
      ] : row?.group ? [
        item('add', 'Thêm vật tư vào nhóm…', () => setPanel({ kind: 'material', group: row.group!.key })), item('child', 'Thêm nhóm con…', () => setPanel({ kind: 'group', parent: row.group!.key }), undefined, false, !canAddInside(content.groups, row.group.key)),
        item('rename', 'Sửa hạng mục…', () => setPanel({ kind: 'group', group: row.group! })), item('select', 'Chọn mọi dòng trong nhóm', () => editor.select(row.lines.map(line => line.key), true)), <Divider key="d1"/>,
        item('up', 'Đưa lên', () => editor.step(row, -1), 'Alt + ↑', false, row.first), item('down', 'Đưa xuống', () => editor.step(row, 1), 'Alt + ↓', false, row.last), item('move', 'Chuyển vào nhóm khác…', () => setPanel({ kind: 'move', group: row.group! })),
        <Divider key="d2"/>, item('dissolve', 'Bỏ nhóm, giữ vật tư', () => { apply(dissolveGroup(content, row.group!.key)); toast('Đã bỏ nhóm. Các dòng được giữ ở nhóm cấp trên.', 'info'); }, undefined, true),
      ] : []}
    </Menu>
    {picking && <MaterialDialog project={project} content={content} line={picking.line} start={picking.typed} group={picking.group} paths={paths} close={() => { setPanel(undefined); if (lastAdded.current) setTarget({ key: lastAdded.current, column: 'quantity' }); lastAdded.current = ''; }}
      pick={(material, { quantity, group, keepText }) => { if (!picking.line) return addMaterials([{ material, quantity }], group); setPanel(undefined); pickMaterial(picking.line, material, keepText); return true; }}
      custom={(values, group, more) => {
        const code = values.code.trim(), unit = values.unit.trim();
        if (picking.line) { replaceLine({ ...picking.line, materialId: null, code, unit, description: values.description.trim() || null, price: null, amount: null }); declare(new Map(declared).set(picking.line.key, code)); setPanel(undefined); return undefined; }
        const amount = readQuantity(values.quantity);
        if (!amount) return 'Nhập KL BVTC được duyệt là số không âm, hoặc chữ như Lot.';
        if (content.lines.length >= lineLimit) return 'Định mức tối đa ' + number(lineLimit) + ' dòng.';
        const text = (value: string) => value.trim() || null;
        const fresh = emptyNormLine(group);
        declare(new Map(declared).set(fresh.key, code));
        insert([{ ...fresh, code, unit, description: text(values.description), specification: text(values.specification), brand: text(values.brand), origin: text(values.origin), quantity: amount.value, quantityText: amount.text }], group, undefined, more);
        if (!more) setPanel(undefined);
        return undefined;
      }}/>}
    {panel?.kind === 'group' && <GroupDialog content={content} group={panel.group} parent={panel.parent && canAddInside(content.groups, panel.parent) ? panel.parent : null} close={() => setPanel(undefined)} save={({ parent, ...values }, again) => {
      const added = { key: crypto.randomUUID(), parent, ...values };
      apply({ ...content, groups: panel.group ? content.groups.map(group => group.key === panel.group!.key ? { ...group, ...values } : group) : [...content.groups, added] });
      if (!panel.group) { setSearch(''); setOnly(''); if (scope && !inScope?.has(parent ?? '')) setScope(''); }
      if (again) return;
      if (!panel.group) setTarget({ key: added.key, column: 'code' });
      setPanel(undefined);
    }}/>}
    {panel?.kind === 'bulk' && <BulkDialog lines={chosen} price={loaded.canPrice} locked={locked} close={() => setPanel(undefined)} apply={editSelected}/>}
    {panel?.kind === 'record' && <RecordDialog project={project} draft={loaded} source={source} reason={reason} disabled={saving} close={() => setPanel(undefined)} save={(nextSource, nextReason) => { setSource(nextSource); setReason(nextReason); setPanel(undefined); }}
      base={base.data ? 'Phiên bản ' + base.data.revision.revision : null}/>}
    {panel?.kind === 'move' && <MoveDialog content={content} group={panel.group} count={panel.keys?.size ?? 0} close={() => setPanel(undefined)} move={to => { apply(panel.group ? moveGroup(content, panel.group.key, to) : moveLines(content, panel.keys!, to)); setPanel(undefined); }}/>}
    {panel?.kind === 'replace' && <ReplaceDialog project={project} line={content.lines.find(line => line.key === panel.line.key) ?? panel.line} version={loaded.version} content={content} groups={paths} price={loaded.showPrice} close={() => setPanel(undefined)}
      done={outcome => { accept(outcome.version ?? -1); setPanel(undefined); setTarget({ key: outcome.id, column: 'code' }); toast(outcome.state === 'split' ? 'Đã tách dòng và thay mã cho phần còn lại.' : 'Đã thay mã vật tư.'); }}/>}
    {panel?.kind === 'import' && <NormImport project={project} version={loaded.version} existing={content.lines.length} price={loaded.showPrice} close={() => setPanel(undefined)} done={outcome => { accept(outcome.version ?? -1); setScope(''); setPanel(undefined); toast('Đã nhập Excel vào bản nháp.'); }}/>}
    {panel?.kind === 'codes' && <CodeDialog project={project} lines={loaded.lines} issues={loaded.issues} version={loaded.version} close={() => setPanel(undefined)} done={(outcome, count) => { accept(outcome.version ?? -1); setPanel(panel.then ? { kind: 'submit' } : undefined); toast('Đã tạo ' + number(count) + ' mã vật tư.'); }}/>}
    {panel?.kind === 'submit' && <SubmitDialog project={project} draft={loaded} close={() => setPanel(undefined)} fix={() => { setPanel(undefined); setTab('issues'); }} create={() => setPanel({ kind: 'codes', then: 'submit' })} explain={() => setPanel({ kind: 'record' })} done={revision => { leaving.current = true; toast('Đã gửi trình duyệt định mức.'); submitted(revision); }}/>}
    <ConfirmDialog open={panel?.kind === 'remove'} danger title="Xóa dòng vật tư" confirmLabel="Xóa dòng" onClose={() => setPanel(undefined)} onConfirm={() => {
      if (panel?.kind !== 'remove') return;
      apply({ ...content, lines: content.lines.filter(line => !panel.keys.has(line.key)) });
      setSelected(new Set());
      setPanel(undefined);
    }}>Xóa {number(panel?.kind === 'remove' ? panel.keys.size : 0)} dòng khỏi bản nháp. Có thể Hoàn tác trước khi lưu. Dòng đã có đề xuất mua hàng sẽ bị chặn khi trình duyệt.</ConfirmDialog>
    <ConfirmDialog open={panel?.kind === 'discard'} danger title="Bỏ bản nháp" confirmLabel="Bỏ bản nháp" busy={saving} onClose={() => setPanel(undefined)} onConfirm={() => {
      leaving.current = true;
      void run('/norm-draft/discard', { expectedVersion: loaded.version }, 'Đã bỏ bản nháp.').then(outcome => { if (!outcome) { leaving.current = false; setPanel(undefined); } });
    }}>Toàn bộ nội dung đang soạn sẽ mất. Các phiên bản đã trình hoặc đã duyệt giữ nguyên.</ConfirmDialog>
    <ConfirmDialog open={panel?.kind === 'rebase'} title="Cập nhật bản nháp theo phiên bản mới" confirmLabel="Cập nhật" busy={saving} onClose={() => setPanel(undefined)}
      onConfirm={() => void run('/norm-draft/rebase', { expectedVersion: loaded.version }, 'Đã cập nhật bản nháp.').then(() => setPanel(undefined))}>Nhận các thay đổi của phiên bản mới. Dòng bạn đã sửa trong nháp giữ theo bản nháp.</ConfirmDialog>
    <Dialog open={blocker.state === 'blocked'} onClose={() => blocker.reset?.()} aria-labelledby="norm-unsaved-title">
      <DialogTitle id="norm-unsaved-title">Định mức chưa lưu</DialogTitle>
      <DialogContent>Rời màn hình sẽ bỏ các thay đổi chưa lưu trong bản nháp.</DialogContent>
      <DialogActions><Button onClick={() => blocker.reset?.()}>Tiếp tục nhập</Button><Button color="error" onClick={() => blocker.proceed?.()}>Rời màn hình</Button></DialogActions>
    </Dialog>
  </>;
}

/** Number and reason of the record. They change rarely, so they do not take space from the table. */
function RecordDialog({ project, draft, source, reason, base, disabled, close, save }: { project: Project; draft: Draft; source: string; reason: string; base: string | null; disabled: boolean; close: () => void; save: (source: string, reason: string) => void }) {
  const [number1, setNumber] = useState(source);
  const [text, setText] = useState(reason);
  const adjusting = Boolean(draft.effectiveRevisionId);
  return <ConfirmDialog open title="Thông tin hồ sơ định mức" confirmLabel="Xong" disabled={disabled} onClose={close} onConfirm={() => save(number1, text)}>
    <RecordFacts fields={[['Dự án', project.code + ' · ' + project.name], ['Đang áp dụng', base ?? 'Chưa có'], ['Lưu lần cuối', at(draft.updatedAt)], ['Người lưu', draft.editor]]}/>
    <TextField autoFocus label="Số hồ sơ" value={number1} onChange={event => setNumber(event.target.value)} slotProps={{ htmlInput: { maxLength: 160 } }}/>
    {(adjusting || text) && <TextField multiline minRows={3} maxRows={8} required={adjusting} label="Nội dung điều chỉnh" value={text} onChange={event => setText(event.target.value)} helperText="Người ký thấy nội dung này khi duyệt." slotProps={{ htmlInput: { maxLength: 1200 } }}/>}
  </ConfirmDialog>;
}

function SubmitDialog({ project, draft, close, fix, create, explain, done }: { project: Project; draft: Draft; close: () => void; fix: () => void; create: () => void; explain: () => void; done: (revision: string) => void }) {
  // The people who were asked last time are offered again, as long as they may still sign.
  const people = useParticipants(project.id, 'norm');
  const before = draft.signers.filter(id => people.data?.some(person => person.id === id));
  const [typed, setTyped] = useState<{ first?: string; second?: string }>({});
  const first = typed.first ?? before[0] ?? '';
  const second = typed.second ?? before[1] ?? '';
  const send = useNormCommand();
  const errors = draft.issues.filter(mustFix).length;
  const codes = groupCodes(draft.lines, issuesByLine(draft.issues)).filter(item => item.state === 'missing' || item.state === 'pending').length;
  const warnings = draft.issues.filter(issue => issue.severity !== 'error').length;
  const missing = Boolean(draft.effectiveRevisionId) && !draft.changeReason;
  return <ConfirmDialog open title="Trình duyệt định mức" confirmLabel="Trình duyệt" busy={send.isPending} disabled={!first || errors > 0 || codes > 0 || missing || draft.outdated} onClose={close}
    onConfirm={() => send.mutate({ path: '/projects/' + project.id + '/norm-draft/submit', body: { expectedVersion: draft.version, signers: [first, second].filter(Boolean) } },
      { onSuccess: (outcome: Outcome) => done(outcome.relatedId ?? '') })}>
    <Typography variant="body2">{number(draft.lines.length)} dòng vật tư, {number(draft.groups.filter(group => !group.parent).length)} hạng mục. {draft.effectiveRevisionId ? 'Phiên bản đang áp dụng giữ hiệu lực cho đến khi bản này được duyệt.' : ''}</Typography>
    {draft.pending !== null && <Alert severity="info">Bản này thay phiên bản {draft.pending} đang chờ duyệt. Người ký duyệt lại từ đầu.</Alert>}
    {codes > 0 && <Alert severity="warning" action={<Button color="inherit" onClick={create}>Tạo {number(codes)} mã</Button>}>Còn {number(codes)} mã mới chưa tạo.</Alert>}
    {errors > 0 && <Alert severity="error" action={<Button color="inherit" onClick={fix}>Xem</Button>}>Còn {number(errors)} lỗi cần sửa trước khi trình duyệt.</Alert>}
    {warnings > 0 && <Alert severity="warning" action={<Button color="inherit" onClick={fix}>Xem</Button>}>Có {number(warnings)} lưu ý về dữ liệu. Lưu ý không chặn trình duyệt.</Alert>}
    {missing && <Alert severity="error" action={<Button color="inherit" onClick={explain}>Ghi nội dung</Button>}>Chưa ghi nội dung điều chỉnh.</Alert>}
    {draft.outdated && <Alert severity="error">Cập nhật bản nháp theo phiên bản mới nhất trước khi trình duyệt.</Alert>}
    <Participant project={project.id} kind="norm" label="Người ký định mức" value={first} set={id => setTyped({ ...typed, first: id })} exclude={[second]} emptyHint="Chưa có người đủ quyền duyệt định mức."/>
    <Participant project={project.id} kind="norm" label="Người ký thứ hai" value={second} set={id => setTyped({ ...typed, second: id })} exclude={[first]}/>
    <Pending error={send.error}/>
  </ConfirmDialog>;
}
