import type { ReactNode } from 'react';
import { Table, TableContainer } from '@mui/material';

export const quoteSelected = '#fff2bf';
const materialColumns = [218, 64, 88];
const entryMaterialColumns = [176, 50, 72];

export function QuoteGrid({ label, widths, children, editing = false }: {
  label: string; widths: number[]; children: ReactNode; editing?: boolean;
}) {
  const pinned = editing ? entryMaterialColumns : materialColumns;
  const columns = [...pinned, ...widths];
  return <TableContainer role="region" aria-label={label} tabIndex={0} sx={{
    maxHeight: editing ? 'min(66dvh, 780px)' : '62dvh', border: 1, borderColor: 'divider', borderRadius: 1.5,
    bgcolor: 'background.paper',
    '& .MuiTableCell-root': { px: editing ? .625 : 1, py: editing ? .5 : .75, verticalAlign: 'top', overflowWrap: 'anywhere' },
    '& thead th': { fontWeight: 750, bgcolor: 'background.default' },
    ...Object.fromEntries(pinned.map((_, index) => [
      `& tr[data-quote-line] > :nth-of-type(${index + 1})`,
      { position: { xs: index === 0 ? 'sticky' : 'static', md: 'sticky' },
        left: { xs: index === 0 ? 0 : 'auto', md: pinned.slice(0, index).reduce((a, b) => a + b, 0) },
        zIndex: 1, bgcolor: 'background.paper', ...(index === 2 && { borderRight: 1, borderColor: 'divider' }) },
    ])),
    '& thead tr[data-quote-line] > :nth-of-type(-n+3)': { position: 'sticky', zIndex: 4, bgcolor: 'background.default' },
    ...(editing && {
      scrollPaddingInlineStart: { xs: pinned[0], md: pinned.reduce((sum, width) => sum + width, 0) },
      '& .MuiTableHead-root': { position: 'sticky', top: 0, zIndex: 3 },
      '& thead th': { fontWeight: 750, bgcolor: 'background.default', verticalAlign: 'middle' },
      '& tbody .MuiInputBase-input': { px: .75, py: .75 },
    }),
    '@media print': { maxHeight: 'none', overflow: 'visible', '& tr[data-quote-line] > *, & thead, & thead th': { position: 'static !important' } },
  }}>
    <Table stickyHeader={!editing} size="small" aria-label={label} sx={{ tableLayout: 'fixed', minWidth: columns.reduce((a, b) => a + b, 0) }}>
      <colgroup>{columns.map((width, index) => <col key={index} style={{ width: editing && index === columns.length - 1 ? undefined : width }}/>)}</colgroup>
      {children}
    </Table>
  </TableContainer>;
}
