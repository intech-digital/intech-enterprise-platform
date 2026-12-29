import { Alert, TableBody, TableCell, TableHead, TableRow, Typography } from '@mui/material';
import { useProcurement } from './api';
import type { ProposalDetail } from './Proposals';
import { QuoteGrid, quoteSelected } from './QuoteGrid';
import { money, number } from './shared';

export interface SnapshotQuote {
  id: string; supplierId: string | null; supplierSnapshot: string; selected: boolean; termsSnapshot: string | null;
  shipping: number | null; shippingTaxRate: number | null; subtotal: number | null; tax: number | null; total: number | null;
}

export interface SnapshotLine {
  quoteId: string; proposalLineId: string; description: string; materialCode?: string | null; unitSnapshot: string | null;
  requestedQuantity?: number | null; quantity: number | null; unitPrice: number | null; taxRate: number | null;
  note?: string | null; quantityChangeReason: string | null;
}

export function useQuoteReferences(proposalId?: string | null, revisionId?: string | null, enabled = true) {
  return useProcurement<{ id: string; lowest: number }[]>(proposalId && revisionId
    ? '/proposals/' + proposalId + '/revisions/' + revisionId + '/quotation-reference-prices' : null, enabled);
}

export default function QuoteSnapshot({ quotes, lines, proposalId, revisionId, proposal }: {
  quotes: SnapshotQuote[]; lines: SnapshotLine[]; proposalId?: string | null; revisionId?: string | null; proposal?: ProposalDetail;
}) {
  const references = useQuoteReferences(proposalId, revisionId, proposal?.mayReadPrice === true);
  const minimum = new Map(references.data?.map(row => [row.id, row.lowest]));
  const material = new Map(proposal?.lines.map(row => [row.id, row]));
  const reference = new Map(proposal?.control?.map(row => [row.id, row.normPrice]));
  const prices = new Map(lines.map(row => [row.proposalLineId + ':' + row.quoteId, row]));
  const rows = [...new Map(lines.map(row => [row.proposalLineId, row])).values()];
  if (!quotes.length) return <Alert severity="info" variant="outlined">Chưa có báo giá trong bảng này.</Alert>;
  const totals = [
    ['Vận chuyển', (quote: SnapshotQuote) => quote.shipping == null ? '—' : money(quote.shipping) +
      (quote.shippingTaxRate == null ? '' : ' · VAT ' + number(quote.shippingTaxRate) + '%')],
    ['Cộng trước thuế', (quote: SnapshotQuote) => money(quote.subtotal)],
    ['Thuế GTGT', (quote: SnapshotQuote) => money(quote.tax)],
    ['Tổng sau thuế', (quote: SnapshotQuote) => money(quote.total)],
    ['Giao hàng', (quote: SnapshotQuote) => quote.termsSnapshot?.split(' | ')[0] || '—'],
    ['Thanh toán', (quote: SnapshotQuote) => quote.termsSnapshot?.split(' | ')[1] || '—'],
    ['Bảo hành', (quote: SnapshotQuote) => quote.termsSnapshot?.split(' | ').slice(2).join(' | ') || '—'],
  ] as const;
  return <QuoteGrid label="So sánh nhà cung cấp" widths={[105, 110, 110, ...quotes.map(() => 156), 145]}>
    <TableHead><TableRow data-quote-line="">
      <TableCell>Mã và tên vật tư</TableCell><TableCell>ĐVT</TableCell><TableCell>SL đề xuất</TableCell>
      <TableCell>SL mua</TableCell><TableCell>Giá định mức</TableCell><TableCell>Giá LS thấp nhất</TableCell>
      {quotes.map(quote => <TableCell key={quote.id} sx={{ bgcolor: quote.selected ? quoteSelected + ' !important' : undefined }}>
        {quote.supplierSnapshot}
        {quote.selected && <Typography variant="caption" display="block" fontWeight={700}>NCC được chọn</Typography>}
      </TableCell>)}
      <TableCell>Ghi chú vật tư</TableCell>
    </TableRow></TableHead>
    <TableBody>
      {rows.map(row => {
        const item = material.get(row.proposalLineId);
        const norm = reference.get(row.proposalLineId);
        const cells = quotes.map(quote => prices.get(row.proposalLineId + ':' + quote.id));
        const offered = cells.flatMap(cell => cell?.unitPrice && cell.unitPrice > 0 ? [cell.unitPrice] : []);
        const lowest = offered.length > 1 ? Math.min(...offered) : null;
        const varied = cells.some(cell => cell && cell.quantity !== row.quantity);
        const notes = [...new Set(cells.flatMap(cell => [cell?.note, cell?.quantityChangeReason]).filter(Boolean))];
        return <TableRow key={row.proposalLineId} data-quote-line="">
          <TableCell component="th" scope="row"><Typography variant="body2" fontWeight={700}>{row.description}</Typography>
            <Typography variant="caption" color="text.secondary">{row.materialCode ?? item?.code}</Typography></TableCell>
          <TableCell>{row.unitSnapshot ?? item?.unitSnapshot}</TableCell>
          <TableCell align="right">{number(row.requestedQuantity ?? item?.requestedQuantity)}</TableCell>
          <TableCell align="right">{varied ? 'Theo NCC' : number(row.quantity)}</TableCell>
          <TableCell align="right">{money(norm)}</TableCell><TableCell align="right">{money(minimum.get(row.proposalLineId))}</TableCell>
          {quotes.map((quote, index) => {
            const cell = cells[index];
            const above = cell?.unitPrice != null && norm != null && cell.unitPrice > norm;
            const low = lowest != null && cell?.unitPrice === lowest;
            return <TableCell key={quote.id} align="right" sx={{ bgcolor: quote.selected ? quoteSelected : undefined }}>
              <Typography variant="body2" fontWeight={750} color={low ? 'success.dark' : above ? 'error.main' : 'text.primary'}>{money(cell?.unitPrice)}</Typography>
              {cell?.unitPrice != null && <Typography variant="caption" display="block">
                {varied && number(cell.quantity) + ' · '}VAT {number(cell.taxRate)}% · {money(cell.quantity == null ? null : cell.quantity * cell.unitPrice)}
              </Typography>}
              {low && <Typography variant="caption" display="block" color="success.dark" fontWeight={600}>Thấp nhất</Typography>}
              {above && <Typography variant="caption" display="block" color="error.main">Vượt giá ĐM</Typography>}
            </TableCell>;
          })}
          <TableCell>{notes.length ? notes.join(' · ') : '—'}</TableCell>
        </TableRow>;
      })}
      {totals.map(([label, value], index) => <TableRow key={label} sx={{ bgcolor: index === 3 ? 'action.selected' : 'action.hover' }}>
        <TableCell component="th" scope="row" colSpan={6} sx={{ fontWeight: 750 }}>{label}</TableCell>
        {quotes.map(quote => <TableCell key={quote.id} align={index <= 3 ? 'right' : 'left'}
          sx={{ bgcolor: quote.selected ? quoteSelected : undefined, fontWeight: index === 3 ? 800 : 400 }}>{value(quote)}</TableCell>)}
        <TableCell/>
      </TableRow>)}
    </TableBody>
  </QuoteGrid>;
}
