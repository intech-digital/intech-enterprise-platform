import { CircularProgress, Stack, Typography } from '@mui/material';

export default function LoadingState({ label = 'Đang tải dữ liệu', compact = false }: {
  label?: string;
  compact?: boolean;
}) {
  return <Stack alignItems="center" justifyContent="center" minHeight={compact ? 64 : 132}
    sx={{
      '@keyframes revealLoading': { from: { opacity: 0 }, to: { opacity: 1 } },
      animation: 'revealLoading 120ms ease-out 140ms both',
      '@media (prefers-reduced-motion: reduce)': { animation: 'none' },
    }}>
    <Stack direction="row" alignItems="center" gap={1.25}>
      <CircularProgress size={compact ? 18 : 23} thickness={4.5} aria-label={label}
        sx={{ '@media (prefers-reduced-motion: reduce)': { animation: 'none', '& circle': { animation: 'none', strokeDasharray: '80px, 200px' } } }}/>
      <Typography variant="body2" color="text.secondary">{label}</Typography>
    </Stack>
  </Stack>;
}
