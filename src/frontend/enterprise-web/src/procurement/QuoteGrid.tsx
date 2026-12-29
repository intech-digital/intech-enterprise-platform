import type { KeyboardEventHandler, ReactNode } from 'react';
import { Table, TableContainer } from '@mui/material';
import { tones } from '../ui/tokens';

export const quoteSelected = tones.success.soft;
const materialColumns = [186, 52, 76];
const entryMaterialColumns = [58, 84, 92, 106, 120];
const entrySupplierColumns = [150, 78, 160];
const entryNotesWidth = 170;
const totalWidth = (widths: number[]) => widths.reduce((sum, width) => sum + width, 0);
export const quoteEntryField = {
  '& .MuiInputBase-input': { px: 1, py: .875, fontSize: 13, lineHeight: '18px' },
  '& .MuiInputBase-multiline': { p: 0 },
};

type QuoteGridProps = { label: string; children: ReactNode } & (
  { supplierCount: number; onKeyDown?: KeyboardEventHandler<HTMLDivElement> } | { widths: number[] }
);

export function QuoteGrid(props: QuoteGridProps) {
  const { label, children } = props;
  const editing = 'supplierCount' in props;
  const fixedWidth = editing
    ? `calc(var(--quote-material-width) + ${totalWidth(entryMaterialColumns) + totalWidth(entrySupplierColumns) * props.supplierCount + entryNotesWidth}px)`
    : totalWidth([...materialColumns, ...props.widths]);
  return <TableContainer role="region" aria-label={label} tabIndex={0} onKeyDown={editing ? props.onKeyDown : undefined} sx={{
    ...(editing ? {
      '--quote-material-width': { xs: '160px', md: '210px' },
      flex: '1 1 0', minHeight: 0, minWidth: 0, overflow: 'auto',
      scrollPaddingInlineStart: 'var(--quote-material-width)', scrollPaddingBlockStart: '7rem',
    } : { maxHeight: '62dvh' }),
    border: 1, borderColor: 'divider', borderRadius: 1.5,
    bgcolor: 'background.paper',
    ...(editing ? {
      '& .MuiTableCell-root': { px: 1, py: .75, fontSize: 13, lineHeight: 1.4, verticalAlign: 'middle', overflowWrap: 'anywhere' },
      '& tbody tr[data-quote-line] > *': { verticalAlign: 'top' },
      '& tbody tr[data-quote-line] > [data-quote-value]': { pt: '13px' },
      '& thead th': { fontWeight: 700, fontSize: 12, whiteSpace: 'nowrap', bgcolor: 'background.default' },
      '& .MuiTableHead-root': { position: 'sticky', top: 0, zIndex: 3, boxShadow: '0 1px 0 rgba(0,0,0,.12)' },
      '& [data-quote-sticky]': { position: 'sticky', left: 0, zIndex: 1, bgcolor: 'background.paper', borderRight: 1, borderColor: 'divider' },
      '& thead [data-quote-sticky]': { bgcolor: 'background.default', zIndex: 2 },
      '& [data-quote-start]': { borderLeft: 1, borderColor: 'divider' },
      '& [data-quote-supplier]': { bgcolor: 'primary.light' },
      '& [data-quote-number]': { fontVariantNumeric: 'tabular-nums', textAlign: 'right', '& input': { textAlign: 'right', fontVariantNumeric: 'inherit' } },
      '& [data-quote-summary] > *': { bgcolor: 'background.default' },
      '& [data-quote-total] > *': { bgcolor: 'primary.light', fontWeight: 750 },
      '& [data-quote-picked]': { bgcolor: quoteSelected },
      ...quoteEntryField,
    } : {
      '& .MuiTableCell-root': { px: 1, py: .75, verticalAlign: 'top', overflowWrap: 'anywhere' },
      '& thead th': { fontWeight: 750, bgcolor: 'background.default' },
      ...Object.fromEntries(materialColumns.map((_, index) => [
        `& tr[data-quote-line] > :nth-of-type(${index + 1})`,
        { position: { xs: index === 0 ? 'sticky' : 'static', md: 'sticky' },
          left: { xs: index === 0 ? 0 : 'auto', md: materialColumns.slice(0, index).reduce((a, b) => a + b, 0) },
          zIndex: 1, bgcolor: 'background.paper', ...(index === 2 && { borderRight: 1, borderColor: 'divider' }) },
      ])),
      '& thead tr[data-quote-line] > :nth-of-type(-n+3)': { position: 'sticky', zIndex: 4, bgcolor: 'background.default' },
    }),
    '@media print': { maxHeight: 'none', overflow: 'visible', '& tr[data-quote-line] > *, & [data-quote-sticky], & thead, & thead th': { position: 'static !important' } },
  }}>
    <Table stickyHeader={!editing} size="small" aria-label={label} sx={{ tableLayout: 'fixed', minWidth: fixedWidth,
      ...(editing && { width: `max(100%, ${fixedWidth})`, borderCollapse: 'separate', borderSpacing: 0 }) }}>
      {editing ? <>
        <colgroup>
          <col style={{ width: 'var(--quote-material-width)' }}/>
          {entryMaterialColumns.map((width, index) => <col key={index} style={{ width }}/>)}
        </colgroup>
        {Array.from({ length: props.supplierCount }, (_, index) => <colgroup key={index}>
          {entrySupplierColumns.map(width => <col key={width} style={{ width }}/>)}
        </colgroup>)}
        {/* The notes column takes spare width, leaving all other columns at their defined sizes. */}
        <colgroup><col/></colgroup>
      </> : <colgroup>{[...materialColumns, ...props.widths].map((width, index) => <col key={index} style={{ width }}/>)}</colgroup>}
      {children}
    </Table>
  </TableContainer>;
}
