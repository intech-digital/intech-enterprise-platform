import { createTheme } from '@mui/material/styles';
// Visual baseline explicitly requested by the user: legacy public/index.html.
export const theme = createTheme({
  palette: { primary: { main: '#0f6b5c' }, secondary: { main: '#1d7a46' }, background: { default: '#f2f4f7', paper: '#ffffff' }, text: { primary: '#1b2430', secondary: '#5f6b7a' }, divider: '#e3e7ed', error: { main: '#b42318' }, warning: { main: '#a86100' }, success: { main: '#1d7a46' } },
  typography: { fontFamily: '"Be Vietnam Pro", system-ui, -apple-system, "Segoe UI", sans-serif', fontSize: 14, h1: { fontSize: 24, fontWeight: 700 }, h3: { fontWeight: 700, letterSpacing: '-0.02em' }, h4: { fontSize: 22, fontWeight: 700 }, h6: { fontSize: 15, fontWeight: 700 } },
  shape: { borderRadius: 10 },
  components: {
    MuiButton: { defaultProps: { disableElevation: true }, styleOverrides: { root: { textTransform: 'none', fontWeight: 600, minHeight: 36, borderRadius: 8, '@media(max-width:700px)': { minHeight:40 } } } },
    MuiInputLabel: { defaultProps: { shrink: true } },
    MuiOutlinedInput: { defaultProps: { notched: true } },
    MuiSelect: { defaultProps: { displayEmpty: true } },
    MuiTextField: { defaultProps: { size: 'small', variant: 'outlined' } },
    MuiTableCell: { styleOverrides: { root: { padding: '8px 10px', borderColor: '#e3e7ed', fontSize: 13, verticalAlign: 'top' }, head: { fontSize: 12, fontWeight: 600, color: '#5f6b7a', backgroundColor: '#f7f8fa' } } },
    MuiCssBaseline: { styleOverrides: { body: { fontVariantNumeric: 'tabular-nums' }, '*': { boxSizing: 'border-box' }, ':focus-visible': { outline: '2px solid #0f6b5c', outlineOffset: 3 }, '::selection': { background: '#c5e8df', color: '#0e1619' }, 'input,textarea': { caretColor: '#0f6b5c' } } },
  },
});
