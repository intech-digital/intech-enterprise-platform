import { useEffect, useLayoutEffect, useMemo, useRef, useState, type DragEvent, type MouseEvent, type ReactNode } from 'react';
import { Box, Button, ButtonBase, Divider, GlobalStyles, IconButton, Stack, ToggleButton, ToggleButtonGroup, Typography, useMediaQuery } from '@mui/material';
import { readHidden, readWidths, TableTools, tones, useKept, writeHidden, writeWidths, type Tone } from '../ui';
import { number, ProcurementIcon } from './shared';
import type { NormColumn, NormGridEditor, NormViewId } from './NormGrid';
import { arrange, groupLabel, unclassified, type NormContent, type NormLine } from './normModel';

export function ToolButton({ label, path, onClick, disabled, pressed, menu }: { label: string; path: string; onClick: (event: MouseEvent<HTMLButtonElement>) => void; disabled?: boolean; pressed?: boolean; menu?: boolean }) {
  return <IconButton size="small" aria-label={label} title={label} disabled={disabled} aria-pressed={pressed} aria-haspopup={menu ? 'menu' : undefined} onClick={onClick}
    sx={{ width: 34, height: 34, borderRadius: 1, color: pressed ? 'primary.main' : 'text.secondary', bgcolor: pressed ? 'primary.light' : undefined }}><ProcurementIcon path={path}/></IconButton>;
}

/**
 * Working area that takes the rest of the window, so that the table is the only thing that scrolls. Full screen covers the menu and the page heading.
 * Everything behind it is hidden from the keyboard as well.
 */
export function NormWorkspace({ label, full, leave, children }: { label: string; full: boolean; leave: () => void; children: ReactNode }) {
  const box = useRef<HTMLDivElement>(null);
  const [height, setHeight] = useState<number>();
  useLayoutEffect(() => {
    const fit = () => {
      const top = (box.current?.getBoundingClientRect().top ?? 0) + window.scrollY;
      setHeight(Math.max(window.innerWidth < 600 ? 760 : window.innerWidth < 900 ? 600 : 440, window.innerHeight - top - 16));
    };
    fit();
    window.addEventListener('resize', fit);
    const observer = typeof ResizeObserver === 'undefined' ? undefined : new ResizeObserver(fit);
    observer?.observe(document.body);
    return () => { window.removeEventListener('resize', fit); observer?.disconnect(); };
  }, [full]);
  useEffect(() => {
    if (!full) return;
    const close = (event: KeyboardEvent) => { if (event.key === 'Escape' && !document.querySelector('.MuiModal-root')) leave(); };
    window.addEventListener('keydown', close);
    return () => window.removeEventListener('keydown', close);
  }, [full, leave]);
  return <Box ref={box} component="section" aria-label={label} className="norm-workspace" sx={{ display: 'flex', flexDirection: 'column', minWidth: 0, bgcolor: 'background.paper', overflow: 'hidden',
    ...(full ? { position: 'fixed', inset: 0, zIndex: 1250 } : { height, border: 1, borderColor: 'divider', borderRadius: 2, mb: -4 }),
    '@media print': { height: 'auto', overflow: 'visible' } }}>
    {/* Messages stay above the action bar instead of covering its buttons. */}
    <GlobalStyles styles={{ '.MuiSnackbar-root': { bottom: '76px !important' } }}/>
    {full && <GlobalStyles styles={{ '#root': { visibility: 'hidden' }, '.norm-workspace, .MuiSnackbar-root': { visibility: 'visible' }, body: { overflow: 'hidden' } }}/>}
    {children}
  </Box>;
}
/** One row of controls inside the workspace. */
export function Bar({ children, tint, label }: { children: ReactNode; tint?: boolean; label?: string }) {
  return <Stack direction="row" role={label ? 'toolbar' : undefined} aria-label={label} alignItems="center" flexWrap="wrap" columnGap={1} rowGap={.75}
    sx={{ px: 1.25, py: .625, borderBottom: 1, borderColor: 'divider', flex: 'none', minWidth: 0, ...(tint && { bgcolor: 'primary.light' }) }}>{children}</Stack>;
}
export const Gap = () => <Box sx={{ flex: 1, minWidth: 0 }}/>;

export interface Figure { label: string; value: ReactNode; tone?: Tone; hint?: string; selected?: boolean; onClick?: () => void }
/** Key figures on one line. A figure with an action filters the table below. */
export function Figures({ items, label }: { items: Figure[]; label: string }) {
  return <Stack direction="row" aria-label={label} role="group" flexWrap="wrap" alignItems="center" columnGap={.5} rowGap={.25} sx={{ minWidth: 0 }}>
    {items.map(item => {
      const content = <><Box component="strong" sx={{ fontSize: 14, fontVariantNumeric: 'tabular-nums', color: item.tone ? tones[item.tone].text : 'text.primary' }}>{item.value}</Box>
        <Box component="span" sx={{ fontSize: 12.5, color: 'text.secondary' }}>{item.label}</Box></>;
      const look = { display: 'inline-flex', alignItems: 'baseline', gap: .6, px: 1, py: .375, borderRadius: 1, whiteSpace: 'nowrap', fontFamily: 'inherit' } as const;
      return item.onClick ? <ButtonBase key={item.label} title={item.hint} aria-pressed={item.selected} onClick={item.onClick} sx={{ ...look, border: 1, borderColor: item.selected ? 'primary.main' : 'divider', bgcolor: item.selected ? 'primary.light' : undefined, '&:hover': { bgcolor: 'action.hover' } }}>{content}</ButtonBase>
        : <Box key={item.label} title={item.hint} sx={look}>{content}</Box>;
    })}
  </Stack>;
}

const viewLabels: Record<NormViewId, string> = { basic: 'Cơ bản', technical: 'Kỹ thuật', cost: 'Chi phí', check: 'Kiểm tra', use: 'Mua hàng' };
/** Open groups, the chosen view, and the columns and widths of one tree table. Each view remembers its own columns. */
export function useNormTable(id: string, columns: NormColumn[], views: NormViewId[]) {
  const [collapsed, setCollapsed] = useState<ReadonlySet<string>>(new Set());
  const [kept, setView] = useKept<NormViewId>(id + '.view', 'basic');
  const view = views.includes(kept) ? kept : 'basic';
  const [choices, setChoices] = useState<Partial<Record<NormViewId, string[]>>>({});
  const [widths, setWidths] = useState(() => readWidths(id));
  const hidden = useMemo(() => new Set(choices[view] ?? readHidden(id + '.' + view) ?? columns.filter(column => !column.fixed && !column.views?.includes(view)).map(column => column.id)), [choices, view, id, columns]);
  const shown = useMemo(() => columns.filter(column => column.fixed || !hidden.has(column.id)), [columns, hidden]);
  const store = (next: Record<string, number>) => { setWidths(next); writeWidths(id, next); };
  return { collapsed, setCollapsed, shown, widths, view, resize: (column: string, width: number) => store({ ...widths, [column]: width }),
    toggle: (key: string) => setCollapsed(current => { const next = new Set(current); if (!next.delete(key)) next.add(key); return next; }),
    switcher: <ToggleButtonGroup exclusive size="small" value={view} aria-label="Chế độ xem cột" onChange={(_, next: NormViewId | null) => { if (next) setView(next); }} sx={{ '& .MuiToggleButton-root': { px: 1.25, py: .5, fontSize: 13 } }}>
      {views.map(item => <ToggleButton key={item} value={item}>{viewLabels[item]}</ToggleButton>)}</ToggleButtonGroup>,
    tools: <TableTools label="định mức" columns={columns.filter(column => !column.fixed)} hidden={hidden} onHidden={next => { setChoices(current => ({ ...current, [view]: next })); writeHidden(id + '.' + view, next); }}>
      <Divider sx={{ my: .75 }}/><Button size="small" disabled={!Object.keys(widths).length} onClick={() => store({})}>Đặt lại độ rộng cột</Button></TableTools> };
}

/** Whether the tree of work items is open. Small screens and record drawers start without it. */
export function useTreePanel(page = true) {
  const wide = useMediaQuery('(min-width:1200px)', { noSsr: true });
  const [open, setOpen] = useKept<boolean | undefined>(page ? 'norm.tree' : 'norm.tree.record', undefined);
  const shown = open ?? (page && wide);
  return { shown, button: <ToolButton label={shown ? 'Ẩn cây hạng mục' : 'Hiện cây hạng mục'} path="M4 5h6M4 5v14h6M4 12h6M13 5h7M13 12h7M13 19h7" pressed={shown} onClick={() => setOpen(!shown)}/> };
}

/** Work items with their number of lines. Choosing one shows only its lines; a dragged line can be dropped on it. */
export function NormTree({ content, scope, choose, wrong, fresh, editor, add }: {
  content: NormContent; scope: string; choose: (key: string) => void; wrong?: (line: NormLine) => boolean; /** Lines whose code still has to be created. */ fresh?: (line: NormLine) => boolean; editor?: NormGridEditor; add?: () => void;
}) {
  const [closed, setClosed] = useState<ReadonlySet<string>>(new Set());
  const [over, setOver] = useState<string>();
  const rows = useMemo(() => arrange(content, closed).flatMap(row => row.kind === 'group' ? [row] : []), [content, closed]);
  const parents = useMemo(() => new Set(content.groups.map(group => group.parent)), [content.groups]);
  const entry = (key: string, label: ReactNode, title: string, lines: NormLine[], depth: number, more?: ReactNode, row?: (typeof rows)[number]) => {
    const errors = wrong ? lines.filter(wrong).length : 0;
    const waiting = fresh ? lines.filter(fresh).length : 0;
    const state = [errors && number(errors) + ' dòng cần sửa', waiting && number(waiting) + ' dòng có mã mới'].filter(Boolean).join(', ');
    const inside = row?.group && parents.has(key);
    return <Box component="li" key={key} onContextMenu={row && editor && !editor.disabled ? event => { event.preventDefault(); editor.menu(row, { left: event.clientX, top: event.clientY }); } : undefined}
      draggable={Boolean(editor && row?.group && !editor.disabled)} onDragStart={event => { if (!editor?.dragged || !row?.group) return; editor.dragged.current = key; event.dataTransfer.effectAllowed = 'move'; event.dataTransfer.setData('text/plain', title); }}
      onDragEnd={() => { if (editor?.dragged) editor.dragged.current = ''; setOver(undefined); }}
      onDragOver={(event: DragEvent) => { if (!row || !editor?.dragged?.current || editor.dragged.current === key) return; event.preventDefault(); if (over !== key) setOver(key); }} onDragLeave={() => { if (over === key) setOver(undefined); }}
      onDrop={event => { if (!row || !editor?.dragged?.current) return; event.preventDefault(); editor.drop(editor.dragged.current, row, 'inside'); editor.dragged.current = ''; setOver(undefined); }}
      sx={{ display: 'flex', alignItems: 'center', pl: .5 + depth * 1.5, pr: .5, borderRadius: 1, bgcolor: scope === key ? 'primary.light' : undefined, outline: over === key ? 2 : 0, outlineColor: 'primary.main', outlineOffset: -2, '&:hover': { bgcolor: scope === key ? 'primary.light' : 'action.hover' }, '& .more': { width: 0, overflow: 'hidden' }, '&:hover .more, & .more:focus': { width: 24 } }}>
      {inside ? <ButtonBase aria-label={(closed.has(key) ? 'Mở nhánh ' : 'Thu gọn nhánh ') + title} aria-expanded={!closed.has(key)} onClick={() => setClosed(current => { const next = new Set(current); if (!next.delete(key)) next.add(key); return next; })}
        sx={{ width: 24, height: 28, borderRadius: 1, flex: 'none', color: 'text.secondary', '& svg': { width: 16, transform: closed.has(key) ? undefined : 'rotate(90deg)' } }}><ProcurementIcon path="m9 6 6 6-6 6"/></ButtonBase> : <Box sx={{ width: 24, flex: 'none' }}/>}
      <ButtonBase aria-current={scope === key || undefined} title={title} onClick={() => choose(key)} sx={{ flex: 1, minWidth: 0, minHeight: 30, justifyContent: 'flex-start', gap: .75, textAlign: 'left', borderRadius: 1 }}>
        <Typography component="span" noWrap sx={{ flex: 1, minWidth: 0, fontSize: 13, fontWeight: scope === key || !depth ? 600 : 400, color: scope === key ? 'primary.dark' : undefined }}>{label}</Typography>
        {state && <Box component="span" title={state} aria-label={state} role="img" sx={{ width: 7, height: 7, borderRadius: '50%', bgcolor: errors ? 'error.main' : tones.warning.fill, flex: 'none' }}/>}
        <Typography component="span" variant="caption" color="text.secondary" sx={{ fontVariantNumeric: 'tabular-nums', minWidth: 26, textAlign: 'right', pr: .5 }}>{number(lines.length)}</Typography>
      </ButtonBase>{more}
    </Box>;
  };
  return <Box component="nav" aria-label="Cây hạng mục" sx={{ width: { xs: '100%', md: 236, xl: 276 }, maxHeight: { xs: 200, md: 'none' }, flex: 'none', display: 'flex', flexDirection: 'column', minHeight: 0, borderRight: { md: 1 }, borderBottom: { xs: 1, md: 0 }, borderColor: { xs: 'divider', md: 'divider' } }}>
    <Stack direction="row" alignItems="center" sx={{ height: 34, pl: 1.25, pr: .5, flex: 'none', borderBottom: 1, borderColor: 'divider', bgcolor: 'background.default' }}>
      <Typography component="h3" sx={{ fontSize: 12.5, fontWeight: 600, color: 'text.secondary', flex: 1 }}>Hạng mục</Typography>
      {add && <ButtonBase aria-label="Thêm hạng mục hoặc nhóm con" title="Thêm hạng mục hoặc nhóm con" disabled={editor?.disabled} onClick={add} sx={{ width: 28, height: 28, borderRadius: 1, color: 'primary.main', '&:hover': { bgcolor: 'action.hover' } }}><ProcurementIcon path="M12 5v14M5 12h14"/></ButtonBase>}
    </Stack>
    <Box component="ul" sx={{ listStyle: 'none', m: 0, p: .5, overflow: 'auto', flex: 1, minHeight: 0, scrollbarWidth: 'thin' }}>
      {entry('', 'Tất cả hạng mục', 'Tất cả hạng mục', content.lines, 0)}
      {rows.map(row => entry(row.key, row.group ? groupLabel(row.group) : unclassified, row.group ? groupLabel(row.group) : unclassified, row.lines, row.depth,
        editor && row.group && <ButtonBase className="more" aria-label={'Thao tác với nhánh ' + groupLabel(row.group)} aria-haspopup="menu" disabled={editor.disabled}
          onClick={event => { const spot = event.currentTarget.getBoundingClientRect(); editor.menu(row, { left: spot.left, top: spot.bottom }); }} sx={{ height: 28, borderRadius: 1, flex: 'none', color: 'text.secondary' }}><ProcurementIcon path="M12 5h.01M12 12h.01M12 19h.01"/></ButtonBase>, row))}
    </Box>
  </Box>;
}
