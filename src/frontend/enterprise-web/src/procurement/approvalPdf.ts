import type { ApprovalRecord, ApprovalStep } from './approvalInbox';
import { projectLabel } from './approvalInbox';
import { documentBytes, readProcurement, saveBlob, type Project } from './api';
import type { ProposalDetail } from './Proposals';
import type { SnapshotLine, SnapshotQuote } from './QuoteSnapshot';
import { date, number } from './shared';

export interface EvaluationDetail {
  businessNumber: string | null;
  revision: { id: string; proposalRevisionId: string; revision: number; recordedAt: string | null; title?: string | null; note?: string | null };
  proposal: { businessNumber: string | null; engineerName: string | null; engineerPhone: string | null; deliveryAddress: string | null; note: string | null } | null;
  quotes: SnapshotQuote[];
  lines: SnapshotLine[];
  fees: { id: string; quoteId: string; description: string; unit: string | null; quantity: number; unitPrice: number | null; taxRate: number; sourceRow: number | null }[];
  state: string;
}
export interface SignatureImage { role: string | null; at: string; image: string }
export interface SheetSource {
  task: ApprovalRecord; steps: ApprovalStep[]; projects: Project[]; signatures: SignatureImage[]; printedAt: Date;
  evaluation?: EvaluationDetail; proposal?: ProposalDetail;
}
type Content = string | number | Content[] | { [key: string]: unknown };

const stamp = new Intl.DateTimeFormat('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit', timeZone: 'Asia/Ho_Chi_Minh' });
const time = (value: string | null) => value ? stamp.format(new Date(value)) : '';
const chosenFill = '#fff3bf';
const headFill = '#e9eef5';
/** Prices of more suppliers than this do not fit beside each other on one page. */
const quotesPerTable = 4;
const right = (text: string, more: object = {}): Content => ({ text, alignment: 'right', ...more });
const head = (text: string, more: object = {}): Content => ({ text, bold: true, fillColor: headFill, alignment: 'center', ...more });
const table = (widths: (string | number)[], headings: Content[], rows: Content[][]): Content => ({
  table: { headerRows: 1, dontBreakRows: true, widths, body: [headings, ...rows] },
  layout: { hLineWidth: () => .5, vLineWidth: () => .5, hLineColor: () => '#8a94a3', vLineColor: () => '#8a94a3', paddingLeft: () => 3, paddingRight: () => 3, paddingTop: () => 2.5, paddingBottom: () => 2.5 },
  margin: [0, 4, 0, 6],
});
const fact = (label: string, value: string | null | undefined): Content => ({ text: [label + ': ', { text: value || '—', bold: true }], margin: [0, 1, 0, 1] });

const sheetOf = (workflow: string) => workflow === 'evaluation' || workflow === 'legacy_evaluation' ? 'evaluation' : workflow === 'proposal' || workflow === 'legacy_proposal' ? 'proposal' : null;
/** Purchase requests and price comparisons have a sheet; the other records are printed on their own page. */
export const hasSheet = (task: ApprovalRecord) => sheetOf(task.workflow) !== null && (sheetOf(task.workflow) !== 'proposal' || Boolean(task.proposalId));

export function sheetName({ task, projects }: Pick<SheetSource, 'task' | 'projects'>) {
  return [task.title, task.supplierSummary, projects[0]?.code].filter(Boolean).join(' - ').replace(/[\\/:*?"<>|]+/g, '-').slice(0, 150) + '.pdf';
}

/** A sheet that is not fully signed says so on every page, so it is not taken for an approved one. */
export function sheetMark(task: ApprovalRecord, steps: ApprovalStep[]) {
  if (task.status === 'revoked') return 'ĐÃ THU HỒI';
  if (task.status === 'rejected' || steps.some(step => step.outcome === 'rejected')) return 'TỪ CHỐI';
  return steps.length && steps.every(step => step.outcome === 'approved') ? null : 'CHƯA DUYỆT XONG';
}

function evaluationContent({ quotes, lines, fees }: EvaluationDetail): Content[] {
  if (!quotes.length) return [{ text: 'Chưa có báo giá trong bảng này.', italics: true }];
  const ordered = [...quotes.filter(quote => quote.selected), ...quotes.filter(quote => !quote.selected)];
  const cells = new Map(lines.map(row => [row.proposalLineId + ':' + row.quoteId, row]));
  const rows = [...new Map(lines.map(row => [row.proposalLineId, row])).values()];
  const parts: SnapshotQuote[][] = [];
  for (let at = 0; at < ordered.length; at += quotesPerTable) parts.push(ordered.slice(at, at + quotesPerTable));
  const shade = (quote: SnapshotQuote) => quote.selected ? { fillColor: chosenFill, bold: true } : {};
  const terms = (quote: SnapshotQuote) => quote.termsSnapshot?.split(' | ') ?? [];
  const totals: [string, (quote: SnapshotQuote) => string, boolean][] = [
    ['Vận chuyển', quote => quote.shipping == null ? '—' : number(quote.shipping) + (quote.shippingTaxRate == null ? '' : ' (VAT ' + number(quote.shippingTaxRate) + '%)'), true],
    ['Cộng trước thuế', quote => number(quote.subtotal), true], ['Thuế GTGT', quote => number(quote.tax), true], ['Tổng sau thuế', quote => number(quote.total), true],
    ['Giao hàng', quote => terms(quote)[0] || '—', false], ['Thanh toán', quote => terms(quote)[1] || '—', false], ['Bảo hành', quote => terms(quote).slice(2).join(' | ') || '—', false],
  ];
  const content = parts.map((part, index) => {
    const chosen = index ? undefined : part.find(quote => quote.selected);
    const tail = index ? 0 : chosen ? 2 : 1;
    return [{ text: index ? 'So sánh báo giá (tiếp)' : 'So sánh báo giá (đơn vị: đồng)', bold: true, margin: [0, 6, 0, 0] },
      table([18, 78, '*', 28, 40, ...part.map(() => 72), ...(chosen ? [68] : []), ...(index ? [] : [72])],
        [head('TT'), head('Mã vật tư'), head('Nội dung'), head('ĐVT'), head('SL mua'), ...part.map(quote => head(quote.supplierSnapshot + (quote.selected ? '\n(NCC được chọn)' : ''), quote.selected ? { fillColor: chosenFill } : {})),
          ...(chosen ? [head('Thành tiền NCC được chọn', { fillColor: chosenFill })] : []), ...(index ? [] : [head('Ghi chú')])],
        [...rows.map((row, line): Content[] => {
          const own = chosen && cells.get(row.proposalLineId + ':' + chosen.id);
          const quantity = (own ?? row).quantity;
          const notes = quotes.flatMap(quote => { const cell = cells.get(row.proposalLineId + ':' + quote.id); return cell ? [cell.note, cell.quantityChangeReason] : []; }).filter(Boolean);
          return [{ text: line + 1, alignment: 'center' }, row.materialCode ?? '', row.description, { text: row.unitSnapshot ?? '', alignment: 'center' }, right(number(quantity)),
            ...part.map(quote => {
              const cell = cells.get(row.proposalLineId + ':' + quote.id);
              const extra = [cell && cell.quantity !== quantity ? 'SL ' + number(cell.quantity) : '', cell?.taxRate == null ? '' : 'VAT ' + number(cell.taxRate) + '%'].filter(Boolean).join(' · ');
              return right('', { ...shade(quote), text: [number(cell?.unitPrice), ...(extra ? [{ text: '\n' + extra, fontSize: 6.5, bold: false }] : [])] });
            }),
            ...(chosen ? [right(number(own?.unitPrice == null || own.quantity == null ? null : own.unitPrice * own.quantity), shade(chosen))] : []),
            ...(index ? [] : [[...new Set(notes)].join(' · ')])];
        }), ...totals.map(([label, value, amount], row): Content[] => [
          { text: label, colSpan: 5, bold: true, fillColor: row === 3 ? headFill : undefined }, '', '', '', '',
          ...part.map(quote => ({ text: value(quote), alignment: amount ? 'right' : 'left', ...shade(quote), ...(row === 3 ? { bold: true } : {}) })), ...Array<Content>(tail).fill('')])])];
  });
  const names = new Map(quotes.map(quote => [quote.id, quote.supplierSnapshot]));
  return [...content, ...(fees.length ? [{ text: 'Chi phí đi kèm', bold: true, margin: [0, 6, 0, 0] }, table(['*', 150, 50, 50, 80, 40],
    [head('Nội dung'), head('Nhà cung cấp'), head('ĐVT'), head('SL'), head('Đơn giá'), head('VAT %')],
    fees.map(fee => [fee.description, names.get(fee.quoteId) ?? '', { text: fee.unit ?? '', alignment: 'center' }, right(number(fee.quantity)), right(number(fee.unitPrice)), right(number(fee.taxRate))]))] : [])];
}

function proposalContent({ lines }: ProposalDetail): Content[] {
  return [table([22, 120, '*', 40, 60, 60, 60, 62, 120],
    ['TT', 'Mã vật tư', 'Nội dung', 'ĐVT', 'SL đề xuất', 'Định mức', 'Lũy kế trước', 'Ngày cần', 'Lý do'].map(text => head(text)),
    lines.map((row, index) => [{ text: index + 1, alignment: 'center' }, row.code ?? '', row.description ?? '', { text: row.unitSnapshot ?? '', alignment: 'center' }, right(number(row.requestedQuantity)),
      right(number(row.normQuantity)), right(number(row.priorQuantity)), { text: date(row.requiredOn), alignment: 'center' }, row.varianceReason ?? '']))];
}

/** Two steps can carry the same role, so a signature belongs to the step decided at the same moment. */
const signatureOf = (signatures: SignatureImage[], role: string | null, at: string | null) => signatures.find(row => row.role === role && at && Date.parse(row.at) === Date.parse(at))?.image;

function signatureContent({ task, steps, signatures }: SheetSource): Content[] {
  const blocks = [{ label: 'Người trình', name: task.submittedByName, line: 'Trình ký ' + time(task.submittedAt), image: signatures.find(row => row.role === 'Người trình')?.image },
    ...steps.map(step => ({ label: step.role ?? 'Bước ' + (step.position + 1), name: step.name, image: signatureOf(signatures, step.role, step.at),
      line: step.outcome === 'approved' ? 'Đã duyệt ' + time(step.at) : step.outcome === 'rejected' ? 'Từ chối ' + time(step.at) : 'Chưa ký' }))];
  const rows: Content[] = [];
  for (let at = 0; at < blocks.length; at += 5) rows.push({ unbreakable: true, columnGap: 8, margin: [0, 12, 0, 0], columns: blocks.slice(at, at + 5).map(block => ({ alignment: 'center', stack: [
    { text: block.label, bold: true }, block.image ? { image: block.image, fit: [120, 46], margin: [0, 3, 0, 3] } : { text: ' ', margin: [0, 20, 0, 20] },
    { text: block.name ?? '—', bold: true }, { text: block.line, fontSize: 7.5, color: '#4a5565' }] })) });
  return rows;
}

export function sheetDefinition(source: SheetSource) {
  const { task, steps, projects, evaluation, proposal } = source;
  const mark = sheetMark(task, steps);
  const note = evaluation?.revision.note ?? proposal?.revision.note;
  const contact = evaluation?.proposal ?? proposal?.revision;
  const chosen = evaluation?.quotes.find(quote => quote.selected);
  const heading = evaluation ? 'PHIẾU DUYỆT GIÁ NHÀ CUNG CẤP' : 'PHIẾU DUYỆT ĐỀ XUẤT MUA HÀNG';
  const opinions = steps.filter(step => step.reason);
  return {
    pageSize: 'A4', pageOrientation: 'landscape', pageMargins: [28, 28, 28, 34], defaultStyle: { fontSize: 8.5, lineHeight: 1.1 },
    info: { title: heading + ' ' + (task.title ?? '') },
    ...(mark && { watermark: { text: mark, color: '#c0392b', opacity: .12, bold: true, fontSize: 70 } }),
    footer: (page: number, pages: number) => ({ margin: [28, 8, 28, 0], fontSize: 7, color: '#4a5565', columns: [
      { text: 'Phiếu lập từ hệ thống ERP Intech, tải lúc ' + stamp.format(source.printedAt) }, { text: 'Trang ' + page + '/' + pages, alignment: 'right' }] }),
    content: [
      { text: [...new Set(projects.map(row => row.company).filter(Boolean))].join(' · '), bold: true },
      { text: heading, bold: true, fontSize: 14, alignment: 'center', margin: [0, 4, 0, 1] },
      { text: [task.title, evaluation?.revision.title].filter(Boolean).join(' · '), alignment: 'center', margin: [0, 0, 0, 6] },
      { columnGap: 20, columns: [
        [fact('Dự án', projects.map(projectLabel).join(' · ')), ...(evaluation ? [fact('Đề xuất', evaluation.proposal?.businessNumber ?? task.proposalNumber)] : [fact('Ngày đề xuất', date(proposal?.revision.businessDate))]),
          fact('Người trình', [task.submittedByName, time(task.submittedAt)].filter(Boolean).join(' · ')), fact('Địa chỉ giao hàng', contact?.deliveryAddress)],
        [...(evaluation ? [{ text: ['Nhà cung cấp được chọn: ', { text: chosen?.supplierSnapshot ?? 'Chưa chọn', bold: true, fontSize: 10.5, background: chosen ? chosenFill : undefined }], margin: [0, 1, 0, 1] },
          fact('Giá trị sau thuế', chosen?.total == null ? '—' : number(chosen.total) + ' đồng')] : []),
        fact('Kỹ sư nhận hàng', [contact?.engineerName, contact?.engineerPhone].filter(Boolean).join(' · ')), fact('Kết quả', mark ? mark.charAt(0) + mark.slice(1).toLocaleLowerCase('vi') : 'Đã duyệt đủ các bước')]] },
      ...(evaluation ? evaluationContent(evaluation) : proposal ? proposalContent(proposal) : []),
      ...(note ? [{ text: ['Ghi chú: ', { text: note, bold: false }], bold: true, margin: [0, 3, 0, 0] }] : []),
      ...opinions.map(step => ({ text: ['Ý kiến của ' + (step.name ?? step.role ?? 'người duyệt') + ': ', { text: step.reason, bold: false }], bold: true, margin: [0, 2, 0, 0] })),
      ...signatureContent(source),
    ],
  };
}

/** The signature images may have any browser format; the sheet takes PNG. */
async function toPng(blob: Blob) {
  const bitmap = await createImageBitmap(blob);
  const scale = Math.min(1, 480 / bitmap.width);
  const canvas = document.createElement('canvas');
  canvas.width = Math.max(1, Math.round(bitmap.width * scale));
  canvas.height = Math.max(1, Math.round(bitmap.height * scale));
  canvas.getContext('2d')!.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
  bitmap.close();
  return canvas.toDataURL('image/png');
}

async function readSignatures(project: string, round: string): Promise<SignatureImage[]> {
  const path = '/projects/' + project + '/approval-rounds/' + round + '/signatures';
  const rows = await readProcurement<{ id: string; role: string | null; at: string; contentType: string }[]>(path);
  // Some signatures are stored as PDF files, which cannot be placed as an image. Their name and time are still printed.
  const images = await Promise.all(rows.filter(row => row.contentType.startsWith('image/')).map(async row => {
    try { return { role: row.role, at: row.at, image: await toPng(await documentBytes(path + '/' + row.id)) }; } catch { return null; }
  }));
  return images.filter(row => row !== null);
}

export async function downloadSheet(task: ApprovalRecord, steps: ApprovalStep[], projects: Project[], signatureProject?: string) {
  const comparison = sheetOf(task.workflow) === 'evaluation';
  const [detail, signatures, { default: pdfMake }, { default: fonts }] = await Promise.all([
    readProcurement<EvaluationDetail & ProposalDetail>(comparison ? '/evaluation-revisions/' + task.revisionId + '/comparison' : '/proposals/' + task.proposalId + '/revisions/' + task.revisionId),
    signatureProject && !task.workflow.startsWith('legacy_') ? readSignatures(signatureProject, task.roundId) : [],
    import('pdfmake/build/pdfmake'), import('pdfmake/build/vfs_fonts'),
  ]);
  pdfMake.addVirtualFileSystem(fonts);
  const definition = sheetDefinition({ task, steps, projects, signatures, printedAt: new Date(), ...(comparison ? { evaluation: detail } : { proposal: detail }) });
  saveBlob(await pdfMake.createPdf(definition).getBlob(), sheetName({ task, projects }));
}
