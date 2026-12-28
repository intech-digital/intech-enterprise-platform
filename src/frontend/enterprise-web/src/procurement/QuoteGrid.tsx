import type { ReactNode } from 'react';
import { Table, TableContainer } from '@mui/material';

export const quoteSelected = '#fff2bf';
const materialColumns = [218, 64, 88];

export function QuoteGrid({ label, widths, children, editing = false }: {
  label: string; widths: number[]; children: ReactNode; editing?: boolean;
}) {
  const columns = [...materialColumns, ...widths];
  return <TableContainer role="region" aria-label={label} tabIndex={0} sx={{
    maxHeight: editing ? 'min(66dvh, 780px)' : '62dvh', border: 1, borderColor: 'divider', borderRadius: 1.5,
    bgcolor: 'background.paper',
    '& .MuiTableCell-root': { px: 1, py: .75, verticalAlign: 'top', overflowWrap: 'anywhere' },
    '& thead th': { fontWeight: 750, bgcolor: 'background.default' },
    ...Object.fromEntries(materialColumns.map((_, index) => [
      `& tr[data-quote-line] > :nth-of-type(${index + 1})`,
      { position: { xs: index === 0 ? 'sticky' : 'static', md: 'sticky' },
        left: { xs: index === 0 ? 0 : 'auto', md: materialColumns.slice(0, index).reduce((a, b) => a + b, 0) },
        zIndex: 1, bgcolor: 'background.paper', ...(index === 2 && { borderRight: 1, borderColor: 'divider' }) },
    ])),
    '& thead tr[data-quote-line] > :nth-of-type(-n+3)': { position: 'sticky', zIndex: 4, bgcolor: 'background.default' },
    '@media print': { maxHeight: 'none', overflow: 'visible', '& tr[data-quote-line] > *, & thead th': { position: 'static !important' } },
  }}>
    <Table stickyHeader size="small" aria-label={label} sx={{ tableLayout: 'fixed', minWidth: columns.reduce((a, b) => a + b, 0) }}>
      <colgroup>{columns.map((width, index) => <col key={index} style={{ width }}/>)}</colgroup>
      {children}
    </Table>
  </TableContainer>;
}
