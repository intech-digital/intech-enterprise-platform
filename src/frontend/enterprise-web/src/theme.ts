import { createTheme } from '@mui/material/styles';
import { color, layout } from './ui/tokens';

// Touch screens: every control keeps a comfortable target while the desktop layout stays compact.
const touch = '@media(max-width:700px)';
const still = { '@media (prefers-reduced-motion: reduce)': { transition: 'none' } };

export const theme = createTheme({
  palette: {
    primary: { main: color.brand, dark: color.brandDark, light: color.brandSoft }, secondary: { main: color.success },
    background: { default: color.canvas, paper: color.surface }, text: { primary: color.text, secondary: color.textMuted }, divider: color.line,
    error: { main: color.danger, light: color.dangerSoft }, warning: { main: color.warning, light: color.warningSoft, contrastText: '#fff' },
    success: { main: color.success, light: color.successSoft, contrastText: '#fff' }, info: { main: color.info, light: color.infoSoft },
    action: { hover: color.hover, selected: color.brandSoft },
  },
  typography: {
    fontFamily: '"Inter Variable", "Be Vietnam Pro", system-ui, -apple-system, "Segoe UI", sans-serif',
    fontSize: 14,
    h1: { fontSize: 22, lineHeight: 1.3, fontWeight: 700, letterSpacing: '-.02em' },
    h3: { fontSize: 22, fontWeight: 700, letterSpacing: '-.02em' },
    h4: { fontSize: 22, lineHeight: 1.3, fontWeight: 700, letterSpacing: '-.018em' },
    h5: { fontSize: 18, lineHeight: 1.35, fontWeight: 600, letterSpacing: '-.012em' },
    h6: { fontSize: 15, lineHeight: 1.4, fontWeight: 600, letterSpacing: '-.005em' },
    subtitle2: { fontSize: 13.5, fontWeight: 600 },
    body1: { fontSize: 14, lineHeight: 1.55, letterSpacing: 0 },
    body2: { fontSize: 13.5, lineHeight: 1.5, letterSpacing: 0 },
    caption: { fontSize: 12.25, lineHeight: 1.45, letterSpacing: 0 },
  },
  shape: { borderRadius: layout.radius },
  components: {
    MuiButton: { defaultProps: { disableElevation: true }, styleOverrides: { root: {
      textTransform: 'none', fontWeight: 600, letterSpacing: 0, minHeight: 36, borderRadius: layout.radius,
      transition: 'background-color 140ms ease, color 140ms ease, border-color 140ms ease',
      [touch]: { minHeight: 44 }, ...still,
    }, sizeSmall: { minHeight: 30, [touch]: { minHeight: 40 } }, outlined: { borderColor: color.lineStrong } } },
    MuiLink: { styleOverrides: { root: { textUnderlineOffset: 3 } } },
    MuiPaper: { styleOverrides: { outlined: { borderColor: color.line } } },
    MuiInputLabel: { defaultProps: { shrink: true } },
    MuiOutlinedInput: { defaultProps: { notched: true }, styleOverrides: { root: { borderRadius: layout.radius, backgroundColor: color.surface, fontSize: 14,
      '& .MuiOutlinedInput-notchedOutline': { borderColor: color.lineStrong }, '&:hover .MuiOutlinedInput-notchedOutline': { borderColor: '#8396ab' },
      '&.Mui-disabled': { backgroundColor: color.canvas } },
      // Inputs and buttons share one 36px control height.
      inputSizeSmall: { paddingTop: 7.5, paddingBottom: 7.5, height: 21, minHeight: 21, lineHeight: '21px' } } },
    MuiSelect: { defaultProps: { displayEmpty: true } },
    MuiTextField: { defaultProps: { size: 'small', variant: 'outlined' } },
    MuiTableRow: { styleOverrides: { root: { '&.Mui-selected, &.Mui-selected:hover': { backgroundColor: color.brandSoft } } } },
    MuiTableCell: { styleOverrides: { root: { padding: 'var(--erp-cell-y, 8px) 12px', borderColor: color.line, fontSize: 13.25, verticalAlign: 'top' },
      head: { verticalAlign: 'middle', fontSize: 12.5, fontWeight: 600, color: color.textMuted, backgroundColor: color.sunken } } },
    MuiTab: { styleOverrides: { root: { textTransform: 'none', fontWeight: 600, minHeight: 42, padding: '8px 14px', [touch]: { minHeight: 46 } } } },
    MuiCheckbox: { styleOverrides: { root: { [touch]: { padding: 11 } } } },
    MuiRadio: { styleOverrides: { root: { [touch]: { padding: 11 } } } },
    MuiIconButton: { styleOverrides: { sizeSmall: { [touch]: { minWidth: 40, minHeight: 40 } } } },
    MuiTableSortLabel: { styleOverrides: { root: { minHeight: 28 } } },
    MuiToggleButton: { styleOverrides: { root: { textTransform: 'none', fontWeight: 600 } } },
    MuiTabs: { styleOverrides: { root: { minHeight: 42 } } },
    MuiChip: { styleOverrides: { root: { fontWeight: 500 }, sizeSmall: { height: 23, fontSize: 12.25 } } },
    MuiAlert: { styleOverrides: { root: { borderRadius: layout.radius, fontSize: 13.5 } } },
    MuiDialog: { styleOverrides: { paper: { borderRadius: 12 } } },
    MuiDialogTitle: { styleOverrides: { root: { fontSize: 17, fontWeight: 700, padding: '18px 24px 10px' } } },
    MuiDialogActions: { styleOverrides: { root: { padding: '12px 24px 18px', gap: 4 } } },
    MuiAccordionSummary: { styleOverrides: { root: { minHeight: 44 }, content: { margin: '10px 0' } } },
    MuiLinearProgress: { styleOverrides: { root: { height: 5, borderRadius: 3 } } },
    MuiTooltip: { styleOverrides: { tooltip: { fontSize: 12.25, backgroundColor: color.text } } },
    MuiMenuItem: { styleOverrides: { root: { fontSize: 13.75, [touch]: { minHeight: 44 } } } },
    MuiCssBaseline: { styleOverrides: { '*': { boxSizing: 'border-box' }, ':root': { '--erp-cell-y': '8px' }, ':root[data-density="compact"]': { '--erp-cell-y': '4px' },
      // Headings take focus only so that a screen reader starts there; they are not controls.
      '[tabindex="-1"]:focus-visible': { outline: 'none !important' }, body: { overflowWrap: 'break-word' },
      // A link in a table cell answers a little beyond its text; the negative margin keeps the row height.
      'td a.MuiLink-root': { display: 'inline-block', padding: '7px 8px', margin: '-7px -8px' },
      summary: { cursor: 'pointer', [touch]: { minHeight: 40, alignContent: 'center' } }, ':focus-visible': { outline: `2px solid ${color.brand}`, outlineOffset: 2 },
      '::selection': { background: '#bfe5dd', color: color.text }, 'input,textarea': { caretColor: color.brand } } },
  },
});
