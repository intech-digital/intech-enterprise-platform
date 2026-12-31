import { date } from './shared';
import { permits, query, type Project } from './api';
import type { StepState } from '../ui/progress';
import type { Tone } from '../ui/tokens';

export type Party = 'accounting' | 'records';
export type CheckStatus = 'have' | 'missing' | 'later' | 'none' | 'optional';
export interface OrderCheck { kind: string; name: string; party: Party; usual: boolean; needed: boolean | null; status: CheckStatus; ticked: boolean }
export interface OrderPaper {
  id: string; kind: string; kindName: string; party: Party; number: string | null; issuedOn: string | null; amount: number | null; note: string | null;
  version: number; recordedAt: string; recordedBy: string | null; files: number; state: string;
}
export interface SupplierOrder {
  proposalId: string; revisionId: string; supplierId: string; version: number; proposalVersion: number; code: string | null; duplicate: boolean; orderNumber: string | null;
  proposalNumber: string | null; projectId: string; projectCode: string; projectName: string; shortName: string | null; companyCode: string | null; supplier: string;
  approvedAt: string | null; note: string | null; lines: number; ordered: number; delivered: number; partial: number; received: number;
  late: number; expectedOn: string | null; finished: boolean;
  checklist: OrderCheck[]; missing: string[]; accounting: string; records: string;
  moneyVisible: boolean; total: number | null; paid: number | null; dueOn: string | null; payment: string | null; done: boolean;
  canWrite: boolean; canConfirmAccounting: boolean; canConfirmRecords: boolean; documents: OrderPaper[];
}
export interface OrderEvent { at: string; actor: string | null; action: string; kind: string | null; number: string | null; detail: string | null }

export const partyName: Record<Party, string> = { accounting: 'Kế toán', records: 'Admin' };
const shortNames: Record<string, string> = { contract: 'Hợp đồng', quotation: 'Báo giá', invoice: 'Hóa đơn', delivery_note: 'Biên bản', quality: 'CO, CQ' };
export const shortName = (row: Pick<OrderCheck, 'kind' | 'name'>) => shortNames[row.kind] ?? row.name;
const paperStates: Record<string, [string, Tone]> = {
  empty: ['Chưa có', 'neutral'], unsent: ['Chờ mua hàng bàn giao', 'warning'], received: ['Đã nhận', 'success'], returned: ['Bị trả lại', 'danger'],
};
/** An open state names who has to act next. */
export const paperState = (value: string, party: Party): [string, Tone] =>
  value === 'waiting' ? [`Chờ ${party === 'records' ? 'admin' : 'kế toán'} xác nhận`, 'info'] : paperStates[value] ?? [value, 'neutral'];
/** Who gets the papers of a project. The server names them only to people who can hand papers over. */
export interface PaperReceivers { projectId: string; party: Party; names: string[] }
/** Papers are on their way to this party, but nobody holds the right to take them. */
export const lacksReceiver = (order: Pick<SupplierOrder, 'projectId'>, party: Party, receivers: PaperReceivers[]) =>
  receivers.some(row => row.projectId === order.projectId && row.party === party && row.names.length === 0);
export const checkStates: Record<CheckStatus, [string, Tone]> = {
  have: ['Đã có', 'success'], missing: ['Còn thiếu', 'warning'], later: ['Chờ giao hàng', 'neutral'], none: ['Không áp dụng', 'neutral'], optional: ['Không bắt buộc', 'neutral'],
};
export const payments: Record<string, [string, Tone]> = { paid: ['Đã trả đủ', 'success'], part: ['Đã trả một phần', 'info'], open: ['Chưa thanh toán', 'warning'] };

export const orderKey = (order: Pick<SupplierOrder, 'proposalId' | 'supplierId'>) => order.proposalId + ':' + order.supplierId;
/** The order screen shows the supplier and the papers, so it needs all three rights. */
export const opensOrders = (project: Project | undefined) => ['attachment.read', 'proposal.read', 'supplier.read'].every(key => permits(project, key));
export const orderLink = (order: { projectId: string; proposalId: string; supplierId: string }) =>
  '/procurement/documents' + query({ project: order.projectId, documentsTab: 'orders', order: orderKey(order) });
export const orderName = (order: Pick<SupplierOrder, 'code' | 'orderNumber' | 'proposalNumber' | 'supplier'>) => order.code ?? [order.orderNumber ?? order.proposalNumber ?? 'Đề xuất', order.supplier].join(' · ');
/** Kinds worth showing for this order: the usual ones, and any other kind somebody asked for or already recorded. */
export const shownChecks = (order: Pick<SupplierOrder, 'checklist'>) => order.checklist.filter(row => row.usual || row.status !== 'optional' && row.status !== 'none');
export function checkCount(order: Pick<SupplierOrder, 'checklist'>) {
  const due = order.checklist.filter(row => row.status === 'missing' || row.status === 'have' && row.needed !== false);
  return { have: due.filter(row => row.status === 'have').length, due: due.length };
}

/** Usual papers that should end up with a scan or photo. A reminder only, like everything in the checklist. */
const withFile = ['contract', 'quotation', 'invoice', 'delivery_note', 'quality'];
export const lacksFile = (order: Pick<SupplierOrder, 'documents'>, kind: string) => withFile.includes(kind)
  && order.documents.some(row => row.kind === kind) && order.documents.every(row => row.kind !== kind || !row.files);

/** How complete the papers are, in words. */
export function paperSummary(order: Pick<SupplierOrder, 'checklist'>) {
  const count = checkCount(order);
  const missing = count.due - count.have;
  return missing ? `Thiếu ${missing} loại` : count.due ? `Đủ ${count.have}/${count.due} loại` : 'Chưa đến hạn';
}

export function progress(order: SupplierOrder) {
  if (order.received === order.lines) return 'Đã nhận đủ';
  const parts = [`Giao ${order.delivered}/${order.lines}`, `nhận ${order.received}/${order.lines}`];
  if (order.partial) parts.push(`${order.partial} dòng nhận một phần`);
  return parts.join(', ');
}

/** What the current person can do with the papers of the chosen orders. */
export function paperActions(orders: SupplierOrder[]) {
  const send = orders.filter(order => order.canWrite).flatMap(order => order.documents.filter(row => row.state === 'unsent' || row.state === 'returned'));
  const waiting = (party: Party) => orders.filter(order => party === 'records' ? order.canConfirmRecords : order.canConfirmAccounting)
    .flatMap(order => order.documents.filter(row => row.party === party && row.state === 'waiting'));
  return { send, accounting: waiting('accounting'), records: waiting('records') };
}

/** Why the "Đã có" box cannot be changed here, or null when it can. */
export function haveLock(row: OrderCheck, papers: OrderPaper[]): string | null {
  if (row.status !== 'have') return null;
  if (papers.length > 1) return `Có ${papers.length} chứng từ, mở chi tiết để bỏ từng chứng từ.`;
  if (papers.length === 0) {
    if (!row.ticked) return 'Dùng hợp đồng nguyên tắc.';
    return row.kind === 'delivery_note' ? 'Kỹ sư đã xác nhận khi nhận hàng.' : null;
  }
  return papers[0].state === 'waiting' ? 'Đang chờ bên nhận xác nhận.' : papers[0].state === 'received' ? 'Bên nhận đã xác nhận.' : null;
}

export interface OrderStep { key: string; title: string; detail: string; note?: string; state: StepState }
/** The life of one order in the order the director follows it. Each step stands alone, so a late contract does not hide a delivery. */
export function orderSteps(order: SupplierOrder, today = new Date().toLocaleDateString('sv')): OrderStep[] {
  const early = order.checklist.filter(row => row.kind === 'contract' || row.kind === 'quotation');
  const lacking = early.filter(row => row.status === 'missing' || row.status === 'optional');
  const quality = order.checklist.find(row => row.kind === 'quality')?.status === 'optional';
  const count = (value: number) => `${value}/${order.lines} dòng`;
  const goods = (value: number): StepState => value === order.lines ? 'done' : value ? 'current' : 'waiting';
  const unpaid = order.moneyVisible && order.payment !== null && order.payment !== 'paid';
  const overdue = unpaid && Boolean(order.dueOn && order.dueOn < today);
  return [
    { key: 'papers', title: 'Hợp đồng', state: lacking.some(row => row.status === 'missing') ? 'current' : lacking.length ? 'waiting' : 'done',
      detail: lacking.map((row, index) => (row.status === 'missing' ? index ? 'thiếu ' : 'Thiếu ' : index ? 'chưa ghi ' : 'Chưa ghi ') + shortName(row).toLowerCase()).join(', ') || 'Đủ' },
    { key: 'payment', title: 'Thanh toán', state: order.payment === 'paid' ? 'done' : overdue ? 'rejected' : order.payment === 'part' ? 'current' : 'waiting',
      detail: !order.moneyVisible ? 'Cần quyền xem thanh toán' : order.payment ? payments[order.payment][0] : 'Chưa có số liệu',
      note: unpaid && order.dueOn ? (overdue ? 'Quá hạn ' : 'Hạn ') + date(order.dueOn) : undefined },
    { key: 'delivered', title: 'Giao hàng', state: order.late ? 'rejected' : goods(order.delivered),
      detail: count(order.delivered) + (order.late ? `, trễ ${order.late}` : ''),
      note: order.delivered < order.lines && order.expectedOn ? (order.late ? 'Đã hẹn ' : 'Hẹn ') + date(order.expectedOn) : undefined },
    { key: 'received', title: 'Kỹ sư nhận', state: order.partial && !order.received ? 'current' : goods(order.received), detail: count(order.received), note: order.partial ? `${order.partial} dòng nhận một phần` : undefined },
    { key: 'done', title: 'Hồ sơ', state: order.done ? 'done' : order.missing.length || order.documents.length ? 'current' : 'waiting',
      detail: order.done ? quality ? 'Xong, chưa ghi CO, CQ' : 'Đã đủ và được xác nhận' : order.missing.length ? `Còn thiếu ${order.missing.length} loại` : !order.documents.length ? 'Chưa có chứng từ' : 'Chưa xác nhận xong' },
  ];
}

const actions: Record<string, [string, Tone]> = {
  needed: ['Tích cần', 'neutral'], skipped: ['Bỏ tích cần', 'neutral'], added: ['Tích đã có', 'success'], removed: ['Bỏ tích đã có', 'warning'], unmarked: ['Bỏ tích đã có', 'warning'], edited: ['Sửa thông tin', 'neutral'],
  file: ['Tải tệp lên', 'neutral'], sent: ['Bàn giao', 'info'], received: ['Xác nhận đã nhận', 'success'], returned: ['Trả lại', 'danger'], goods: ['Nhận hàng', 'success'], note: ['Sửa ghi chú đơn hàng', 'neutral'],
};
export function eventText(event: OrderEvent, names: Map<string, string>): { title: string; tone: Tone } {
  const [text, tone] = actions[event.action] ?? [event.action, 'neutral' as Tone];
  const paper = event.kind && [names.get(event.kind) ?? event.kind, event.number].filter(Boolean).join(' ');
  return { title: paper ? `${text}: ${paper}` : text, tone };
}
