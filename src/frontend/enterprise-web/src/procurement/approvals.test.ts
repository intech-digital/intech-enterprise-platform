import { describe, expect, it } from 'vitest';
import { emptyFilters, filterAndSort, supplierLabel, type ApprovalRecord, type ApprovalStep } from './approvalInbox';
import { sheetDefinition, sheetMark, sheetName, type EvaluationDetail } from './approvalPdf';
import { withMaterial, emptyNormLine } from './normModel';

const record = (roundId: string, more: Partial<ApprovalRecord> = {}): ApprovalRecord => ({ roundId, revisionId: roundId, workflow: 'evaluation', submittedAt: '2026-12-28T03:00:00Z', waitingSince: null,
  projectIds: [], proposalId: 'p', evaluationId: 'e', title: 'PDG-ĐX-001_' + roundId, status: 'approved', ...more });
const step = (position: number, outcome: string | null): ApprovalStep => ({ position, role: 'Giám đốc', name: 'Người duyệt', outcome, at: outcome && '2026-12-28T04:00:00Z', current: false, reason: null });
const everywhere = { projectId: '', company: '', unit: '', projectType: '' };

describe('approval records by supplier', () => {
  const rows = [record('01', { supplierSummary: 'NCC Mẫu A' }), record('02', { supplierSummary: 'Bên bán Mẫu', subject: 'Ống gió' }), record('03'), record('04', { workflow: 'payment', supplierSummary: 'NCC Mẫu C, Bên bán Mẫu' })];
  const found = (filters: Partial<typeof emptyFilters>) => filterAndSort(rows, new Map(), everywhere, { ...emptyFilters, ...filters }, 'supplier', false, 0).map(row => row.roundId);
  it('finds a comparison by its chosen supplier or subject, without accents', () => {
    expect(found({ search: 'ben ban' })).toEqual(['02', '04']);
    expect(found({ search: 'ong gio' })).toEqual(['02']);
    expect(found({ supplier: 'Bên bán Mẫu' })).toEqual(['02', '04']);
    expect(found({ supplier: 'Bên bán' })).toEqual([]);
  });
  it('sorts by supplier and puts records without one last', () => expect(found({})).toEqual(['02', '01', '04', '03']));
  it('says when no supplier was chosen', () => {
    expect(rows.map(supplierLabel)).toEqual(['NCC: NCC Mẫu A', 'NCC: Bên bán Mẫu', 'Chưa chọn NCC', 'NCC: NCC Mẫu C, Bên bán Mẫu']);
    expect(supplierLabel(record('05', { workflow: 'norm' }))).toBeNull();
  });
});

describe('approval sheet', () => {
  it('marks every sheet that is not fully approved', () => {
    expect(sheetMark(record('1'), [step(0, 'approved'), step(1, 'approved')])).toBeNull();
    expect(sheetMark(record('1', { status: 'pending' }), [step(0, 'approved'), step(1, null)])).toBe('CHƯA DUYỆT XONG');
    expect(sheetMark(record('1'), [])).toBe('CHƯA DUYỆT XONG');
    expect(sheetMark(record('1', { status: 'rejected' }), [step(0, 'rejected')])).toBe('TỪ CHỐI');
    expect(sheetMark(record('1', { status: 'revoked' }), [step(0, 'approved')])).toBe('ĐÃ THU HỒI');
  });
  it('names the file after the record, the supplier and the project', () => {
    expect(sheetName({ task: record('01', { supplierSummary: 'A/B' }), projects: [{ id: 'x', code: 'QA', name: 'QA', companyId: 'c', businessUnitId: null, company: null, unit: null, grants: [] }] })).toBe('PDG-ĐX-001_01 - A-B - QA.pdf');
  });
  it('prints every supplier, the chosen one first, and hides amounts the reader may not see', () => {
    const quotes = Array.from({ length: 6 }, (_, index) => ({ id: 'q' + index, supplierId: null, supplierSnapshot: 'NCC ' + index, selected: index === 5, termsSnapshot: null, shipping: null, shippingTaxRate: null, subtotal: null, tax: null, total: null }));
    const evaluation: EvaluationDetail = { businessNumber: null, revision: { id: 'r', proposalRevisionId: 'v', revision: 1, recordedAt: null }, proposal: null, quotes, fees: [], state: 'approved',
      lines: quotes.map(quote => ({ quoteId: quote.id, proposalLineId: 'l', description: 'Vật tư', unitSnapshot: 'm', quantity: 2, unitPrice: null, taxRate: null, quantityChangeReason: null })) };
    const text = JSON.stringify(sheetDefinition({ task: record('1'), steps: [step(0, 'approved')], projects: [], signatures: [], printedAt: new Date(0), evaluation }).content);
    for (const quote of quotes) expect(text).toContain(quote.supplierSnapshot);
    expect(text.indexOf('NCC 5\\n(NCC được chọn)')).toBeLessThan(text.indexOf('"NCC 0"'));
    expect(text).not.toContain('NaN');
  });
});

describe('material chosen for a norm line', () => {
  const pipe = { id: null, code: 'QA_ONG_D100', name: 'Ống mềm mẫu D100', unit: 'm' };
  const old = { ...emptyNormLine(null), code: 'CU', materialId: 'm', unit: 'Cái', description: 'Nội dung cũ', brand: 'Hãng cũ', quantity: 3 };
  it('replaces code, description and unit but keeps the quantity', () =>
    expect(withMaterial(old, pipe)).toMatchObject({ materialId: null, code: 'QA_ONG_D100', description: 'Ống mềm mẫu D100', unit: 'm', brand: null, quantity: 3 }));
  it('keeps the wording of the line on request', () => expect(withMaterial(old, pipe, true)).toMatchObject({ code: 'QA_ONG_D100', description: 'Nội dung cũ', brand: 'Hãng cũ', unit: 'm' }));
});
