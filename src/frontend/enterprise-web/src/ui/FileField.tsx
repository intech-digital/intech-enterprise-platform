import { Box, Stack, Typography } from '@mui/material';

/** File picker with Vietnamese wording. The native input stays focusable, so keyboard and screen readers work as usual. */
export function FileField({ label, accept, file, hint, disabled, onPick }: {
  label: string; accept: string; file?: string | null; hint?: string; disabled?: boolean; onPick: (file: File | null) => void;
}) {
  return <Stack component="label" direction="row" alignItems="center" gap={1.5} sx={{ position: 'relative', minWidth: 0, p: 1, border: '1px dashed', borderColor: 'divider', borderRadius: 1.5,
    cursor: disabled ? 'default' : 'pointer', opacity: disabled ? .6 : 1, '&:hover': { borderColor: 'primary.main' }, '&:focus-within': { outline: '2px solid', outlineColor: 'primary.main', outlineOffset: 2 } }}>
    <Box component="input" type="file" aria-label={label} accept={accept} disabled={disabled}
      onChange={event => onPick((event.target as HTMLInputElement).files?.[0] ?? null)}
      sx={{ position: 'absolute', inset: 0, width: '100%', height: '100%', opacity: 0, cursor: 'inherit' }}/>
    <Box component="span" aria-hidden sx={{ flex: 'none', px: 1.5, py: .75, border: 1, borderColor: 'divider', borderRadius: 1, bgcolor: 'background.paper', color: 'primary.main', fontSize: 13, fontWeight: 600 }}>Chọn tệp</Box>
    <Box component="span" sx={{ minWidth: 0 }}>
      <Typography component="span" display="block" variant="body2" fontWeight={file ? 600 : 400} sx={{ overflowWrap: 'anywhere' }}>{file || label}</Typography>
      {hint && <Typography component="span" display="block" variant="caption" color="text.secondary">{hint}</Typography>}
    </Box>
  </Stack>;
}
