import { createTheme } from '@mui/material/styles';
// Visual baseline explicitly requested by the user: legacy public/index.html.
export const theme = createTheme({
  palette: { primary: { main: '#0f6b5c', light: '#e1f0ec' }, secondary: { main: '#1d7a46' }, background: { default: '#f0f2f5', paper: '#ffffff' }, text: { primary: '#1b2430', secondary: '#536277' }, divider: '#dde3eb', error: { main: '#b42318', light: '#fce8e6' }, warning: { main: '#a86100', light: '#fbefdb' }, success: { main: '#15803d', light: '#e3f4e9', contrastText: '#fff' } },
  typography: {
    fontFamily: '"Inter Variable", "Be Vietnam Pro", system-ui, -apple-system, "Segoe UI", sans-serif',
    fontSize: 14,
    h1: { fontSize: 28, lineHeight: 1.25, fontWeight: 700, letterSpacing: '-.025em' },
    h3: { fontWeight: 700, letterSpacing: '-.025em' },
    h4: { fontSize: 24, lineHeight: 1.3, fontWeight: 700, letterSpacing: '-.02em' },
    h5: { fontSize: 20, lineHeight: 1.35, fontWeight: 650, letterSpacing: '-.015em' },
    h6: { fontSize: 16, lineHeight: 1.4, fontWeight: 650 },
    body1: { lineHeight: 1.55, letterSpacing: 0 },
    body2: { lineHeight: 1.5, letterSpacing: 0 },
    caption: { lineHeight: 1.45, letterSpacing: 0 },
  },
  shape: { borderRadius: 10 },
  components: {
    MuiButton: { defaultProps: { disableElevation: true }, styleOverrides: { root: {
      textTransform: 'none', fontWeight: 600, letterSpacing: 0, minHeight: 36, borderRadius: 8,
      transition: 'background-color 140ms ease, color 140ms ease, border-color 140ms ease',
      '@media(max-width:700px)': { minHeight: 40 },
      '@media (prefers-reduced-motion: reduce)': { transition: 'none' },
    } } },
    MuiInputLabel: { defaultProps: { shrink: true } },
    MuiOutlinedInput: { defaultProps: { notched: true }, styleOverrides: { root: { borderRadius: 7, backgroundColor: '#fff', '& .MuiOutlinedInput-notchedOutline': { borderColor: '#cbd4df' }, '&:hover .MuiOutlinedInput-notchedOutline': { borderColor: '#778ba0' }, '&.Mui-disabled': { backgroundColor: '#f5f7fa' } } } },
    MuiSelect: { defaultProps: { displayEmpty: true } },
    MuiTextField: { defaultProps: { size: 'small', variant: 'outlined' } },
    MuiTableCell: { styleOverrides: { root: { padding: '8px 10px', borderColor: '#dde3eb', fontSize: 13, verticalAlign: 'top' }, head: { fontSize: 12, fontWeight: 600, color: '#536277', backgroundColor: '#f3f5f7' } } },
    MuiTab: { styleOverrides: { root: { textTransform: 'none', fontWeight: 600 } } },
    MuiCssBaseline: { styleOverrides: { '*': { boxSizing: 'border-box' }, ':focus-visible': { outline: '2px solid #0f6b5c', outlineOffset: 3 }, '::selection': { background: '#c5e8df', color: '#0e1619' }, 'input,textarea': { caretColor: '#0f6b5c' } } },
  },
});
