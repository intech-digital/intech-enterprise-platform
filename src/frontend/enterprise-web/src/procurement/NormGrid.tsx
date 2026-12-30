import { useEffect, useLayoutEffect, useRef, useState, type ClipboardEvent, type DragEvent, type KeyboardEvent, type MouseEvent, type PointerEvent, type ReactNode, type RefObject } from 'react';
import { Box, ButtonBase, Typography } from '@mui/material';
import { StatusIndicator } from '../ui/feedback';
import { useDensity } from '../ui/preferences';
import { srOnly, tones, type Tone } from '../ui/tokens';
import { money, number, ProcurementIcon } from './shared';
import type { SuggestProps } from './NormSuggest';
import { contractGap, groupLabel, lineAmount, remaining, unclassified, writeQuantity, type NormLine, type NormRow, type NormUsage } from './normModel';

export interface NormColumn {
  id: string; label: string; width: number; align?: 'right'; fixed?: boolean; views?: readonly NormViewId[];
  text: (line: NormLine) => string | null; render?: (line: NormLine) => ReactNode;
  /** The value a person edits. Undefined means that this line cannot be edited here. */
  edit?: (line: NormLine) => string | undefined;
}
export interface CodeMark { tone: Tone; label: string }
export type NormViewId = 'basic' | 'technical' | 'cost' | 'check' | 'use';
const exact = new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 16 });
const signed = new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 8, signDisplay: 'exceptZero' });
const quantityText = (value: number | null, text: string | null) => text ?? (value == null ? '—' : exact.format(value));

const unlinked = (line: NormLine): CodeMark | undefined => line.materialId ? undefined : { tone: 'warning', label: 'Mã chưa liên kết danh mục' };
export function normColumns({ price, usage, mark = unlinked }: { price: boolean; usage?: NormUsage; mark?: (line: NormLine) => CodeMark | undefined }): NormColumn[] {
  const spent = (line: NormLine) => usage?.lines?.[line.key];
  const plain = (id: string, label: string, width: number, read: (line: NormLine) => string | null, more: Partial<NormColumn> = {}): NormColumn =>
    ({ id, label, width, text: read, edit: line => read(line) ?? '', ...more });
  const amount = (id: string, label: string, read: (line: NormLine) => number | null | undefined): NormColumn =>
    ({ id, label, width: 112, align: 'right', views: ['use'], text: line => number(read(line) ?? 0) });
  return [
    plain('number', 'STT', 48, line => line.number, { fixed: true }),
    { id: 'code', label: 'Mã vật tư', width: 180, fixed: true, text: line => line.code || null, edit: line => line.code,
      render: line => { const state = line.code ? mark(line) : undefined; return <Box component="span" title={state ? line.code + '\n' + state.label : line.code} sx={{ display: 'flex', alignItems: 'center', gap: .75, fontWeight: 600, color: line.code ? undefined : 'error.main' }}>
        {state && <Box component="span" sx={{ flex: 'none', width: 7, height: 7, borderRadius: '50%', bgcolor: tones[state.tone].fill }}><Box component="span" sx={srOnly}>{state.label}. </Box></Box>}
        <span className="clip">{line.code || 'Chọn mã…'}</span></Box>; } },
    plain('description', 'Nội dung', 172, line => line.description, { views: ['basic', 'technical', 'cost', 'check', 'use'] }),
    plain('specification', 'Quy cách', 150, line => line.specification, { views: ['technical'] }),
    plain('brand', 'Hãng', 100, line => line.brand, { views: ['technical'] }),
    plain('origin', 'Xuất xứ', 96, line => line.origin, { views: ['technical'] }),
    plain('category', 'Loại', 110, line => line.category, { views: ['technical'] }),
    plain('unit', 'ĐVT', 60, line => line.unit, { views: ['basic', 'technical', 'cost', 'check', 'use'], edit: line => line.materialId ? undefined : line.unit ?? '' }),
    { id: 'contract', label: 'KL hợp đồng', width: 98, align: 'right', views: ['basic', 'check'], text: line => quantityText(line.contractQuantity, line.contractText), edit: line => writeQuantity(line.contractQuantity, line.contractText) },
    { id: 'quantity', label: 'KL BVTC', width: 90, align: 'right', views: ['basic', 'technical', 'cost', 'check', 'use'], text: line => quantityText(line.quantity, line.quantityText), edit: line => writeQuantity(line.quantity, line.quantityText) },
    { id: 'gap', label: 'Chênh lệch', width: 88, align: 'right', views: ['basic', 'check'], text: line => { const gap = contractGap(line); return gap == null ? '—' : signed.format(gap); },
      render: line => { const gap = contractGap(line); return gap ? <Box component="span" sx={{ color: gap > 0 ? 'warning.main' : 'info.main', fontWeight: 600 }}>{signed.format(gap)}</Box> : gap === 0 ? '0' : '—'; } },
    ...(price ? [
      { id: 'price', label: 'Đơn giá', width: 130, align: 'right' as const, views: ['cost'] as const, text: (line: NormLine) => money(line.price), edit: (line: NormLine) => writeQuantity(line.price, null) },
      { id: 'amount', label: 'Thành tiền', width: 150, align: 'right' as const, views: ['cost'] as const, text: (line: NormLine) => money(lineAmount(line)) },
    ] : []),
    ...(usage?.visible ? [
      amount('requested', 'Đã đề xuất', line => spent(line)?.requested), amount('approved', 'Đã duyệt mua', line => spent(line)?.approved),
      amount('ordered', 'Đã đặt mua', line => spent(line)?.ordered), amount('received', 'Đã nhận', line => spent(line)?.received),
      { id: 'remaining', label: 'Còn lại', width: 96, align: 'right' as const, views: ['basic', 'use'] as const, text: (line: NormLine) => number(remaining(line, spent(line))),
        render: (line: NormLine) => <Remaining value={remaining(line, spent(line))}/> },
    ] : []),
    plain('note', 'Ghi chú', 200, line => line.note, { views: ['technical', 'cost'] }),
  ];
}
export function Remaining({ value }: { value: number | null }) {
  return value == null ? <>—</> : value < 0 ? <StatusIndicator tone="danger">Vượt {number(-value)}</StatusIndicator> : <>{number(value)}</>;
}

export interface NormGridEditor {
  selected: ReadonlySet<string>; select: (keys: string[], on: boolean) => void;
  change: (line: NormLine, column: string, value: string) => string | undefined;
  /** Suggestions for the text being typed into a cell, for the lines and columns that have them. */
  suggests?: (line: NormLine, column: string) => boolean;
  suggest?: (line: NormLine, column: string, props: SuggestProps & { changed: boolean }) => ReactNode;
  /** Changes the code of a line, and takes a line out. Both have their own button in every row. */
  recode?: (line: NormLine) => void; remove?: (line: NormLine) => void;
  /** Opens a picker instead of typing into the cell. */
  open?: (line: NormLine, column: string, typed?: string) => boolean;
  paste: (line: NormLine, column: string, cells: string[][]) => void;
  step: (row: NormRow, step: -1 | 1) => void;
  drop: (dragged: string, target: NormRow, place: 'before' | 'after' | 'inside') => void;
  /** Everything else a person can do with a row, at a place on the screen. */
  menu: (row: NormRow, place: { left: number; top: number }) => void;
  /** The row being dragged. The tree of work items shares it, so a line can be dropped there. */
  dragged?: RefObject<string>;
  rename: (row: NormRow) => void;
  refuse: (message: string) => void;
  disabled?: boolean;
}
const rowHeights = { standard: 36, compact: 28 } as const;
const leadWidth = 58;
const tailWidth = 100;
const clampWidth = (width: number) => Math.round(Math.max(44, Math.min(720, width)));
/** The width that shows the longest text of a column on one line. */
function fitWidth(column: NormColumn, rows: NormRow[], font: string) {
  const pen = document.createElement('canvas').getContext('2d');
  if (!pen) return column.width;
  pen.font = font;
  return clampWidth(rows.reduce((most, row) => row.kind === 'line' ? Math.max(most, pen.measureText(column.text(row.line) ?? '').width + (column.id === 'code' ? 34 + row.depth * 8 : 20)) : most, pen.measureText(column.label).width + 24));
}
const headHeight = 32;
const overscan = 10;

/**
 * Tree table of a norm. Rows have one height and only those near the viewport are in the page, so a list of thousands of lines stays quick.
 * Long text is cut after two lines; the full text is in the tooltip and in the line details.
 */
export function NormGrid({ title, rows, columns: given, collapsed, toggle, summary, editor, open, tone, flag, widths, resize, fill, target, arrived }: {
  title: string; rows: NormRow[]; columns: NormColumn[]; collapsed: ReadonlySet<string>; toggle: (key: string) => void;
  summary: (lines: NormLine[]) => string; editor?: NormGridEditor; open?: (line: NormLine) => void; tone?: (line: NormLine) => string | undefined;
  /** Problems of one line, by column. The cell is marked and says why. */
  flag?: (line: NormLine) => ReadonlyMap<string, string> | undefined;
  widths?: Record<string, number>; resize?: (column: string, width: number) => void;
  /** Takes the height of the workspace around it instead of a part of the screen. */
  fill?: boolean;
  /** A line to show and focus, for example from the list of problems. `arrived` is called when it has the focus. */
  target?: { key: string; column: string }; arrived?: () => void;
}) {
  const box = useRef<HTMLDivElement>(null);
  const rowHeight = rowHeights[useDensity()];
  const [view, setView] = useState({ top: 0, height: 900, width: 0 });
  const [sizing, setSizing] = useState<{ id: string; width: number }>();
  const [active, setActive] = useState<{ key: string; column: string }>();
  const [draft, setDraft] = useState<{ text: string; typed?: boolean; error?: string }>();
  const [hover, setHover] = useState<{ key: string; place: 'before' | 'after' | 'inside' }>();
  const own = useRef('');
  const dragged = editor?.dragged ?? own;
  const picked = useRef('');
  const focus = useRef(false);
  const [input, setInput] = useState<HTMLInputElement | null>(null);
  const [option, setOption] = useState<string>();
  const suggestionKeys = useRef<((key: string) => boolean) | null>(null);
  const pressed = useRef(false);
  const lead = editor ? leadWidth : 0;
  const tail = editor ? tailWidth : 0;
  const sized = given.map(column => ({ ...column, width: sizing?.id === column.id ? sizing.width : widths?.[column.id] ?? column.width }));
  const spare = view.width - lead - tail - sized.reduce((total, column) => total + column.width, 0);
  // Room that is left goes to the description and the code, so the other columns keep the width they need.
  const elastic = sized.some(column => column.id === 'description') ? 'description' : sized.at(-1)?.id;
  const roomy = widths?.code || sizing?.id === 'code' ? 0 : Math.max(0, Math.min(80, spare / 3));
  const columns = spare > 0 ? sized.map(column => column.id === 'code' ? { ...column, width: column.width + roomy } : column.id === elastic ? { ...column, width: column.width + spare - roomy } : column) : sized;
  const fixed = columns.filter(column => column.fixed);
  const left = new Map(fixed.map((column, index) => [column.id, lead + fixed.slice(0, index).reduce((total, item) => total + item.width, 0)]));
  const width = lead + tail + columns.reduce((total, column) => total + column.width, 0);
  const count = columns.length + (editor ? 2 : 0);
  const windowed = rows.length > 150;
  const start = windowed ? Math.max(0, Math.floor(view.top / rowHeight) - overscan) : 0;
  const end = windowed ? Math.min(rows.length, Math.ceil((view.top + view.height) / rowHeight) + overscan) : rows.length;
  const at = active ? rows.findIndex(row => row.key === active.key) : -1;
  const current = at < 0 ? rows[0] && { key: rows[0].key, column: columns[0].id } : active;

  useEffect(() => {
    const element = box.current;
    if (!element || typeof ResizeObserver === 'undefined') return;
    const observer = new ResizeObserver(() => setView(previous => ({ ...previous, height: element.clientHeight || 900, width: element.clientWidth })));
    observer.observe(element);
    return () => observer.disconnect();
  }, []);
  useLayoutEffect(() => {
    if (!focus.current || !active) return;
    const cell = box.current?.querySelector<HTMLElement>(`[data-row="${active.key}"] [data-column="${active.column}"], [data-row="${active.key}"][data-group] [data-column]`);
    if (!cell) return;
    focus.current = false;
    cell.focus({ preventScroll: true });
    const area = box.current!;
    const pinned = left.has(active.column) ? 0 : lead + fixed.reduce((total, column) => total + column.width, 0);
    const spot = cell.offsetLeft;
    if (!left.has(active.column) && cell.dataset.column && !cell.closest('[data-group]')) {
      if (spot - area.scrollLeft < pinned) area.scrollLeft = spot - pinned;
      else if (spot + cell.offsetWidth > area.scrollLeft + area.clientWidth) area.scrollLeft = spot + cell.offsetWidth - area.clientWidth;
    }
  });

  
  function go(index: number, column: string) {
    const target = rows[Math.max(0, Math.min(rows.length - 1, index))];
    if (!target) return;
    focus.current = true;
    const area = box.current;
    if (area) {
      const top = rows.indexOf(target) * rowHeight;
      const room = area.clientHeight - rowHeight - headHeight;
      if (top < area.scrollTop) area.scrollTop = top;
      else if (room > 0 && top > area.scrollTop + room) area.scrollTop = top - room;
      setView(previous => ({ ...previous, top: area.scrollTop, height: area.clientHeight || 900 }));
    }
    setActive({ key: target.key, column });
  }
  function begin(line: NormLine, column: NormColumn, typed?: string) {
    if (!editor || editor.disabled) { open?.(line); return; }
    if (editor.open?.(line, column.id, typed)) return;
    const value = column.edit?.(line);
    if (value === undefined) return;
    setActive({ key: line.key, column: column.id });
    setDraft({ text: typed ?? value, typed: typed !== undefined });
  }
  /** False when the value was refused; the cell then stays open with the reason. */
  function commit(line: NormLine, column: NormColumn) {
    if (!draft || !editor) return true;
    if (draft.text !== column.edit?.(line)) {
      const error = editor.change(line, column.id, draft.text);
      if (error) { setDraft({ ...draft, error }); return false; }
    }
    setDraft(undefined);
    return true;
  }
  // The line may appear one render later, for example after the filters are cleared.
  const wanted = target ? rows.findIndex(row => row.key === target.key) : -1;
  useEffect(() => {
    if (wanted < 0 || !target) return;
    go(wanted, target.column);
    arrived?.();
    // eslint-disable-next-line react-hooks/exhaustive-deps -- runs once per request, with the rows of that render
  }, [wanted, target]);
  /** Shift picks every line between the last picked one and this one, as in a spreadsheet. */
  function select(line: NormLine, on: boolean, range: boolean) {
    const from = range ? rows.findIndex(row => row.key === picked.current) : -1;
    const to = rows.findIndex(row => row.key === line.key);
    picked.current = line.key;
    editor?.select(from < 0 ? [line.key] : rows.slice(Math.min(from, to), Math.max(from, to) + 1).flatMap(row => row.kind === 'line' ? [row.key] : []), on);
  }
  function keyDown(event: KeyboardEvent<HTMLElement>) {
    if (!active || at < 0 || (event.target as HTMLElement).closest('input,button,[role="checkbox"]') && !draft) return;
    const row = rows[at];
    const index = columns.findIndex(column => column.id === active.column);
    const line = row.kind === 'line' ? row.line : undefined;
    const move = (rowIndex: number, columnIndex = index) => { event.preventDefault(); go(rowIndex, columns[Math.max(0, Math.min(columns.length - 1, columnIndex))].id); };
    if (draft && line) {
      if (!event.nativeEvent.isComposing && suggestionKeys.current?.(event.key)) event.preventDefault();
      else if (event.key === 'Escape') { event.preventDefault(); event.stopPropagation(); setDraft(undefined); focus.current = true; }
      else if (event.key === 'Enter') { event.preventDefault(); if (commit(line, columns[index])) move(at + (event.shiftKey ? -1 : 1)); }
      else if (event.key === 'Tab') { event.preventDefault(); if (commit(line, columns[index])) move(at, index + (event.shiftKey ? -1 : 1)); }
      return;
    }
    if (event.altKey && editor && !editor.disabled && (event.key === 'ArrowUp' || event.key === 'ArrowDown')) {
      event.preventDefault(); focus.current = true; editor.step(row, event.key === 'ArrowUp' ? -1 : 1);
    } else if (event.ctrlKey || event.metaKey || event.altKey) {
      if (event.key === 'Home') move(0); else if (event.key === 'End') move(rows.length - 1);
    } else if (event.shiftKey && line && editor && (event.key === 'ArrowDown' || event.key === 'ArrowUp')) {
      const next = rows[at + (event.key === 'ArrowDown' ? 1 : -1)];
      editor.select([line.key, ...(next?.kind === 'line' ? [next.key] : [])], true);
      picked.current = next?.key ?? line.key;
      move(at + (event.key === 'ArrowDown' ? 1 : -1));
    } else if (event.key === 'ArrowDown') move(at + 1);
    else if (event.key === 'ArrowUp') move(at - 1);
    else if (event.key === 'PageDown') move(at + 10);
    else if (event.key === 'PageUp') move(at - 10);
    else if (row.kind === 'group' && (event.key === 'ArrowLeft' || event.key === 'ArrowRight' || event.key === ' ')) {
      event.preventDefault();
      if (event.key === ' ' || collapsed.has(row.key) === (event.key === 'ArrowRight')) { focus.current = true; toggle(row.key); }
    } else if (event.key === 'ArrowRight') move(at, index + 1);
    else if (event.key === 'ArrowLeft') move(at, index - 1);
    else if (event.key === 'Home') move(at, 0);
    else if (event.key === 'End') move(at, columns.length - 1);
    else if (event.key === 'Enter' || event.key === 'F2') {
      event.preventDefault();
      if (line) begin(line, columns[index]); else if (editor && !editor.disabled) editor.rename(row); else toggle(row.key);
    } else if (event.key === ' ' && line && editor) { event.preventDefault(); select(line, !editor.selected.has(line.key), false); }
    else if (event.key === 'Delete' && line && editor && !editor.disabled && columns[index].edit?.(line)) { event.preventDefault(); const refused = editor.change(line, columns[index].id, ''); if (refused) editor.refuse(refused); }
    else if (event.key.length === 1 && event.key !== ' ' && line && editor) { event.preventDefault(); begin(line, columns[index], event.key); }
  }
  function paste(event: ClipboardEvent) {
    if (!editor || editor.disabled || draft || !active || at < 0) return;
    const row = rows[at];
    const text = event.clipboardData.getData('text/plain').replace(/\r?\n$/, '');
    if (row.kind !== 'line' || !text) return;
    event.preventDefault();
    editor.paste(row.line, active.column, text.split(/\r?\n/).map(item => item.split('\t')));
  }
  function copy(event: ClipboardEvent) {
    if (draft || !active || at < 0 || window.getSelection()?.type === 'Range') return;
    const row = rows[at];
    const column = columns.find(item => item.id === active.column);
    if (row.kind !== 'line' || !column) return;
    event.preventDefault();
    if (editor?.selected.has(row.key)) {
      event.clipboardData.setData('text/plain', rows.flatMap(item => item.kind === 'line' && editor.selected.has(item.key) ? [columns.map(cell => (cell.edit?.(item.line) ?? cell.text(item.line) ?? '').replace(/\s+/g, ' ')).join('\t')] : []).join('\r\n'));
      return;
    }
    event.clipboardData.setData('text/plain', column.edit?.(row.line) ?? column.text(row.line) ?? '');
  }
  const dropping = (row: NormRow) => editor && !editor.disabled ? {
    onDragOver: (event: DragEvent<HTMLElement>) => {
      if (!dragged.current || dragged.current === row.key) return;
      event.preventDefault();
      const bounds = event.currentTarget.getBoundingClientRect();
      const upper = event.clientY < bounds.top + bounds.height / 2;
      const line = rows.some(item => item.key === dragged.current && item.kind === 'line') || !rows.some(item => item.key === dragged.current);
      const place = row.kind === 'line' ? upper ? 'before' as const : 'after' as const : line || !upper ? 'inside' as const : 'before' as const;
      if (hover?.key !== row.key || hover.place !== place) setHover({ key: row.key, place });
    },
    onDrop: (event: DragEvent) => {
      event.preventDefault();
      if (dragged.current && hover?.key === row.key) editor.drop(dragged.current, row, hover.place);
      dragged.current = '';
      setHover(undefined);
    },
  } : {};
  const handle = (row: NormRow, name: string) => <Box component="span" className="handle" aria-hidden draggable={!editor?.disabled} title={'Kéo để đổi vị trí ' + name}
    onDragStart={event => { dragged.current = row.key; event.dataTransfer.effectAllowed = 'move'; event.dataTransfer.setData('text/plain', name); }}
    onDragEnd={() => { dragged.current = ''; setHover(undefined); }}
    sx={{ cursor: 'grab', display: 'inline-flex', color: 'text.secondary', '& svg': { width: 16, height: 16 } }}>
    <ProcurementIcon path="M9 6h.01M15 6h.01M9 12h.01M15 12h.01M9 18h.01M15 18h.01"/></Box>;
  const actions = (row: NormRow, name: string) => editor && <ButtonBase className="more" aria-label={'Thao tác với ' + name} title="Thao tác (chuột phải)" aria-haspopup="menu" disabled={editor.disabled}
    onClick={event => { const spot = event.currentTarget.getBoundingClientRect(); editor.menu(row, { left: spot.left, top: spot.bottom }); }}
    sx={{ width: 28, height: 28, borderRadius: 1, color: 'text.secondary', '&:hover': { bgcolor: 'action.hover', color: 'text.primary' } }}><ProcurementIcon path="M12 5h.01M12 12h.01M12 19h.01"/></ButtonBase>;
  const quick = (label: string, path: string, action: () => void, danger?: boolean) => <ButtonBase aria-label={label} title={label} disabled={editor?.disabled} onClick={action}
    sx={{ width: 28, height: 28, borderRadius: 1, color: 'text.secondary', '& svg': { width: 17, height: 17 }, '&:hover': { bgcolor: 'action.hover', color: danger ? 'error.main' : 'primary.main' } }}><ProcurementIcon path={path}/></ButtonBase>;
  const suggests = (line: NormLine, column: string) => Boolean(editor?.suggests?.(line, column));
  const contextual = (row: NormRow) => editor && !editor.disabled ? { onContextMenu: (event: MouseEvent) => {
    if (draft) return;
    event.preventDefault();
    editor.menu(row, { left: event.clientX, top: event.clientY });
  } } : {};
  const every = editor ? rows.flatMap(row => row.kind === 'group' && !row.depth ? row.lines : []) : [];
  const check = (lines: NormLine[], label: string, change?: (event: MouseEvent<HTMLInputElement>) => void) => {
    const count = lines.filter(line => editor!.selected.has(line.key)).length;
    return <input type="checkbox" aria-label={label} checked={count > 0 && count === lines.length} ref={element => { if (element) element.indeterminate = count > 0 && count < lines.length; }}
      onChange={() => undefined} onClick={change ?? (() => editor!.select(lines.map(line => line.key), count < lines.length))}/>;
  };
  function startSizing(event: PointerEvent<HTMLElement>, column: NormColumn) {
    event.preventDefault();
    const handle = event.currentTarget;
    const from = event.clientX;
    let width = column.width;
    handle.setPointerCapture(event.pointerId);
    const move = (next: globalThis.PointerEvent) => { width = clampWidth(column.width + next.clientX - from); setSizing({ id: column.id, width }); };
    const end = () => {
      handle.removeEventListener('pointermove', move);
      handle.removeEventListener('pointerup', end);
      handle.removeEventListener('pointercancel', end);
      if (width !== column.width) resize?.(column.id, width);
      setSizing(undefined);
    };
    handle.addEventListener('pointermove', move);
    handle.addEventListener('pointerup', end);
    handle.addEventListener('pointercancel', end);
  }

  const spacer = (key: string, size: number) => size > 0 && <tr key={key} aria-hidden="true"><td colSpan={count} style={{ height: size, padding: 0, border: 0 }}/></tr>;
  return <Box ref={box} onScroll={event => {
    if (!windowed) return;
    const { scrollTop: top, clientHeight } = event.currentTarget;
    if (Math.abs(top - view.top) >= rowHeight * 4 || top === 0) setView(previous => ({ ...previous, top, height: clientHeight || 900 }));
  }} onKeyDown={keyDown} onPaste={paste} onCopy={copy} sx={{ overflow: 'auto', ...(fill ? { flex: 1, minHeight: 0 } : { maxHeight: 'max(320px, calc(100dvh - 260px))', border: 1, borderRadius: 1.5 }), borderColor: 'divider', position: 'relative', isolation: 'isolate', bgcolor: 'background.paper',
    '& table': { borderCollapse: 'separate', borderSpacing: 0, tableLayout: 'fixed', width, minWidth: '100%', fontSize: 13 },
    '& th': { position: 'sticky', top: 0, zIndex: 2, height: headHeight, px: 1, bgcolor: 'background.default', borderBottom: 1, borderRight: 1, borderColor: 'divider', textAlign: 'left', fontSize: 12.5, fontWeight: 600, color: 'text.secondary', whiteSpace: 'nowrap' },
    '& .size': { position: 'absolute', top: 0, right: -4, width: 9, height: '100%', cursor: 'col-resize', zIndex: 1, touchAction: 'none', '&:hover, &:active': { background: theme => `linear-gradient(90deg, transparent 3px, ${theme.palette.primary.main} 3px 5px, transparent 5px)` } },
    '& input[type=checkbox]': { width: 16, height: 16, m: .5, accentColor: theme => theme.palette.primary.main, flex: 'none' },
    '& td': { height: rowHeight, px: 1, py: 0, borderBottom: 1, borderRight: 1, borderColor: 'divider', bgcolor: 'background.paper', boxSizing: 'border-box' },
    fontFeatureSettings: '"calt" 0', '& .right': { textAlign: 'right', fontVariantNumeric: 'tabular-nums' }, '& .pin': { position: 'sticky', zIndex: 1 }, '& th.pin': { zIndex: 3 },
    '& .edge': { borderRight: 1, borderColor: 'divider' }, '& .pin.end': { right: 0, borderLeft: 1, borderColor: 'divider' },
    // A phone has room for one fixed column: keep the code and let the others scroll.
    '@media (max-width: 899.95px)': { '& .pin': { left: 'auto !important', right: 'auto !important' }, '& .pin.edge': { left: '0 !important' } },
    '& .clip': { display: '-webkit-box', WebkitLineClamp: rowHeight < 36 ? 1 : 2, WebkitBoxOrient: 'vertical', overflow: 'hidden', lineHeight: 1.25, overflowWrap: 'anywhere' },
    '& tbody tr:hover td': { bgcolor: 'action.hover' }, '& tbody tr[aria-selected="true"] td': { bgcolor: 'primary.light' },
    '& tbody tr[data-group] td': { bgcolor: 'background.default', borderRight: 0 }, '& tbody tr[data-group="0"] td': { bgcolor: tones.neutral.soft }, '& tbody tr[data-group="0"] td:first-of-type': { boxShadow: theme => 'inset 3px 0 0 ' + theme.palette.primary.main },
    '& .handle': { opacity: 0 }, '& tr:hover .handle, & tr:focus-within .handle': { opacity: 1 }, '& tbody tr td.wrong': { bgcolor: 'error.light', boxShadow: theme => 'inset 0 -2px 0 ' + theme.palette.error.main },
    '& td[data-column]:focus': { outline: 2, outlineColor: 'primary.main', outlineOffset: -2 },
    '& tr[data-drop="before"] td': { boxShadow: theme => 'inset 0 2px 0 ' + theme.palette.primary.main }, '& tr[data-drop="after"] td': { boxShadow: theme => 'inset 0 -2px 0 ' + theme.palette.primary.main },
    '& tr[data-drop="inside"] td': { boxShadow: theme => 'inset 0 0 0 2px ' + theme.palette.primary.main },
    '& td.changed': { boxShadow: theme => 'inset 3px 0 0 ' + theme.palette.warning.main },
    '& td input.cell': { width: '100%', height: rowHeight - 6, boxSizing: 'border-box', font: 'inherit', color: 'text.primary', textAlign: 'inherit', px: .75, border: 1, borderColor: 'primary.main', borderRadius: .75, bgcolor: 'background.paper', '&:focus': { outline: 'none' } },
    '@media print': { maxHeight: 'none', overflow: 'visible' } }}>
    <table role="treegrid" aria-label={title} aria-rowcount={rows.length + 1} aria-colcount={count} aria-readonly={!editor || undefined}>
      <colgroup>{editor && <col style={{ width: lead }}/>}{columns.map(column => <col key={column.id} style={{ width: column.width }}/>)}{editor && <col style={{ width: tail }}/>}</colgroup>
      <thead><tr aria-rowindex={1}>
        {editor && <th className="pin" style={{ left: 0 }} scope="col"><Box sx={{ display: 'flex', justifyContent: 'flex-end' }}>{check(every, 'Chọn mọi dòng đang hiện')}</Box></th>}
        {columns.map(column => <th key={column.id} scope="col" className={[column.align ?? '', column.fixed && 'pin', column === fixed.at(-1) && 'edge'].filter(Boolean).join(' ')}
          style={column.fixed ? { left: left.get(column.id) } : undefined}>{column.label}
          {resize && <span aria-hidden className="size" title="Kéo để đổi độ rộng, bấm đúp để vừa nội dung" onPointerDown={event => startSizing(event, column)}
            onDoubleClick={event => resize(column.id, fitWidth(column, rows, '600 13px ' + getComputedStyle(event.currentTarget).fontFamily))}/>}</th>)}
        {editor && <th className="pin end" scope="col"><Box component="span" sx={srOnly}>Thao tác</Box></th>}
      </tr></thead>
      <tbody>
        {spacer('above', start * rowHeight)}
        {rows.slice(start, end).map((row, offset) => {
          const place = hover?.key === row.key ? hover.place : undefined;
          if (row.kind === 'group') {
            const name = row.group ? groupLabel(row.group) : unclassified;
            const closed = collapsed.has(row.key);
            return <tr key={row.key} data-row={row.key} data-group={Math.min(row.depth, 1)} data-drop={place} aria-rowindex={start + offset + 2} aria-level={row.depth + 1} aria-expanded={!closed} {...dropping(row)} {...contextual(row)}>
              {editor && <td className="pin" style={{ left: 0 }}><Box sx={{ display: 'flex', alignItems: 'center', justifyContent: 'flex-end' }}>{row.group && handle(row, name)}{row.lines.length > 0 && check(row.lines, 'Chọn mọi dòng của ' + name)}</Box></td>}
              <td colSpan={count - (editor ? 1 : 0)} data-column="group" tabIndex={current?.key === row.key ? 0 : -1} onFocus={() => setActive({ key: row.key, column: active?.column ?? columns[0].id })}>
                <Box sx={{ position: 'sticky', left: lead + 4, display: 'flex', alignItems: 'center', gap: .75, width: 'max-content', maxWidth: view.width ? view.width - lead - 16 : 'min(100%, 88vw)', pl: row.depth * 2 }}>
                  <ButtonBase tabIndex={-1} aria-label={(closed ? 'Mở ' : 'Thu gọn ') + name} onClick={() => toggle(row.key)} sx={{ width: 24, height: 24, borderRadius: 1, flex: 'none', color: 'text.secondary', '& svg': { width: 18, transform: closed ? undefined : 'rotate(90deg)', transition: 'transform 120ms ease' } }}>
                    <ProcurementIcon path="m9 6 6 6-6 6"/></ButtonBase>
                  <Box component="span" aria-hidden sx={{ display: 'inline-flex', flex: 'none', color: row.depth ? 'text.secondary' : 'primary.main', '& svg': { width: 17, height: 17 } }}><ProcurementIcon path={row.depth ? 'M4 6h6l2 2h8v10H4z' : 'M3 7l9-4 9 4-9 4zM3 12l9 4 9-4M3 17l9 4 9-4'}/></Box>
                  <Typography component="span" fontWeight={row.depth ? 600 : 700} noWrap title={name} sx={{ fontSize: 13.25, minWidth: 60 }}>{name}</Typography>
                  <Typography component="span" variant="caption" color="text.secondary" noWrap sx={{ flex: 'none' }}>{summary(row.lines)}</Typography>
                  {row.group && actions(row, name)}
                </Box>
              </td>
            </tr>;
          }
          const { line } = row;
          const name = line.code || 'dòng ' + (line.number ?? '');
          const changed = tone?.(line);
          const wrong = flag?.(line);
          return <tr key={row.key} data-row={row.key} data-drop={place} aria-rowindex={start + offset + 2} aria-level={row.depth + 1} aria-selected={editor ? editor.selected.has(line.key) : undefined} {...dropping(row)} {...contextual(row)}>
            {editor && <td className={'pin' + (changed ? ' changed' : '')} style={{ left: 0 }} title={changed}><Box sx={{ display: 'flex', alignItems: 'center', justifyContent: 'flex-end' }}>{handle(row, name)}
              {check([line], 'Chọn ' + name, event => select(line, !editor.selected.has(line.key), event.shiftKey))}</Box></td>}
            {columns.map(column => {
              const here = active?.key === line.key && active.column === column.id;
              const editing = here && draft;
              const text = column.text(line);
              return <td key={column.id} data-column={column.id} tabIndex={current?.key === line.key && current.column === column.id ? 0 : -1}
                className={[column.align ?? '', column.fixed && 'pin', column === fixed.at(-1) && 'edge', wrong?.has(column.id) && 'wrong', !editor && changed && column === columns[0] && 'changed'].filter(Boolean).join(' ') || undefined}
                style={column.fixed ? { left: left.get(column.id), ...(column.id === 'code' && row.depth > 1 && { paddingLeft: 8 + (row.depth - 1) * 10 }) } : undefined}
                aria-readonly={editor && !column.edit ? true : undefined}
                onFocus={() => { if (!here) setActive({ key: line.key, column: column.id }); }}
                onMouseDown={() => { pressed.current = here; }} onDoubleClick={() => { if (!editing) begin(line, column); }} onClick={() => { if (pressed.current && !editing && editor) begin(line, column); }}>
                {editing ? <>
                  <input ref={setInput} className="cell" autoFocus autoComplete="off" {...(suggests(line, column.id) && { role: 'combobox', 'aria-expanded': true, 'aria-controls': 'norm-suggestions', 'aria-autocomplete': 'list', 'aria-activedescendant': option })} aria-label={column.label + ' · ' + name} aria-invalid={Boolean(draft.error)} title={draft.error} value={draft.text}
                    onFocus={event => { if (!draft.typed) event.target.select(); }} onChange={event => setDraft({ ...draft, text: event.target.value, error: undefined })}
                    onBlur={() => { if (commit(line, column)) return; setDraft(undefined); editor?.refuse(column.label + ' của ' + name + ' giữ giá trị cũ. Giá trị vừa nhập không hợp lệ.'); }}/>
                  {draft.error && <Box role="alert" sx={{ position: 'absolute', zIndex: 5, mt: .25, px: 1, py: .5, borderRadius: 1, bgcolor: 'error.main', color: 'error.contrastText', fontSize: 12 }}>{draft.error}</Box>}
                  {input && suggests(line, column.id) && editor?.suggest?.(line, column.id, { text: draft.text, changed: draft.text !== column.edit?.(line), anchor: input, keys: suggestionKeys, active: setOption, done: () => { setDraft(undefined); focus.current = true; } })}
                </> : !editor && column.id === 'code' && open
                  ? <ButtonBase tabIndex={-1} aria-label={'Chi tiết ' + name} onClick={event => { event.stopPropagation(); open(line); }} sx={{ font: 'inherit', fontWeight: 600, textAlign: 'left', color: 'primary.main', maxWidth: '100%', minHeight: 32 }}><span className="clip">{column.render?.(line) ?? text ?? '—'}</span></ButtonBase>
                  : <span className="clip" title={wrong?.get(column.id) ?? (text && text.length > 12 ? text : undefined)}>{column.render?.(line) ?? text ?? '—'}</span>}
              </td>;
            })}
            {editor && <td className="pin end"><Box sx={{ display: 'flex', mx: -.5 }}>
              {editor.recode && quick('Đổi mã ' + name, 'M4 8h13l-3-3M20 16H7l3 3', () => editor.recode!(line))}{editor.remove && quick('Xóa ' + name, 'M5 7h14M10 7V4h4v3M7 7l1 13h8l1-13M10 11v5M14 11v5', () => editor.remove!(line), true)}{actions(row, name)}</Box></td>}
          </tr>;
        })}
        {spacer('below', (rows.length - end) * rowHeight)}
      </tbody>
    </table>
  </Box>;
}
