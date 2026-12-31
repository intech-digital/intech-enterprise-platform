/** Norm content and the operations on it. Order in the arrays is the stored order; a line belongs to one group and keeps its key between revisions. */
export interface NormGroup { key: string; parent: string | null; number: string | null; name: string; note?: string | null }
export interface NormLine {
  key: string; group: string | null; materialId: string | null; code: string; unit: string | null; quantity: number | null;
  number: string | null; description: string | null; specification: string | null; brand: string | null; origin: string | null; category: string | null;
  contractQuantity: number | null; contractText: string | null; quantityText: string | null; price: number | null; note: string | null; sourceRow: number | null;
  pricer?: string | null; amount?: number | null; legacyCode?: string | null;
}
export interface NormContent { groups: NormGroup[]; lines: NormLine[] }
export interface NormUse { pending: number; approved: number; ordered: number; received: number; requested: number }
export interface NormUsage { visible: boolean; lines?: Record<string, NormUse>; unallocated?: Record<string, NormUse> }
export interface NormIssue { key: string | null; row: number | null; code: string; severity: 'error' | 'warning'; value: string | null }

export const maxDepth = 6;
export const unclassified = 'Chưa phân loại';
export const groupLabel = (group: NormGroup) => group.number?.trim() ? group.number.trim() + '. ' + group.name : group.name;
export const emptyNormLine = (group: string | null): NormLine => ({ key: crypto.randomUUID(), group, materialId: null, code: '', unit: null, quantity: null, number: null,
  description: null, specification: null, brand: null, origin: null, category: null, contractQuantity: null, contractText: null, quantityText: null, price: null, note: null, sourceRow: null });

export function groupPaths(groups: NormGroup[]) {
  const byKey = new Map(groups.map(group => [group.key, group]));
  const paths = new Map<string, string>();
  const path = (group: NormGroup): string => {
    const known = paths.get(group.key);
    if (known !== undefined) return known;
    const parent = group.parent ? byKey.get(group.parent) : undefined;
    const value = (parent ? path(parent) + ' / ' : '') + groupLabel(group);
    paths.set(group.key, value);
    return value;
  };
  groups.forEach(path);
  return paths;
}

const endOf = <T>(items: T[], belongs: (item: T) => boolean) => {
  for (let index = items.length - 1; index >= 0; index--) if (belongs(items[index])) return index + 1;
  return items.length;
};
const children = (groups: NormGroup[]) => {
  const map = new Map<string | null, NormGroup[]>();
  for (const group of groups) map.set(group.parent, [...map.get(group.parent) ?? [], group]);
  return map;
};

export type NormRow = { kind: 'group'; key: string; group: NormGroup | null; depth: number; lines: NormLine[]; first: boolean; last: boolean }
  | { kind: 'line'; key: string; line: NormLine; depth: number };

/** Groups and lines in reading order. Lines of a group come before its subgroups, as in the exported sheet. `shows` keeps matching lines and the groups above them; `within` keeps one group and everything inside it. */
export function arrange({ groups, lines }: NormContent, collapsed: ReadonlySet<string>, shows?: (line: NormLine) => boolean, within?: string): NormRow[] {
  const nested = children(groups);
  const own = new Map<string | null, NormLine[]>();
  for (const line of lines) {
    if (shows && !shows(line)) continue;
    const list = own.get(line.group);
    if (list) list.push(line); else own.set(line.group, [line]);
  }
  const rows: NormRow[] = [];
  const all = (group: NormGroup): NormLine[] => [...own.get(group.key) ?? [], ...(nested.get(group.key) ?? []).flatMap(all)];
  const loose = own.get(null) ?? [];
  if (loose.length && (!within || within === unclassified)) {
    rows.push({ kind: 'group', key: unclassified, group: null, depth: 0, lines: loose, first: true, last: true });
    if (!collapsed.has(unclassified)) loose.forEach(line => rows.push({ kind: 'line', key: line.key, line, depth: 1 }));
  }
  const walk = (parent: string | null, depth: number, only?: string) => (nested.get(parent) ?? []).forEach((group, index, siblings) => {
    if (only && group.key !== only) return;
    const inside = all(group);
    if (shows && !inside.length) return;
    rows.push({ kind: 'group', key: group.key, group, depth, lines: inside, first: index === 0, last: index === siblings.length - 1 });
    if (collapsed.has(group.key)) return;
    (own.get(group.key) ?? []).forEach(line => rows.push({ kind: 'line', key: line.key, line, depth: depth + 1 }));
    walk(group.key, depth + 1);
  });
  if (!within) walk(null, 0);
  else if (within !== unclassified) walk(groups.find(group => group.key === within)?.parent ?? null, 0, within);
  return rows;
}

const roman = (value: number) => ([[10, 'X'], [9, 'IX'], [5, 'V'], [4, 'IV'], [1, 'I']] as const).reduce((text, [size, mark]) => { while (value >= size) { text += mark; value -= size; } return text; }, '');
/** The number that follows the last group beside it: I, II → III; II.1 → II.2; the first group inside II → II.1. Only a suggestion. */
export function suggestNumber(groups: NormGroup[], parent: string | null): string {
  const last = groups.filter(group => group.parent === parent && group.number?.trim()).at(-1)?.number?.trim();
  if (!last) {
    const above = groups.find(group => group.key === parent)?.number?.trim();
    return parent ? above ? above + '.1' : '' : groups.some(group => !group.parent) ? '' : 'I';
  }
  for (let value = 1; value < 50; value++) if (roman(value) === last.toUpperCase()) return roman(value + 1);
  const counted = /^(.*?)(\d+)$/.exec(last);
  return counted ? counted[1] + (Number(counted[2]) + 1) : '';
}

/** Puts lines into a group, before a line of that group or at its end. */
export function moveLines(content: NormContent, keys: ReadonlySet<string>, group: string | null, before?: string): NormContent {
  const moved = content.lines.filter(line => keys.has(line.key)).map(line => line.group === group ? line : { ...line, group });
  const rest = content.lines.filter(line => !keys.has(line.key));
  let index = before ? rest.findIndex(line => line.key === before) : -1;
  if (index < 0) index = endOf(rest, line => line.group === group);
  return { ...content, lines: [...rest.slice(0, index), ...moved, ...rest.slice(index)] };
}

/** One step up or down among the lines that are on screen, so a filtered list moves the way it looks. */
export function stepLine(content: NormContent, key: string, step: -1 | 1, shows: (line: NormLine) => boolean = () => true): NormContent {
  const line = content.lines.find(item => item.key === key);
  if (!line) return content;
  const siblings = content.lines.filter(item => item.group === line.group && (item.key === key || shows(item)));
  const other = siblings[siblings.indexOf(line) + step];
  if (!other) return content;
  const rest = content.lines.filter(item => item.key !== key);
  const index = rest.indexOf(other) + (step > 0 ? 1 : 0);
  return { ...content, lines: [...rest.slice(0, index), line, ...rest.slice(index)] };
}

const depthOf = (groups: NormGroup[], key: string | null) => {
  const byKey = new Map(groups.map(group => [group.key, group]));
  let depth = 0;
  for (let at = key; at; at = byKey.get(at)?.parent ?? null) depth++;
  return depth;
};
export function descendants(groups: NormGroup[], key: string): Set<string> {
  const found = new Set([key]);
  const nested = children(groups);
  const add = (parent: string) => nested.get(parent)?.forEach(group => { found.add(group.key); add(group.key); });
  add(key);
  return found;
}
const heightOf = (groups: NormGroup[], key: string): number => 1 + Math.max(0, ...groups.filter(group => group.parent === key).map(group => heightOf(groups, group.key)));

export const canNest = (groups: NormGroup[], key: string, parent: string | null) =>
  (!parent || !descendants(groups, key).has(parent)) && depthOf(groups, parent) + heightOf(groups, key) <= maxDepth;
export const canAddInside = (groups: NormGroup[], parent: string) => depthOf(groups, parent) < maxDepth;

export function moveGroup(content: NormContent, key: string, parent: string | null, before?: string): NormContent {
  const group = content.groups.find(item => item.key === key);
  if (!group || before === key || !canNest(content.groups, key, parent)) return content;
  const rest = content.groups.filter(item => item.key !== key);
  let index = before ? rest.findIndex(item => item.key === before) : -1;
  if (index < 0) index = endOf(rest, item => item.parent === parent);
  return { ...content, groups: [...rest.slice(0, index), { ...group, parent }, ...rest.slice(index)] };
}
export function stepGroup(content: NormContent, key: string, step: -1 | 1): NormContent {
  const group = content.groups.find(item => item.key === key);
  if (!group) return content;
  const siblings = content.groups.filter(item => item.parent === group.parent);
  const other = siblings[siblings.indexOf(group) + step];
  if (!other) return content;
  const rest = content.groups.filter(item => item.key !== key);
  const index = rest.indexOf(other) + (step > 0 ? 1 : 0);
  return { ...content, groups: [...rest.slice(0, index), group, ...rest.slice(index)] };
}
/** Removing a group never removes material: its lines and subgroups go to the group above. */
export function dissolveGroup(content: NormContent, key: string): NormContent {
  const parent = content.groups.find(group => group.key === key)?.parent ?? null;
  return {
    groups: content.groups.filter(group => group.key !== key).map(group => group.parent === key ? { ...group, parent } : group),
    lines: content.lines.map(line => line.group === key ? { ...line, group: parent } : line),
  };
}
/** Numbers the lines 1, 2, 3… inside each group. Only on request, because the source document has its own numbering. */
export function renumber(content: NormContent): NormContent {
  const next = new Map<string | null, number>();
  return { ...content, lines: content.lines.map(line => {
    const value = (next.get(line.group) ?? 0) + 1;
    next.set(line.group, value);
    return { ...line, number: String(value) };
  }) };
}

export const plain = (text: string) => text.normalize('NFD').replace(/\p{Mark}/gu, '').replace(/[đĐ]/g, 'd').toLowerCase();
export function matcher(search: string, paths: Map<string, string>) {
  const words = plain(search).split(/\s+/).filter(Boolean);
  if (!words.length) return undefined;
  return (line: NormLine) => {
    const text = plain([line.code, line.description, line.specification, line.brand, line.origin, line.category, line.unit, line.note, line.legacyCode,
      line.group && paths.get(line.group)].filter(Boolean).join(' '));
    return words.every(word => text.includes(word));
  };
}

/** Contract and approved quantities are only compared when both are numbers. */
export const contractGap = (line: NormLine) => line.contractQuantity == null || line.quantity == null ? null : clean(line.quantity - line.contractQuantity);
/** Removes binary rounding noise such as 0.30000000000000004. */
export const clean = (value: number) => Number(value.toPrecision(15));
export const lineAmount = (line: NormLine) => line.amount ?? (line.quantity == null || line.price == null ? null : clean(line.quantity * line.price));
export const remaining = (line: NormLine, use?: NormUse) => line.quantity == null ? null : clean(line.quantity - (use?.requested ?? 0));
export const sum = (values: (number | null | undefined)[]) => {
  const known = values.filter((value): value is number => value != null);
  return known.length ? clean(known.reduce((total, value) => total + value, 0)) : null;
};

const compact = (text: string | null) => (text ?? '').replace(/\s+/g, '').normalize().toUpperCase();
export const unitKey = (unit: string | null) => compact(unit).replace(/²/g, '2').replace(/³/g, '3');
/** The line with another material. The text of the old material goes with it, unless it is kept on purpose. */
export function withMaterial(line: NormLine, material: { id: string | null; code: string; name: string; unit: string | null }, keepText = false): NormLine {
  if (material.id && line.materialId === material.id) return line;
  const same = line.code.trim().toUpperCase() === material.code.toUpperCase();
  const keep = keepText || same;
  const own = keep || !line.code.trim();
  return { ...line, materialId: material.id, code: material.code, unit: material.unit ?? line.unit, description: keep ? line.description ?? material.name : material.name,
    specification: own ? line.specification : null, brand: own ? line.brand : null, origin: own ? line.origin : null, price: null, amount: null };
}
export interface NormTotal {
  key: string; code: string; unit: string | null; description: string | null; lines: NormLine[]; groups: number; contract: number | null; quantity: number | null;
  /** Quantities written as text, such as "Lot". They stand beside the sum and never count as zero. */
  texts: string[]; blank: number; specifications: number; amount: number | null; unpriced: number; requested: number; unallocated: number; remaining: number | null;
}
/** One row per code and unit. Different units are never added together, and each row keeps the lines it came from. */
export function totalsByCode(lines: NormLine[], usage?: NormUsage): NormTotal[] {
  const rows = new Map<string, NormLine[]>();
  for (const line of lines) {
    const key = line.code.trim().toUpperCase() + '|' + unitKey(line.unit);
    rows.set(key, [...rows.get(key) ?? [], line]);
  }
  return [...rows].map(([key, same]) => {
    const requested = sum(same.map(line => usage?.lines?.[line.key]?.requested)) ?? 0;
    const unallocated = same[0].materialId ? usage?.unallocated?.[same[0].materialId]?.requested ?? 0 : 0;
    const quantity = sum(same.map(line => line.quantity));
    return { key, code: same[0].code, unit: same[0].unit, description: same[0].description, lines: same, groups: new Set(same.map(line => line.group)).size,
      contract: sum(same.map(line => line.contractQuantity)), quantity,
      texts: [...new Set(same.flatMap(line => line.quantity == null && line.quantityText ? [line.quantityText] : []))],
      blank: same.filter(line => line.quantity == null && !line.quantityText).length,
      specifications: new Set(same.map(line => compact(line.specification)).filter(Boolean)).size,
      amount: sum(same.map(lineAmount)), unpriced: same.filter(line => lineAmount(line) == null).length,
      requested: clean(requested + unallocated), unallocated, remaining: quantity == null ? null : clean(quantity - requested - unallocated) };
  });
}

/** Reads what a person types into a quantity cell: a number, words such as "Lot", or nothing. */
export function readQuantity(text: string): { value: number | null; text: string | null } | undefined {
  const typed = text.trim();
  if (!typed) return { value: null, text: null };
  const vietnamese = /^[1-9]\d{0,2}(?:\.\d{3})+(?:,\d+)?$|^\d+(?:,\d+)?$/.test(typed);
  const international = /^\d{1,3}(?:,\d{3}){2,}(?:\.\d+)?$|^\d+\.\d+$/.test(typed);
  if (vietnamese || international) {
    const value = Number(vietnamese ? typed.replace(/\./g, '').replace(',', '.') : typed.replace(/,/g, ''));
    return Number.isFinite(value) && value < 1e20 ? { value, text: null } : undefined;
  }
  return /^[-+]?[\d.,\s]+$/.test(typed) ? undefined : { value: null, text: typed };
}
const plainNumber = new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 16, useGrouping: false });
export const writeQuantity = (value: number | null, text: string | null) => text ?? (value == null ? '' : plainNumber.format(value));

export interface NormDetailData {
  revision: { id: string; revision: number; previousRevisionId: string | null; sourceNumber: string | null; recordedAt: string | null; changeReason: string | null;
    author: string | null; state: string; effective: boolean; latest: boolean; withdraw: { roundId: string; expectedVersion: number } | null };
  groups: NormGroup[];
  lines: { id: string; lineKey: string; groupKey: string | null; materialId: string | null; materialCode: string; number: string | null; unitSnapshot: string | null;
    quantity: number | null; descriptionSnapshot: string | null; specification: string | null; brand: string | null; origin: string | null; category: string | null;
    contractQuantity: number | null; contractQuantityText: string | null; quantityText: string | null; note: string | null; legacyCatalogCode?: string | null;
    referencePrice: number | null; amountSnapshot: number | null }[];
  rounds: { id: string; workflow: string; submittedAt: string; closedAt: string | null; author: string | null;
    steps: { position: number; role: string | null; name: string | null; outcome: string | null; reason: string | null; at: string | null }[] }[];
  signedRounds: string[]; signedBy: string[];
}
export const detailContent = (detail: NormDetailData): NormContent => ({ groups: detail.groups, lines: detail.lines.map(row => ({
  key: row.lineKey, group: row.groupKey, materialId: row.materialId, code: row.materialCode, unit: row.unitSnapshot, quantity: row.quantity, number: row.number,
  description: row.descriptionSnapshot, specification: row.specification, brand: row.brand, origin: row.origin, category: row.category,
  contractQuantity: row.contractQuantity, contractText: row.contractQuantityText, quantityText: row.quantityText, price: row.referencePrice,
  amount: row.amountSnapshot, note: row.note, sourceRow: null, legacyCode: row.legacyCatalogCode })) });

export const issueText: Record<string, string> = {
  missing_code: 'Thiếu mã vật tư', missing_unit: 'Thiếu đơn vị tính', unknown_material: 'Mã mới, chưa có trong thư viện', library_unit_mismatch: 'Mã này trong thư viện dùng ĐVT khác', unit_mismatch: 'Mã này trong danh mục dùng ĐVT khác',
  ambiguous_material: 'Có nhiều vật tư cùng mã', unknown_unit: 'Mã mới, ĐVT mới', code_pending: 'Mã mới, đang chờ duyệt cấp',
  missing_quantity: 'KL BVTC để trống', text_quantity: 'KL BVTC là chữ, không cộng vào tổng', text_contract_quantity: 'KL hợp đồng là chữ, không cộng vào tổng',
  contract_quantity_with_unit: 'KL hợp đồng ghi kèm đơn vị', code_unit_conflict: 'Cùng mã nhưng khác đơn vị tính', code_specification_conflict: 'Cùng mã nhưng khác quy cách',
  code_name_conflict: 'Cùng mã nhưng khác nội dung', quantity_unit_mismatch: 'Đơn vị ghi trong KL BVTC khác đơn vị tính',
  contract_quantity_unit_mismatch: 'Đơn vị ghi trong KL hợp đồng khác đơn vị tính', invalid_quantity: 'KL BVTC không hợp lệ', contract_invalid_quantity: 'KL hợp đồng không hợp lệ',
  invalid_price: 'Đơn giá không hợp lệ', amount_without_price: 'Có thành tiền nhưng thiếu đơn giá', line_without_text: 'Dòng không có nội dung',
  text_truncated: 'Nội dung quá dài, đã rút gọn', group_without_number: 'Nhóm không có số thứ tự', group_without_name: 'Nhóm không có tên', row_not_imported: 'Dòng không được nhập',
  contract_column_missing: 'Tệp không có cột KL theo HĐ, cột này để trống',
  workbook_project_mismatch: 'Mã dự án trong tệp khác dự án đang chọn',
};
export const describeIssue = (issue: NormIssue) => (issueText[issue.code] ?? issue.code) + (issue.value && !['unknown_material', 'code_pending'].includes(issue.code) ? ': ' + issue.value : '');

/** The cell a problem is about, so that it can be marked and opened for correction. */
const issueColumn: Record<string, string> = { missing_unit: 'unit', unit_mismatch: 'unit', library_unit_mismatch: 'unit', code_unit_conflict: 'unit', missing_quantity: 'quantity', text_quantity: 'quantity', invalid_quantity: 'quantity',
  quantity_unit_mismatch: 'quantity', text_contract_quantity: 'contract', contract_quantity_with_unit: 'contract', contract_invalid_quantity: 'contract', contract_quantity_unit_mismatch: 'contract',
  invalid_price: 'price', amount_without_price: 'price', code_name_conflict: 'description', line_without_text: 'description', text_truncated: 'description', code_specification_conflict: 'specification' };
/** A new code only has to be created. It is a step left to do, not a mistake in the norm. */
const newCodes = new Set(['unknown_material', 'unknown_unit', 'code_pending']);
export const isNewCode = (issue: NormIssue) => newCodes.has(issue.code);
export const mustFix = (issue: NormIssue) => issue.severity === 'error' && !isNewCode(issue);
/** The same code exists with another unit. The unit can be corrected, or a separate code created. */
export const isOtherUnit = (issue: NormIssue) => issue.code === 'unit_mismatch' || issue.code === 'library_unit_mismatch';
/** The shortest way to settle a problem on its own line. */
export const fixLabel = (issue: NormIssue) => isNewCode(issue) ? 'Tạo mã' : isOtherUnit(issue) ? issue.value && !issue.value.includes(',') ? 'Đổi sang ' + issue.value : 'Sửa ĐVT'
  : issue.code === 'missing_unit' ? 'Nhập ĐVT' : issue.code === 'missing_code' || issue.code === 'ambiguous_material' ? 'Chọn mã' : undefined;
export const columnOf = (code: string) => issueColumn[code] ?? 'code';
export function issuesByLine(issues: NormIssue[]) {
  const map = new Map<string, NormIssue[]>();
  for (const issue of issues) if (issue.key) { const same = map.get(issue.key); if (same) same.push(issue); else map.set(issue.key, [issue]); }
  return map;
}

/** Where a code stands: `missing` can be created, `pending` was requested earlier and can be created as well, `conflict` exists with another unit, `incomplete` lacks a code, a unit or a choice. */
export type CodeState = 'linked' | 'missing' | 'pending' | 'conflict' | 'incomplete';
const codeStates: Record<string, CodeState> = { unknown_material: 'missing', unknown_unit: 'missing', code_pending: 'pending', library_unit_mismatch: 'conflict', unit_mismatch: 'conflict', ambiguous_material: 'incomplete', missing_unit: 'incomplete', missing_code: 'incomplete' };
export interface CodeGroup { key: string; code: string; unit: string | null; state: CodeState; lines: NormLine[]; /** One line per different wording. */ names: NormLine[] }
/** One entry per code and unit, however many lines use it. Repeated lines are valid and never ask for a second code. */
export function groupCodes(lines: NormLine[], issues: Map<string, NormIssue[]>): CodeGroup[] {
  const found = new Map<string, CodeGroup>();
  for (const line of lines) {
    const state = issues.get(line.key)?.map(issue => codeStates[issue.code]).find(Boolean) ?? 'linked';
    const key = state + '|' + line.code.trim().toUpperCase() + '|' + unitKey(line.unit);
    const group = found.get(key);
    if (!group) { found.set(key, { key, code: line.code, unit: line.unit, state, lines: [line], names: [line] }); continue; }
    group.lines.push(line);
    if (!group.names.some(item => compact(item.description) === compact(line.description))) group.names.push(line);
  }
  return [...found.values()];
}
