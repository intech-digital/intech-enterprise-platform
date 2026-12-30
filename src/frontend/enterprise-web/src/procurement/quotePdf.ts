import { saveBlob } from './api';
import type { SnapshotLine, SnapshotQuote } from './QuoteSnapshot';
import { date, number, statusLabel } from './shared';

export interface ComparisonSource {
  company: string | null; project: string; proposal: string | null; title: string | null; revision: number | null; recordedAt: string | null; state: string; note: string | null;
  quotes: SnapshotQuote[]; lines: SnapshotLine[];
  fees: { quoteId?: string; description: string; unit: string | null; quantity: number; unitPrice: number | null; taxRate: number }[];
  /** Reference prices by proposal line. Empty when the reader may not see them. */ norm: ReadonlyMap<string, number | null | undefined>; lowest: ReadonlyMap<string, number>;
  printedAt: Date;
}
export interface PageFormat { pageSize: 'A4' | 'A3'; pageOrientation: 'landscape' | 'portrait'; /** Long comparisons keep each price and its details on one line. */ compact?: boolean }
type Cell = { [key: string]: unknown } | string;

const sizes = { A4: [595, 842], A3: [842, 1191] } as const;
const chosenFill = '#fff3bf', headFill = '#e9eef5', line = '#8a94a3';
const largest = 10;
/** Below this size a printed A4 page is hard to read, so A3 is used. */
export const readable = 6;
const stamp = new Intl.DateTimeFormat('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit', timeZone: 'Asia/Ho_Chi_Minh' });
const margin = 20;
const pageWidth = ({ pageSize, pageOrientation }: PageFormat) => sizes[pageSize][pageOrientation === 'landscape' ? 1 : 0] - margin * 2;
const shares = { index: 3, name: 24, unit: 6, asked: 7.5, bought: 7.5, norm: 10, lowest: 10, quote: 16, note: 13 };

function widths(count: number, format: PageFormat) {
  const parts = [shares.index, shares.name, shares.unit, shares.asked, shares.bought, shares.norm, shares.lowest, ...Array<number>(count).fill(shares.quote), shares.note];
  const total = parts.reduce((sum, part) => sum + part, 0);
  return parts.map(part => part / total * pageWidth(format));
}
/** Numbers cannot be broken over two lines, so the longest one limits the size of the text. */
function widthLimit({ quotes, lines }: ComparisonSource, format: PageFormat) {
  const columns = widths(quotes.length, format);
  const longest = Math.max(...lines.map(row => number(row.unitPrice).length), ...quotes.flatMap(quote => [quote.subtotal, quote.tax, quote.total].map(value => number(value).length)), 1);
  return columns[7] / (longest * .58 + .9);
}

/** The whole comparison as one table. Every measure follows the text size, so one number decides how much fits. */
export function comparisonDefinition(source: ComparisonSource, format: PageFormat, size: number, counted?: (pages: number) => void) {
  const { quotes, lines, fees } = source;
  const small = size * .82;
  const next = format.compact ? '   ' : '\n';
  const { pageSize, pageOrientation } = format;
  const cells = new Map(lines.map(row => [row.proposalLineId + ':' + row.quoteId, row]));
  const rows = [...new Map(lines.map(row => [row.proposalLineId, row])).values()];
  const shade = (quote: SnapshotQuote) => quote.selected ? { fillColor: chosenFill } : {};
  const right = (text: unknown, more: object = {}): Cell => ({ text, alignment: 'right', ...more });
  const head = (text: string, more: object = {}): Cell => ({ text, bold: true, alignment: 'center', fillColor: headFill, ...more });
  const terms = (quote: SnapshotQuote) => quote.termsSnapshot?.split(' | ') ?? [];
  const inner = widths(quotes.length, format).map(width => width - size * .5 - .5);
  const cost = (quote: SnapshotQuote) => fees.filter(fee => fee.quoteId === quote.id).map(fee => fee.description + ': ' + number(fee.quantity) + (fee.unit ? ' ' + fee.unit : '') + ' × ' + number(fee.unitPrice) + ' (VAT ' + number(fee.taxRate) + '%)').join('\n');
  const totals: [string, (quote: SnapshotQuote) => string, boolean][] = [
    ...(fees.length ? [['Chi phí đi kèm', (quote: SnapshotQuote) => cost(quote) || '—', false] as [string, (quote: SnapshotQuote) => string, boolean]] : []),
    ['Vận chuyển', quote => quote.shipping == null ? '—' : number(quote.shipping) + (quote.shippingTaxRate == null ? '' : ' (VAT ' + number(quote.shippingTaxRate) + '%)'), true],
    ['Cộng trước thuế', quote => number(quote.subtotal), true], ['Thuế GTGT', quote => number(quote.tax), true], ['TỔNG SAU THUẾ', quote => number(quote.total), true],
    ['Giao hàng', quote => terms(quote)[0] || '—', false], ['Thanh toán', quote => terms(quote)[1] || '—', false], ['Bảo hành', quote => terms(quote).slice(2).join(' | ') || '—', false],
  ];
  const chosen = quotes.find(quote => quote.selected);
  const fact = (label: string, value: string | null) => ({ text: [label + ': ', { text: value || '—', bold: true }] });
  const body: Cell[][] = [
    [head('TT'), head('Mã và tên vật tư'), head('ĐVT'), head('SL đề xuất'), head('SL mua'), head('Giá định mức'), head('Giá LS thấp nhất'),
      ...quotes.map(quote => head(quote.supplierSnapshot + (quote.selected ? '\n(NCC được chọn)' : ''), quote.selected ? { fillColor: chosenFill } : {})), head('Ghi chú')],
    ...rows.map((row, index): Cell[] => {
      const offers = quotes.map(quote => cells.get(row.proposalLineId + ':' + quote.id));
      const prices = offers.flatMap(offer => offer?.unitPrice && offer.unitPrice > 0 ? [offer.unitPrice] : []);
      const best = prices.length > 1 ? Math.min(...prices) : null;
      const varied = offers.some(offer => offer && offer.quantity !== row.quantity);
      const norm = source.norm.get(row.proposalLineId);
      const notes = [...new Set(offers.flatMap(offer => [offer?.note, offer?.quantityChangeReason]).filter(Boolean))];
      return [{ text: String(index + 1), alignment: 'center' }, { text: [...(row.materialCode ? [{ text: row.materialCode + next, bold: true }] : []), row.description] }, { text: row.unitSnapshot ?? '', alignment: 'center' },
        right(number(row.requestedQuantity)), right(varied ? 'Theo NCC' : number(row.quantity)), right(number(norm)), right(number(source.lowest.get(row.proposalLineId))),
        ...offers.map((offer, at) => {
          if (offer?.unitPrice == null) return right('—', shade(quotes[at]));
          const low = best !== null && offer.unitPrice === best;
          const above = norm != null && offer.unitPrice > norm;
          const detail = [varied ? 'SL ' + number(offer.quantity) : '', offer.taxRate == null ? '' : 'VAT ' + number(offer.taxRate) + '%', offer.quantity == null ? '' : 'TT ' + number(offer.quantity * offer.unitPrice)].filter(Boolean).map(part => part.replace(/ /g, '\u00a0')).join(' · ');
          return right([{ text: number(offer.unitPrice), bold: true }, { text: next + detail, fontSize: small },
            ...(low || above ? [{ text: (format.compact ? ' · ' : '\n') + [low && 'Thấp nhất', above && 'Vượt giá ĐM'].filter(Boolean).join(' · '), fontSize: small, bold: true, color: above ? '#b42318' : '#166f36' }] : [])], shade(quotes[at]));
        }), notes.join(' · ')];
    }),
    ...totals.map(([label, value, amount]): Cell[] => { const sum = label === 'TỔNG SAU THUẾ'; return [{ text: label, colSpan: 7, bold: true, ...(sum ? { fillColor: headFill } : {}) }, '', '', '', '', '', '',
      ...quotes.map((quote): Cell => ({ text: value(quote), alignment: amount ? 'right' : 'left', bold: sum, ...(sum ? { fillColor: headFill } : {}), ...shade(quote) })), '']; }),
  ];
  return {
    pageSize, pageOrientation, pageMargins: [margin, margin, margin, margin + 6], defaultStyle: { fontSize: size, lineHeight: 1.05 }, info: { title: 'Bảng so sánh giá nhà cung cấp' },
    footer: (page: number, pages: number) => { counted?.(pages); return { margin: [margin, 4, margin, 0], fontSize: 6.5, color: '#4a5565', columns: [
      { text: 'ERP Intech, lập lúc ' + stamp.format(source.printedAt) + '. Đơn vị tiền: đồng. TT là thành tiền trước thuế.' }, { text: 'Trang ' + page + '/' + pages, alignment: 'right', width: 60 }] }; },
    content: [
      ...(source.company ? [{ text: source.company, bold: true }] : []),
      { text: 'BẢNG SO SÁNH GIÁ NHÀ CUNG CẤP', bold: true, fontSize: size * 1.5, alignment: 'center', margin: [0, size * .1, 0, size * .4] },
      { columnGap: size * 2, columns: [[fact('Dự án', source.project), fact('Đề xuất', source.proposal), fact('Bảng so sánh', [source.title, source.revision && 'Phiên bản ' + source.revision, date(source.recordedAt)].filter(Boolean).join(' · '))],
        [fact('Trạng thái', statusLabel(source.state)), fact('NCC được chọn', chosen?.supplierSnapshot ?? 'Chưa chọn'), fact('Giá trị sau thuế', chosen?.total == null ? null : number(chosen.total) + ' đồng')]] },
      { margin: [0, size * .5, 0, size * .4], table: { headerRows: 1, dontBreakRows: true, widths: inner, body },
        layout: { hLineWidth: () => .5, vLineWidth: () => .5, hLineColor: () => line, vLineColor: () => line, paddingLeft: () => size * .25, paddingRight: () => size * .25, paddingTop: () => size * .15, paddingBottom: () => size * .15 } },
      ...(source.note ? [{ text: [{ text: 'Ghi chú: ', bold: true }, source.note] }] : []),
    ],
  };
}

/** The largest text that keeps everything on one page. A4 is preferred; A3 only when A4 would be too small to read. */
export async function fitComparison(source: ComparisonSource, pages: (definition: object) => Promise<number>) {
  const largestOn = async (format: PageFormat, least: number) => {
    let low = 0;
    let high = Math.min(largest, widthLimit(source, format));
    const count = (size: number) => pages(comparisonDefinition(source, format, size));
    if (await count(high) === 1) return high;
    if (high <= least || await count(least) > 1) return 0;
    for (low = least; high - low > .2;) { const middle = (low + high) / 2; if (await count(middle) === 1) low = middle; else high = middle; }
    return low;
  };
  let best = { format: { pageSize: 'A4', pageOrientation: 'landscape' } as PageFormat, size: 0 };
  for (const [pageSize, least, compact] of [['A4', readable, false], ['A4', readable, true], ['A3', readable, false], ['A3', 2, true]] as const) {
    for (const pageOrientation of ['landscape', 'portrait'] as const) {
      const format = { pageSize, pageOrientation, compact };
      const size = await largestOn(format, least);
      // Upright paper has to be clearly better, because comparisons are read across.
      if (size > best.size * 1.08) best = { format, size };
    }
    if (best.size >= readable) break;
  }
  return best.size ? best : { format: { pageSize: 'A3', pageOrientation: 'landscape', compact: true } as PageFormat, size: readable };
}

async function render(source: ComparisonSource) {
  const [{ default: pdfMake }, { default: fonts }] = await Promise.all([import('pdfmake/build/pdfmake'), import('pdfmake/build/vfs_fonts')]);
  pdfMake.addVirtualFileSystem(fonts);
  const { format, size } = await fitComparison(source, async definition => {
    let pages = 0;
    const footer = (definition as ReturnType<typeof comparisonDefinition>).footer;
    await pdfMake.createPdf({ ...definition, footer: (page: number, count: number) => { pages = count; return footer(page, count); } }).getBlob();
    return pages;
  });
  return { blob: await pdfMake.createPdf(comparisonDefinition(source, format, size)).getBlob(), paper: format.pageSize };
}

export const comparisonName = (source: ComparisonSource) => ['Bang so sanh gia', source.proposal, source.title].filter(Boolean).join(' - ').replace(/[\\/:*?"<>|]+/g, '-').slice(0, 150) + '.pdf';
export async function saveComparison(source: ComparisonSource) {
  const { blob, paper } = await render(source);
  saveBlob(blob, comparisonName(source));
  return paper;
}
/** Prints the same page as the PDF, without the screen around it. */
export async function printComparison(source: ComparisonSource) {
  const { blob, paper } = await render(source);
  const url = URL.createObjectURL(blob);
  document.getElementById('comparison-print')?.remove();
  const frame = document.createElement('iframe');
  frame.id = 'comparison-print';
  frame.title = 'Bản in bảng so sánh giá';
  frame.setAttribute('aria-hidden', 'true');
  frame.style.cssText = 'position:fixed;right:0;bottom:0;width:0;height:0;border:0';
  await new Promise<void>((resolve, reject) => { frame.onload = () => resolve(); frame.onerror = () => reject(new Error('Không mở được bản in. Bấm Xuất PDF rồi in từ tệp.')); frame.src = url; document.body.append(frame); });
  frame.contentWindow!.focus();
  frame.contentWindow!.print();
  window.setTimeout(() => URL.revokeObjectURL(url), 600_000);
  return paper;
}
