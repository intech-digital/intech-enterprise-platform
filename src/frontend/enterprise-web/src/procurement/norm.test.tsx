import { describe, expect, it, vi } from 'vitest';
import { act, fireEvent, render, screen, within } from '@testing-library/react';
import { arrange, canNest, contractGap, dissolveGroup, emptyNormLine, groupCodes, groupPaths, issuesByLine, matcher, moveGroup, moveLines, readQuantity, renumber, stepGroup, stepLine, suggestNumber, totalsByCode, type NormContent, type NormIssue, type NormLine } from './normModel';
import { editCell, pasteCells } from './NormDraft';
import { NormGrid, normColumns, type NormGridEditor } from './NormGrid';
import { mergeTaken, type NormOption } from './NormAllocation';

const line = (key: string, group: string | null, more: Partial<NormLine> = {}): NormLine => ({ ...emptyNormLine(group), key, code: key, unit: 'Cái', quantity: 1, materialId: 'm-' + (more.code ?? key), ...more });
const content: NormContent = {
  groups: [{ key: 'I', parent: null, number: 'I', name: 'Chống sét' }, { key: 'I1', parent: 'I', number: 'I.1', name: 'Thoát sét' }, { key: 'II', parent: null, number: 'II', name: 'Tiếp địa' }],
  lines: [line('A', 'I'), line('B', 'I1'), line('C', 'I'), line('D', 'II'), line('E', null)],
};
const order = (value: NormContent) => arrange(value, new Set()).map(row => row.key);

describe('norm structure', () => {
  it('lists unclassified lines first, then lines before subgroups', () => {
    expect(order(content)).toEqual(['Chưa phân loại', 'E', 'I', 'A', 'C', 'I1', 'B', 'II', 'D']);
    expect(arrange(content, new Set(['I'])).map(row => row.key)).toEqual(['Chưa phân loại', 'E', 'I', 'II', 'D']);
    expect(arrange(content, new Set(), row => row.key === 'B').map(row => row.key)).toEqual(['I', 'I1', 'B']);
  });
  it('moves lines one step, across a filter, and between groups without losing any', () => {
    expect(order(stepLine(content, 'C', -1))).toEqual(['Chưa phân loại', 'E', 'I', 'C', 'A', 'I1', 'B', 'II', 'D']);
    expect(stepLine(content, 'A', -1)).toBe(content);
    const many = { ...content, lines: ['1', '2', '3', '4'].map(key => line(key, 'I')) };
    // With only 1 and 4 on screen, one step up puts 4 before 1, not between hidden lines.
    expect(stepLine(many, '4', -1, row => row.key === '1' || row.key === '4').lines.map(row => row.key)).toEqual(['4', '1', '2', '3']);
    const moved = moveLines(content, new Set(['A', 'E']), 'II', 'D');
    expect(order(moved)).toEqual(['I', 'C', 'I1', 'B', 'II', 'A', 'E', 'D']);
    expect(moved.lines.map(row => row.key).sort()).toEqual(['A', 'B', 'C', 'D', 'E']);
  });
  it('orders and nests groups but never inside themselves or deeper than six levels', () => {
    expect(order(stepGroup(content, 'II', -1)).filter(key => key.startsWith('I'))).toEqual(['II', 'I', 'I1']);
    expect(moveGroup(content, 'I', 'I1')).toBe(content);
    expect(groupPaths(moveGroup(content, 'II', 'I1').groups).get('II')).toBe('I. Chống sét / I.1. Thoát sét / II. Tiếp địa');
    const deep = Array.from({ length: 6 }, (_, index) => ({ key: String(index), parent: index ? String(index - 1) : null, number: null, name: 'Cấp ' + index }));
    expect(canNest([...deep, { key: 'x', parent: null, number: null, name: 'x' }], 'x', '5')).toBe(false);
    expect(canNest([...deep, { key: 'x', parent: null, number: null, name: 'x' }], 'x', '4')).toBe(true);
  });
  it('keeps material when a group is removed and numbers lines per group', () => {
    const next = dissolveGroup(content, 'I');
    expect(next.lines).toHaveLength(5);
    expect(next.groups.find(group => group.key === 'I1')?.parent).toBeNull();
    expect(renumber(content).lines.map(row => row.number)).toEqual(['1', '1', '2', '1', '1']);
  });
  it('shows one branch when it is chosen in the tree', () => {
    expect(arrange(content, new Set(), undefined, 'I').map(row => row.key)).toEqual(['I', 'A', 'C', 'I1', 'B']);
  });
  it('suggests the next number in the style of the group before it', () => {
    expect(suggestNumber(content.groups, null)).toBe('III');
    expect(suggestNumber(content.groups, 'I')).toBe('I.2');
    expect(suggestNumber(content.groups, 'II')).toBe('II.1');
    expect(suggestNumber([], null)).toBe('I');
  });
  it('asks for one code however many lines use it, and keeps units apart', () => {
    const issue = (key: string, code: string) => ({ key, code, severity: 'error' }) as NormIssue;
    const rows = [line('1', 'I', { code: 'X' }), line('2', 'II', { code: 'x ' }), line('3', 'II', { code: 'X', unit: 'm' }), line('4', 'I', { code: 'Y' }), line('5', 'I', { code: 'Z' })];
    const groups = groupCodes(rows, issuesByLine([issue('1', 'unknown_material'), issue('2', 'unknown_material'), issue('3', 'unknown_material'), issue('4', 'code_pending')]));
    expect(groups.map(row => [row.code, row.unit, row.state, row.lines.length])).toEqual([['X', 'Cái', 'missing', 2], ['X', 'm', 'missing', 1], ['Y', 'Cái', 'pending', 1], ['Z', 'Cái', 'linked', 1]]);
  });
  it('searches without accents across code, brand and group', () => {
    const paths = groupPaths(content.groups);
    expect(content.lines.filter(matcher('thoat set', paths)!).map(row => row.key)).toEqual(['B']);
    expect(matcher('  ', paths)).toBeUndefined();
  });
});

describe('norm quantities', () => {
  it('separates numbers, words and blanks', () => {
    expect(readQuantity('1.234,5')).toEqual({ value: 1234.5, text: null });
    expect(readQuantity('0.125')).toEqual({ value: 0.125, text: null });
    expect(readQuantity('0')).toEqual({ value: 0, text: null });
    expect(readQuantity('')).toEqual({ value: null, text: null });
    expect(readQuantity('Lot phụ kiện')).toEqual({ value: null, text: 'Lot phụ kiện' });
    expect(readQuantity('-3')).toBeUndefined();
    expect(readQuantity('1,2,3')).toBeUndefined();
  });
  it('only compares numbers and adds up only the same unit', () => {
    expect(contractGap(line('A', null, { contractQuantity: 0, quantity: 3 }))).toBe(3);
    expect(contractGap(line('A', null, { contractQuantity: null, contractText: 'Lot', quantity: 3 }))).toBeNull();
    const rows = totalsByCode([line('1', 'I', { code: 'X', quantity: 0.1 }), line('2', 'II', { code: 'x', quantity: 0.2 }), line('3', 'II', { code: 'X', quantity: 5, unit: 'm' }), line('4', 'II', { code: 'X', quantity: null, quantityText: 'Lot' })],
      { visible: true, lines: { 1: { pending: 0, approved: 0.1, ordered: 0, received: 0, requested: 0.1 } }, unallocated: {} });
    expect(rows.map(row => [row.unit, row.lines.length, row.quantity, row.texts, row.requested, row.remaining])).toEqual([['Cái', 3, 0.3, ['Lot'], 0.1, 0.2], ['m', 1, 5, [], 0, 5]]);
  });
  it('edits a cell or says why not', () => {
    const row = line('A', null, { unit: 'm2' });
    expect(editCell(row, 'contract', '80 m²')).toMatchObject({ contractQuantity: 80, contractText: '80 m²' });
    expect(editCell(row, 'contract', '80 bộ')).toMatchObject({ contractQuantity: null, contractText: '80 bộ' });
    expect(editCell(row, 'price', 'Lot')).toBe('Nhập đơn giá là số không âm.');
    expect(editCell(row, 'number', 'x'.repeat(41))).toContain('40');
  });
  it('pastes a block, adds missing rows and leaves approved codes alone', () => {
    const columns = normColumns({ price: false });
    const result = pasteCells(content, [content.lines[0], content.lines[2]], columns, content.lines[0], 'code', [['NEW', 'Tên 1'], ['C2', 'Tên 2'], ['C3', 'Tên 3']], row => row.key === 'A');
    const rows = result.content.lines.filter(row => row.group === 'I');
    expect(rows.map(row => [row.code, row.description])).toEqual([['A', 'Tên 1'], ['C2', 'Tên 2'], ['C3', 'Tên 3']]);
    expect(rows[1].materialId).toBeNull();
    expect(result.skipped).toBe(1);
  });
  it('merges norm lines into one purchase line only with equal characteristics', () => {
    const option = (key: string, specification: string | null) => ({ option: { key, materialId: 'm', unit: 'Cái', specification, brand: null, origin: null } as NormOption, quantity: '1' });
    expect(mergeTaken([option('1', 'D16'), option('2', 'd 16'), option('3', 'D20')], true).map(rows => rows.length)).toEqual([2, 1]);
    expect(mergeTaken([option('1', 'D16'), option('2', 'D16')], false)).toHaveLength(2);
    // The same code and specification can still name two goods, such as 1x2.5 and 1x1.5 cable.
    const named = (key: string, name: string) => { const row = option(key, 'C-1x2c5'); return { ...row, option: { ...row.option, name } }; };
    expect(mergeTaken([named('1', 'Cáp 1x2.5mm2'), named('2', 'Cáp 1x1.5mm2')], true)).toHaveLength(2);
  });
});

describe('norm grid', () => {
  const editor = (): NormGridEditor => ({ selected: new Set(), select: vi.fn(), change: vi.fn(), paste: vi.fn(), step: vi.fn(), drop: vi.fn(), menu: vi.fn(), rename: vi.fn(), refuse: vi.fn() });
  const show = (tools?: NormGridEditor, value = content) => render(<NormGrid title="Định mức" rows={arrange(value, new Set())} columns={normColumns({ price: false })} collapsed={new Set()} toggle={() => undefined} summary={rows => rows.length + ' dòng'} editor={tools}/>);
  it('edits by keyboard and moves to the next line', () => {
    const tools = editor();
    show(tools);
    const cell = document.querySelector<HTMLElement>('[data-row="A"] [data-column="quantity"]')!;
    act(() => cell.focus());
    fireEvent.keyDown(cell, { key: '7' });
    const input = screen.getByRole('textbox', { name: 'KL BVTC được duyệt · A' });
    expect(input).toHaveValue('7');
    fireEvent.change(input, { target: { value: '75' } });
    fireEvent.keyDown(input, { key: 'Enter' });
    expect(tools.change).toHaveBeenCalledWith(content.lines[0], 'quantity', '75');
    expect(document.activeElement?.closest('tr')).toHaveAttribute('data-row', 'C');
    fireEvent.keyDown(document.activeElement!, { key: 'ArrowUp', altKey: true });
    expect(tools.step).toHaveBeenCalledWith(expect.objectContaining({ key: 'C' }), -1);
  });
  it('picks a range with Shift, from the keyboard too', () => {
    const tools = editor();
    show(tools);
    fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn A' }));
    expect(tools.select).toHaveBeenLastCalledWith(['A'], true);
    fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn B' }), { shiftKey: true });
    expect(tools.select).toHaveBeenLastCalledWith(['A', 'C', 'B'], true);
    fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn mọi dòng của II. Tiếp địa' }));
    expect(tools.select).toHaveBeenLastCalledWith(['D'], true);
    const cell = document.querySelector<HTMLElement>('[data-row="A"] [data-column="quantity"]')!;
    act(() => cell.focus());
    fireEvent.keyDown(cell, { key: 'ArrowDown', shiftKey: true });
    expect(tools.select).toHaveBeenLastCalledWith(['A', 'C'], true);
  });
  it('opens the same actions from the right button and from the row button', () => {
    const tools = editor();
    show(tools);
    const cell = document.querySelector<HTMLElement>('[data-row="A"] [data-column="quantity"]')!;
    fireEvent.contextMenu(cell, { clientX: 40, clientY: 50 });
    expect(tools.menu).toHaveBeenLastCalledWith(expect.objectContaining({ key: 'A' }), { left: 40, top: 50 });
    fireEvent.click(screen.getByRole('button', { name: 'Thao tác với D' }));
    expect(tools.menu).toHaveBeenLastCalledWith(expect.objectContaining({ key: 'D' }), expect.anything());
  });
  it('cancels with Escape and keeps a refused value open', () => {
    const tools = { ...editor(), change: vi.fn(() => 'Nhập số không âm.') };
    show(tools);
    const cell = document.querySelector<HTMLElement>('[data-row="A"] [data-column="quantity"]')!;
    act(() => cell.focus());
    fireEvent.keyDown(cell, { key: 'Enter' });
    fireEvent.change(screen.getByRole('textbox'), { target: { value: '-1' } });
    fireEvent.keyDown(screen.getByRole('textbox'), { key: 'Enter' });
    expect(screen.getByRole('alert')).toHaveTextContent('Nhập số không âm.');
    fireEvent.keyDown(screen.getByRole('textbox'), { key: 'Escape' });
    expect(screen.queryByRole('textbox')).toBeNull();
  });
  it('renders only a window of a long list and announces the full size', () => {
    show(undefined, { groups: [], lines: Array.from({ length: 2000 }, (_, index) => line('L' + index, null)) });
    const table = screen.getByRole('treegrid', { name: 'Định mức' });
    expect(table).toHaveAttribute('aria-rowcount', '2002');
    expect(within(table).getAllByRole('row').length).toBeLessThan(60);
  });
});
