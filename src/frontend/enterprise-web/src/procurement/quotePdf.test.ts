import { describe, expect, it } from 'vitest';
import pdfMake from 'pdfmake/build/pdfmake';
import fonts from 'pdfmake/build/vfs_fonts';
import { comparisonDefinition, fitComparison, readable, type ComparisonSource } from './quotePdf';

const source = (quotes: number, lines: number): ComparisonSource => ({
  company: 'Công ty Mẫu', project: 'QA · Dự án mẫu', proposal: 'ĐX-001', title: 'Bảng mẫu', revision: 2, recordedAt: '2026-12-30T03:00:00Z', state: 'draft', note: 'Ghi chú mẫu',
  quotes: Array.from({ length: quotes }, (_, index) => ({ id: 'q' + index, supplierId: null, supplierSnapshot: 'NCC Mẫu ' + (index + 1), selected: index === 1, termsSnapshot: 'Giao trong 7 ngày | Thanh toán 30 ngày | 12 tháng',
    shipping: 500000, shippingTaxRate: 8, subtotal: 1234567890, tax: 98765431, total: 1333333321 })),
  lines: Array.from({ length: lines }, (_, line) => Array.from({ length: quotes }, (_, index) => ({ quoteId: 'q' + index, proposalLineId: 'l' + line, description: 'Vật tư mẫu dùng để kiểm thử bản in số ' + line, materialCode: 'QA_MAU_' + line,
    unitSnapshot: 'Cái', requestedQuantity: 10, quantity: 10, unitPrice: 1250000 + index * 1000, taxRate: 8, note: null, quantityChangeReason: null }))).flat(),
  fees: [], norm: new Map([['l0', 1250500]]), lowest: new Map([['l0', 1200000]]), printedAt: new Date(0),
});
pdfMake.addVirtualFileSystem(fonts);
async function pages(definition: object) {
  let total = 0;
  const { footer } = definition as ReturnType<typeof comparisonDefinition>;
  await pdfMake.createPdf({ ...definition, footer: (page: number, count: number) => { total = count; return footer(page, count); } }).getBlob();
  return total;
}

describe('printed comparison', () => {
  it.each([[3, 6, 'A4'], [8, 12, 'A4'], [3, 30, 'A4'], [5, 90, 'A3']])('puts %i suppliers and %i materials on one %s page', async (quotes, lines, paper) => {
    const value = source(quotes, lines);
    const { format, size } = await fitComparison(value, pages);
    expect(format.pageSize).toBe(paper);
    if (paper === 'A4') expect(size).toBeGreaterThanOrEqual(readable);
    const definition = comparisonDefinition(value, format, size);
    expect(await pages(definition)).toBe(1);
    const text = JSON.stringify(definition.content);
    for (const quote of value.quotes) expect(text).toContain(quote.supplierSnapshot);
    expect(text).toContain('Thấp nhất');
    expect(text).toContain('Vượt giá ĐM');
  }, 60_000);
});
