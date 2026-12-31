import { describe, expect, it } from 'vitest';
import { checkCount, eventText, haveLock, lacksFile, lacksReceiver, orderLink, orderSteps, paperState, paperSummary, shownChecks, type CheckStatus, type OrderCheck, type OrderPaper, type SupplierOrder } from './orderModel';
import { fitFile } from './uploads';

const check = (kind: string, status: CheckStatus, needed: boolean | null, usual = true): OrderCheck =>
  ({ kind, name: kind, party: 'accounting', usual, needed, status, ticked: false });
const paper = (state: string): OrderPaper => ({ id: '1', kind: 'invoice', kindName: 'Hóa đơn', party: 'accounting', number: null, issuedOn: null, amount: null, note: null,
  version: 1, recordedAt: '2026-12-30T00:00:00Z', recordedBy: null, files: 0, state });
const order = (values: Partial<SupplierOrder>) => ({ lines: 2, delivered: 0, received: 0, partial: 0, missing: [], late: 0, expectedOn: null, finished: false, documents: [], done: false, moneyVisible: true, payment: null,
  checklist: [], ...values }) as unknown as SupplierOrder;

describe('supplier order checklist', () => {
  it('counts only the papers that are due', () => {
    const value = order({ checklist: [check('quotation', 'have', true), check('invoice', 'missing', true), check('quality', 'later', true), check('contract', 'none', false)] });
    expect(checkCount(value)).toEqual({ have: 1, due: 2 });
  });
  it('shows an unusual kind only when somebody asked for it', () => {
    const value = order({ checklist: [check('contract', 'none', false), check('settlement', 'optional', null, false), check('acceptance', 'missing', true, false)] });
    expect(shownChecks(value).map(row => row.kind)).toEqual(['contract', 'acceptance']);
  });
  it('locks a tick once the other party holds the paper', () => {
    const have = check('invoice', 'have', true);
    expect(haveLock(have, [paper('unsent')])).toBeNull();
    expect(haveLock(have, [paper('returned')])).toBeNull();
    expect(haveLock(have, [paper('waiting')])).not.toBeNull();
    expect(haveLock(have, [paper('unsent'), paper('unsent')])).toContain('2 chứng từ');
    expect(haveLock(check('invoice', 'missing', true), [])).toBeNull();
    expect(haveLock({ ...have, ticked: true }, [])).toBeNull();
    expect(haveLock({ ...check('delivery_note', 'have', true), ticked: true }, [])).toContain('nhận hàng');
    expect(haveLock(check('contract', 'have', true), [])).toContain('nguyên tắc');
  });
  it('keeps every step on its own', () => {
    const steps = orderSteps(order({ delivered: 2, partial: 1, checklist: [check('contract', 'optional', null), check('quotation', 'have', true)] }));
    expect(steps.map(step => step.state)).toEqual(['waiting', 'waiting', 'done', 'current', 'waiting']);
    expect(steps[0].detail).toBe('Chưa ghi hợp đồng');
  });
  it('links to one order of one proposal', () => {
    expect(orderLink({ projectId: 'p', proposalId: 'a', supplierId: 'b' })).toBe('/procurement/documents?project=p&documentsTab=orders&order=a%3Ab');
  });
  it('does not nag about a kind nobody asked for, but still says it is not recorded', () => {
    expect(paperSummary({ checklist: [check('quotation', 'have', true), check('contract', 'optional', null)] })).toBe('Đủ 1/1 loại');
    expect(orderSteps(order({ done: true, checklist: [check('quality', 'optional', null)] }))[4]).toMatchObject({ state: 'done', detail: 'Xong, chưa ghi CO, CQ' });
  });
  it('reminds about a recorded paper without a file', () => {
    expect(lacksFile({ documents: [paper('unsent')] }, 'invoice')).toBe(true);
    expect(lacksFile({ documents: [paper('unsent'), { ...paper('unsent'), files: 1 }] }, 'invoice')).toBe(false);
    expect(lacksFile({ documents: [] }, 'invoice')).toBe(false);
  });
  it('accepts only files the server takes and never changes a small one', async () => {
    const pdf = new File(['x'], 'a.pdf', { type: 'application/pdf' });
    expect(await fitFile(pdf)).toBe(pdf);
    await expect(fitFile(new File(['x'], 'a.docx', { type: 'application/msword' }))).rejects.toThrow('chỉ nhận ảnh');
    await expect(fitFile(new File([new Uint8Array(3145729)], 'b.pdf', { type: 'application/pdf' }))).rejects.toThrow('3 MB');
  });
  it('marks a late delivery and shows the promised date', () => {
    expect(orderSteps(order({ delivered: 1, late: 1 }))[2]).toMatchObject({ state: 'rejected', detail: '1/2 dòng, trễ 1' });
    expect(orderSteps(order({ delivered: 1, expectedOn: '2026-12-31' }))[2]).toMatchObject({ detail: '1/2 dòng', note: 'Hẹn 31/12/2026' });
  });
  it('warns about an unpaid order only after its due date', () => {
    const unpaid = order({ payment: 'open', dueOn: '2026-11-16' });
    expect(orderSteps(unpaid, '2026-11-16')[1]).toMatchObject({ state: 'waiting', note: 'Hạn 16/11/2026' });
    expect(orderSteps(unpaid, '2026-11-17')[1]).toMatchObject({ state: 'rejected', note: 'Quá hạn 16/11/2026' });
    expect(orderSteps(order({ payment: 'paid', dueOn: '2026-11-16' }), '2026-11-17')[1]).toMatchObject({ state: 'done', note: undefined });
  });
  it('says who has to act next', () => {
    expect(paperState('unsent', 'accounting')[0]).toBe('Chờ mua hàng bàn giao');
    expect(paperState('waiting', 'accounting')[0]).toBe('Chờ kế toán xác nhận');
    expect(paperState('waiting', 'records')[0]).toBe('Chờ admin xác nhận');
  });
  it('warns only when the server says that nobody can take the papers', () => {
    const receivers = [{ projectId: 'p', party: 'accounting' as const, names: [] }, { projectId: 'p', party: 'records' as const, names: ['Người nhận'] }];
    expect(lacksReceiver({ projectId: 'p' }, 'accounting', receivers)).toBe(true);
    expect(lacksReceiver({ projectId: 'p' }, 'records', receivers)).toBe(false);
    expect(lacksReceiver({ projectId: 'other' }, 'accounting', receivers)).toBe(false);
  });
  it('names the paper in the history', () => {
    const event = { at: '', actor: null, kind: 'invoice', number: 'HD-01', detail: null };
    expect(eventText({ ...event, action: 'returned' }, new Map([['invoice', 'Hóa đơn GTGT']]))).toEqual({ title: 'Trả lại: Hóa đơn GTGT HD-01', tone: 'danger' });
  });
});
